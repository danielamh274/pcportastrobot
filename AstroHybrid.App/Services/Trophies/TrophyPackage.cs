using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AstroHybrid.App.Services.Trophies
{
    public enum TrophyGrade
    {
        Unknown = 0,
        Platinum = 1,
        Gold = 2,
        Silver = 3,
        Bronze = 4
    }

    public sealed class TrophyDefinition
    {
        public int Id { get; internal set; }
        public TrophyGrade Grade { get; internal set; }
        public int GroupId { get; internal set; } = -1;
        public bool Hidden { get; internal set; }
        public int? PlatinumId { get; internal set; }
        public ulong? StatId { get; internal set; }
        public ulong? Target { get; internal set; }
        public bool Progressive { get; internal set; }
        public string Name { get; internal set; } = "";
        public string Detail { get; internal set; } = "";
    }

    public sealed class UcpEntry
    {
        public UcpEntry(string name, long offset, long length)
        {
            Name = name;
            Offset = offset;
            Length = length;
        }

        public string Name { get; }
        public long Offset { get; }
        public long Length { get; }
    }

    public interface IUcpSource
    {
        long Length { get; }
        byte[] Read(long offset, int count);
    }

    public sealed class FileUcpSource : IUcpSource
    {
        private readonly string _path;

        public FileUcpSource(string path)
        {
            _path = path;
            Length = new FileInfo(path).Length;
        }

        public long Length { get; }

        public byte[] Read(long offset, int count)
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(offset, SeekOrigin.Begin);
            var buffer = new byte[count];
            int done = 0;
            while (done < count)
            {
                int read = stream.Read(buffer, done, count - done);
                if (read <= 0) throw new EndOfStreamException("The trophy package ended early.");
                done += read;
            }
            return buffer;
        }
    }

    public sealed class MemoryUcpSource : IUcpSource
    {
        private readonly byte[] _data;

        public MemoryUcpSource(byte[] data) => _data = data;

        public long Length => _data.LongLength;

        public byte[] Read(long offset, int count)
        {
            if (offset < 0 || count < 0 || offset + count > _data.LongLength) throw new EndOfStreamException("The trophy package ended early.");
            var buffer = new byte[count];
            Buffer.BlockCopy(_data, (int)offset, buffer, 0, count);
            return buffer;
        }
    }

    // The layout AnyPS5's TrophyPackage.cpp reads: a big-endian header, a table of named entries.
    public static class UcpReader
    {
        public const uint Magic = 0xB228C60Au;
        public const long MaxPackageSize = 256L << 20;
        public const int MaxEntries = 4096;
        public const int MaxJsonBytes = 8 << 20;
        public const int MaxIconBytes = 4 << 20;
        private const int HeaderSize = 0x40;
        private const int TocHeaderSize = 0x20;
        private const int EntrySize = 0x40;
        private const int NameSize = 0x20;

        public static IReadOnlyDictionary<string, UcpEntry> ReadEntries(IUcpSource source)
        {
            if (source.Length < HeaderSize) throw new InvalidDataException("The trophy package is too small.");
            if (source.Length > MaxPackageSize) throw new InvalidDataException("The trophy package is too large.");
            var header = source.Read(0, HeaderSize);
            if (BigEndian(header, 0, 4) != Magic) throw new InvalidDataException("The file is not a trophy package (UCP).");
            if (BigEndian(header, 4, 4) != 1) throw new InvalidDataException("The trophy package version is not supported.");
            ulong size = BigEndian(header, 8, 8);
            ulong count = BigEndian(header, 0x10, 4);
            ulong toc = BigEndian(header, 0x14, 4);
            if (size < HeaderSize || size > (ulong)source.Length) throw new InvalidDataException("The trophy package size is invalid.");
            if (count > MaxEntries) throw new InvalidDataException("The trophy package lists too many files.");
            if (toc > size || TocHeaderSize + count * EntrySize > size - toc) throw new InvalidDataException("The trophy package table is out of bounds.");
            var table = source.Read((long)toc + TocHeaderSize, (int)(count * EntrySize));
            var entries = new Dictionary<string, UcpEntry>(StringComparer.Ordinal);
            for (int i = 0; i < (int)count; i++)
            {
                int at = i * EntrySize;
                int nameLength = 0;
                while (nameLength < NameSize && table[at + nameLength] != 0) nameLength++;
                string name = Encoding.ASCII.GetString(table, at, nameLength);
                ulong offset = BigEndian(table, at + NameSize, 8);
                ulong length = BigEndian(table, at + NameSize + 8, 8);
                if (offset > size || length > size - offset) throw new InvalidDataException("A file in the trophy package is out of bounds.");
                if (!entries.ContainsKey(name)) entries[name] = new UcpEntry(name, (long)offset, (long)length);
            }
            return entries;
        }

        public static byte[] ReadEntry(IUcpSource source, UcpEntry entry, int limit)
        {
            if (entry.Length > limit) throw new InvalidDataException(entry.Name + " is too large.");
            return source.Read(entry.Offset, (int)entry.Length);
        }

        private static ulong BigEndian(byte[] data, int offset, int size)
        {
            ulong value = 0;
            for (int i = 0; i < size; i++) value = (value << 8) | data[offset + i];
            return value;
        }
    }

    public sealed class TrophyPackage
    {
        private readonly IUcpSource _source;
        private readonly IReadOnlyDictionary<string, UcpEntry> _entries;

        private TrophyPackage(IUcpSource source, IReadOnlyDictionary<string, UcpEntry> entries)
        {
            _source = source;
            _entries = entries;
        }

        public string Title { get; private set; } = "";
        public string Language { get; private set; } = "";
        public string NpCommunicationId { get; private set; } = "";
        public IReadOnlyList<string> Languages { get; private set; } = Array.Empty<string>();
        public IReadOnlyList<TrophyDefinition> Trophies { get; private set; } = Array.Empty<TrophyDefinition>();
        public IReadOnlyDictionary<int, string> Groups { get; private set; } = new Dictionary<int, string>();

        public static TrophyPackage Load(IUcpSource source, string languageTag)
        {
            var entries = UcpReader.ReadEntries(source);
            var package = new TrophyPackage(source, entries);
            using var conf = package.Json("tropconf.json");
            var root = conf.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("trophies", out var trophies) || trophies.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("tropconf.json has no trophy list.");
            if (trophies.GetArrayLength() > 1000) throw new InvalidDataException("tropconf.json lists too many trophies.");
            string defaultLanguage = root.TryGetProperty("defaultLanguage", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? "" : "";
            package.NpCommunicationId = root.TryGetProperty("trophyNpCommId", out var comm) && comm.ValueKind == JsonValueKind.String ? comm.GetString() ?? "" : "";
            package.Languages = entries.Keys.Where(n => n.StartsWith("tropmeta_", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
                .Select(n => n.Substring(9, n.Length - 14)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            package.Language = new[] { languageTag, "en-US", defaultLanguage }
                .FirstOrDefault(tag => !string.IsNullOrEmpty(tag) && entries.ContainsKey("tropmeta_" + tag + ".json")) ?? "";
            if (package.Language.Length == 0) throw new InvalidDataException("The trophy package has no texts for this language.");

            var list = new List<TrophyDefinition>();
            var seen = new HashSet<int>();
            foreach (var item in trophies.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("tropconf.json has a malformed trophy.");
                int? id = ReadId(item, "id");
                if (id == null || !seen.Add(id.Value)) throw new InvalidDataException("tropconf.json has a trophy without a unique id.");
                var trophy = new TrophyDefinition { Id = id.Value, Grade = ReadGrade(item) };
                trophy.GroupId = ReadId(item, "groupId") ?? -1;
                trophy.PlatinumId = ReadId(item, "platinumTrophyId");
                trophy.Hidden = item.TryGetProperty("hidden", out var hidden) && hidden.ValueKind == JsonValueKind.True;
                if (item.TryGetProperty("unlockCondition", out var condition) && condition.ValueKind == JsonValueKind.Object)
                {
                    trophy.Progressive = condition.TryGetProperty("progressive", out var p) && p.ValueKind == JsonValueKind.True;
                    trophy.StatId = ReadUnsigned(condition, "udsStatId");
                    trophy.Target = ReadUnsigned(condition, "targetValue");
                }
                list.Add(trophy);
            }

            using var meta = package.Json("tropmeta_" + package.Language + ".json");
            var groups = new Dictionary<int, string>();
            if (meta.RootElement.ValueKind == JsonValueKind.Object && meta.RootElement.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
            {
                if (metadata.TryGetProperty("titleMetadata", out var title) && title.ValueKind == JsonValueKind.Object)
                    package.Title = ReadText(title, "name");
                if (metadata.TryGetProperty("groupMetadata", out var groupList) && groupList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var group in groupList.EnumerateArray())
                    {
                        if (group.ValueKind != JsonValueKind.Object) continue;
                        var groupId = ReadId(group, "id");
                        if (groupId != null) groups[groupId.Value] = ReadText(group, "name");
                    }
                }
                if (metadata.TryGetProperty("trophyMetadata", out var texts) && texts.ValueKind == JsonValueKind.Array)
                {
                    var byId = list.ToDictionary(t => t.Id);
                    foreach (var text in texts.EnumerateArray())
                    {
                        if (text.ValueKind != JsonValueKind.Object) continue;
                        var textId = ReadId(text, "id");
                        if (textId == null || !byId.TryGetValue(textId.Value, out var trophy)) continue;
                        trophy.Name = ReadText(text, "name");
                        trophy.Detail = ReadText(text, "detail");
                    }
                }
            }
            groups[-1] = package.Title;
            package.Groups = groups;
            package.Trophies = list.OrderBy(t => t.Id).ToList();
            return package;
        }

        public byte[]? IconBytes(int trophyId)
        {
            if (!_entries.TryGetValue("trop" + trophyId.ToString("D4", CultureInfo.InvariantCulture) + ".png", out var entry)) return null;
            try
            {
                return UcpReader.ReadEntry(_source, entry, UcpReader.MaxIconBytes);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private JsonDocument Json(string name)
        {
            if (!_entries.TryGetValue(name, out var entry)) throw new InvalidDataException("The trophy package has no " + name + ".");
            var bytes = UcpReader.ReadEntry(_source, entry, UcpReader.MaxJsonBytes);
            try
            {
                return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException(name + " is not valid JSON.", ex);
            }
        }

        private static TrophyGrade ReadGrade(JsonElement item)
        {
            if (!item.TryGetProperty("grade", out var grade) || grade.ValueKind != JsonValueKind.String) return TrophyGrade.Unknown;
            switch (grade.GetString())
            {
                case "P": return TrophyGrade.Platinum;
                case "G": return TrophyGrade.Gold;
                case "S": return TrophyGrade.Silver;
                case "B": return TrophyGrade.Bronze;
                default: return TrophyGrade.Unknown;
            }
        }

        private static string ReadText(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

        internal static ulong? ReadUnsigned(JsonElement item, string name)
        {
            if (!item.TryGetProperty(name, out var value)) return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number)) return number;
            if (value.ValueKind == JsonValueKind.String &&
                ulong.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            return null;
        }

        private static int? ReadId(JsonElement item, string name)
        {
            var value = ReadUnsigned(item, name);
            return value != null && value.Value <= int.MaxValue ? (int)value.Value : (int?)null;
        }
    }
}
