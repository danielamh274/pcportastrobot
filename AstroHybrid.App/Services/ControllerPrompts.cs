using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AstroHybrid.App.Services
{
    // Patches Xbox UI button textures (BC7 blocks) and localization text into mods/ (overlaid
    // via APS5_PATH_OVERLAYS), keyed by each original file's SHA-256 so the dump is never modified.
    internal static class ControllerPrompts
    {
        internal const int PlayStation = 0;
        internal const int Xbox = 1;

        internal const string PlayStationLabel = "PlayStation (Default)";
        internal const string XboxLabel = "Xbox";

        private const string ResourceName = "AstroHybrid.App.Resources.controller-prompts.bin";
        private const string ManifestName = ".astrohybrid-controller-prompts.json";
        private const int HeaderLength = 0x10000;
        private const int PayloadLength = 0x10000;
        private const int ElementBytes = 16;
        private const int BlockElements = 64;

        internal sealed class PromptPatch
        {
            public PromptPatch(int block, byte[] data)
            {
                Block = block;
                Data = data;
            }

            public int Block { get; }
            public byte[] Data { get; }
        }

        internal sealed class PromptAsset
        {
            public PromptAsset(string name, byte[] payloadHash, IReadOnlyList<PromptPatch> patches)
            {
                Name = name;
                PayloadHash = payloadHash;
                Patches = patches;
            }

            public string Name { get; }
            public byte[] PayloadHash { get; }
            public IReadOnlyList<PromptPatch> Patches { get; }
        }

        internal sealed class TextRule
        {
            public TextRule(string language, string tag, string find, string replace)
            {
                Language = language;
                Tag = tag;
                Find = find;
                Replace = replace;
            }

            public string Language { get; }
            public string Tag { get; }
            public string Find { get; }
            public string Replace { get; }
        }

        internal sealed class TextAsset
        {
            public TextAsset(string name, byte[] fileHash, IReadOnlyList<TextRule> rules)
            {
                Name = name;
                FileHash = fileHash;
                Rules = rules;
            }

            public string Name { get; }
            public byte[] FileHash { get; }
            public IReadOnlyList<TextRule> Rules { get; }
        }

        internal sealed class PromptBundle
        {
            public PromptBundle(IReadOnlyList<PromptAsset> textures, IReadOnlyList<TextAsset> texts)
            {
                Textures = textures;
                Texts = texts;
            }

            public IReadOnlyList<PromptAsset> Textures { get; }
            public IReadOnlyList<TextAsset> Texts { get; }
        }

        internal sealed class SyncResult
        {
            public int Applied { get; set; }
            public int TextsApplied { get; set; }
            public int Removed { get; set; }
            public int Skipped { get; set; }
            public List<string> Messages { get; } = new List<string>();
        }

        private static readonly Lazy<PromptBundle> BuiltInBundle =
            new Lazy<PromptBundle>(LoadBundle);

        internal static PromptBundle Bundle => BuiltInBundle.Value;
        internal static IReadOnlyList<PromptAsset> Assets => BuiltInBundle.Value.Textures;
        internal static IReadOnlyList<TextAsset> TextAssets => BuiltInBundle.Value.Texts;

        internal static SyncResult Sync(string rootDirectory, int style, Func<string, byte[]?>? archiveReader,
            IEnumerable<string?>? protectedPaths = null, Action<string>? log = null)
        {
            return Sync(rootDirectory, style, archiveReader, Bundle, protectedPaths, log);
        }

        internal static SyncResult Sync(string rootDirectory, int style, Func<string, byte[]?>? archiveReader,
            IReadOnlyList<PromptAsset> assets, IEnumerable<string?>? protectedPaths = null, Action<string>? log = null)
        {
            return Sync(rootDirectory, style, archiveReader, new PromptBundle(assets, Array.Empty<TextAsset>()), protectedPaths, log);
        }

        internal static SyncResult Sync(string rootDirectory, int style, Func<string, byte[]?>? archiveReader,
            PromptBundle bundle, IEnumerable<string?>? protectedPaths = null, Action<string>? log = null)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("root directory is required", nameof(rootDirectory));
            var result = new SyncResult();
            var root = Path.GetFullPath(rootDirectory);
            var mods = Path.GetFullPath(Path.Combine(root, "mods"));
            var totalCount = bundle.Textures.Count + bundle.Texts.Select(t => RelativeName(t.Name)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (!IsWithin(root, mods))
            {
                result.Skipped = totalCount;
                Message(result, log, "controller prompts: refusing a mods folder outside the launcher folder");
                return result;
            }
            if (IsProtected(mods, protectedPaths))
            {
                result.Skipped = totalCount;
                Message(result, log, "controller prompts: the mods folder overlaps the game dump; not writing through it");
                return result;
            }
            if (Directory.Exists(mods) && IsReparsePoint(mods))
            {
                result.Skipped = totalCount;
                Message(result, log, "controller prompts: the mods folder is a link; not writing through it");
                return result;
            }

            var manifestPath = Path.Combine(mods, ManifestName);
            var manifest = ReadManifest(manifestPath);

            if (style != Xbox)
            {
                var removedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in manifest.ToList())
                {
                    var destination = SafeDestination(mods, entry.Key);
                    if (destination == null || !File.Exists(destination) || IsReparsePoint(destination)) continue;
                    if (!string.Equals(HashFile(destination), entry.Value, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        File.Delete(destination);
                        var parent = Path.GetDirectoryName(destination);
                        if (!string.IsNullOrEmpty(parent)) removedDirectories.Add(parent);
                        manifest.Remove(entry.Key);
                        result.Removed++;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        Message(result, log, "controller prompts: could not remove " + entry.Key + ": " + ex.Message);
                    }
                }
                if (manifest.Count == 0) DeleteManifest(manifestPath);
                else WriteManifest(manifestPath, manifest);
                PruneEmptyDirectories(mods, removedDirectories);
                try
                {
                    if (Directory.Exists(mods) && Directory.GetFileSystemEntries(mods).Length == 0) Directory.Delete(mods);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                if (result.Removed == 0) Message(result, log, "controller prompts: PlayStation icons");
                return result;
            }

            foreach (var asset in bundle.Textures)
                ApplyTextureAsset(root, mods, asset, archiveReader, manifest, result, log);

            foreach (var group in bundle.Texts.GroupBy(t => RelativeName(t.Name), StringComparer.OrdinalIgnoreCase))
                ApplyTextAssetGroup(root, mods, group.ToList(), archiveReader, manifest, result, log);

            if (manifest.Count > 0) WriteManifest(manifestPath, manifest);
            Message(result, log, "controller prompts: Xbox (" + result.Applied + " icons, " + result.TextsApplied + " text)");
            return result;
        }

        private static void ApplyTextureAsset(string root, string mods, PromptAsset asset,
            Func<string, byte[]?>? archiveReader, Dictionary<string, string> manifest,
            SyncResult result, Action<string>? log)
        {
            var destination = SafeDestination(mods, asset.Name);
            if (destination == null)
            {
                result.Skipped++;
                Message(result, log, "controller prompts: unsafe resource path " + asset.Name);
                return;
            }
            var relative = RelativeName(asset.Name);
            if (IsUnsafeChain(mods, destination))
            {
                result.Skipped++;
                Message(result, log, "controller prompts: refusing a linked path for " + relative);
                return;
            }

            var manifestHas = manifest.TryGetValue(relative, out var recorded);
            if (File.Exists(destination))
            {
                if (!manifestHas || !string.Equals(HashFile(destination), recorded, StringComparison.OrdinalIgnoreCase))
                {
                    result.Skipped++;
                    Message(result, log, "controller prompts: kept the user's " + relative);
                    return;
                }
            }

            byte[]? source = ReadGameFile(root, asset.Name, archiveReader, relative, result, log);
            if (source == null) return;

            if (source.Length != HeaderLength + PayloadLength)
            {
                result.Skipped++;
                RemoveGenerated(destination, relative, manifest, result, log);
                Message(result, log, "controller prompts: " + relative + " is not the expected game resource");
                return;
            }
            var payload = new byte[PayloadLength];
            Buffer.BlockCopy(source, HeaderLength, payload, 0, PayloadLength);
            if (!SameHash(Sha256(payload), asset.PayloadHash))
            {
                result.Skipped++;
                RemoveGenerated(destination, relative, manifest, result, log);
                Message(result, log, "controller prompts: " + relative + " does not match this build");
                return;
            }

            try
            {
                var linear = Deswizzle(payload);
                foreach (var patch in asset.Patches)
                {
                    var offset = patch.Block * ElementBytes;
                    if (offset < 0 || offset + ElementBytes > linear.Length)
                        throw new InvalidDataException("patch block out of range");
                    Buffer.BlockCopy(patch.Data, 0, linear, offset, ElementBytes);
                }
                var tiled = Swizzle(linear);
                var output = new byte[HeaderLength + tiled.Length];
                Buffer.BlockCopy(source, 0, output, 0, HeaderLength);
                Buffer.BlockCopy(tiled, 0, output, HeaderLength, tiled.Length);
                WriteAtomic(destination, output);
                manifest[relative] = HashBytes(output);
                result.Applied++;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                result.Skipped++;
                Message(result, log, "controller prompts: " + relative + ": " + ex.Message);
            }
        }

        internal static string ApplyTextRules(string xml, IReadOnlyList<TextRule> rules)
        {
            var sb = new StringBuilder(xml);
            foreach (var group in rules.GroupBy(r => r.Language))
            {
                var langOpen = "<" + group.Key + ">";
                var langClose = "</" + group.Key + ">";
                var current = sb.ToString();
                var langStart = current.IndexOf(langOpen, StringComparison.Ordinal);
                if (langStart < 0) throw new InvalidDataException("language block missing: " + group.Key);
                var langEnd = current.IndexOf(langClose, langStart + langOpen.Length, StringComparison.Ordinal);
                if (langEnd < 0) throw new InvalidDataException("unclosed language block: " + group.Key);

                var langBody = current.Substring(langStart, langEnd - langStart);
                foreach (var tagGroup in group.GroupBy(r => r.Tag))
                {
                    var tagOpen = "<" + tagGroup.Key + ">";
                    var tagClose = "</" + tagGroup.Key + ">";
                    var tagStart = langBody.IndexOf(tagOpen, StringComparison.Ordinal);
                    if (tagStart < 0) throw new InvalidDataException("tag missing: " + group.Key + "/" + tagGroup.Key);
                    var contentStart = tagStart + tagOpen.Length;
                    var tagEnd = langBody.IndexOf(tagClose, contentStart, StringComparison.Ordinal);
                    if (tagEnd < 0) throw new InvalidDataException("unclosed tag: " + group.Key + "/" + tagGroup.Key);

                    var content = langBody.Substring(contentStart, tagEnd - contentStart);
                    var updated = content;
                    foreach (var rule in tagGroup)
                    {
                        if (!updated.Contains(rule.Find))
                            throw new InvalidDataException("expected text not found in " + group.Key + "/" + tagGroup.Key);
                        updated = updated.Replace(rule.Find, rule.Replace);
                    }
                    langBody = langBody.Substring(0, contentStart) + updated + langBody.Substring(tagEnd);
                }

                sb.Remove(langStart, langEnd - langStart);
                sb.Insert(langStart, langBody);
            }
            return sb.ToString();
        }

        private static void ApplyTextAssetGroup(string root, string mods, IReadOnlyList<TextAsset> variants,
            Func<string, byte[]?>? archiveReader, Dictionary<string, string> manifest,
            SyncResult result, Action<string>? log)
        {
            if (variants.Count == 0) return;
            var assetName = variants[0].Name;
            var destination = SafeDestination(mods, assetName);
            if (destination == null)
            {
                result.Skipped++;
                Message(result, log, "controller prompts: unsafe text path " + assetName);
                return;
            }
            var relative = RelativeName(assetName);
            if (IsUnsafeChain(mods, destination))
            {
                result.Skipped++;
                Message(result, log, "controller prompts: refusing a linked path for " + relative);
                return;
            }

            var manifestHas = manifest.TryGetValue(relative, out var recorded);
            if (File.Exists(destination))
            {
                if (!manifestHas || !string.Equals(HashFile(destination), recorded, StringComparison.OrdinalIgnoreCase))
                {
                    result.Skipped++;
                    Message(result, log, "controller prompts: kept the user's " + relative);
                    return;
                }
            }

            byte[]? source = ReadGameFile(root, assetName, archiveReader, relative, result, log);
            if (source == null) return;

            var sourceHash = Sha256(source);
            var matched = variants.FirstOrDefault(v => SameHash(sourceHash, v.FileHash));
            if (matched == null)
            {
                result.Skipped++;
                RemoveGenerated(destination, relative, manifest, result, log);
                Message(result, log, "controller prompts: " + relative + " does not match any verified build (" + HashBytes(source).Substring(0, 12) + ")");
                return;
            }

            try
            {
                var hasBom = source.Length >= 3 && source[0] == 0xEF && source[1] == 0xBB && source[2] == 0xBF;
                var encoding = new UTF8Encoding(hasBom);
                var xml = encoding.GetString(source, hasBom ? 3 : 0, source.Length - (hasBom ? 3 : 0));
                var patched = ApplyTextRules(xml, matched.Rules);
                var output = encoding.GetBytes(patched);
                if (hasBom)
                {
                    var withBom = new byte[output.Length + 3];
                    withBom[0] = 0xEF; withBom[1] = 0xBB; withBom[2] = 0xBF;
                    Buffer.BlockCopy(output, 0, withBom, 3, output.Length);
                    output = withBom;
                }
                WriteAtomic(destination, output);
                manifest[relative] = HashBytes(output);
                result.TextsApplied++;
                Message(result, log, "controller prompts: " + relative + " patched (" + HashBytes(source).Substring(0, 12) + ", " + matched.Rules.Count + " rules)");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                result.Skipped++;
                Message(result, log, "controller prompts: " + relative + ": " + ex.Message);
            }
        }

        private static byte[]? ReadGameFile(string root, string assetName, Func<string, byte[]?>? archiveReader,
            string relative, SyncResult result, Action<string>? log)
        {
            try
            {
                var loose = Path.Combine(root, "Build", "RunHybrid", "app0",
                    assetName.Replace('/', Path.DirectorySeparatorChar));
                var source = File.Exists(loose) ? File.ReadAllBytes(loose) : archiveReader?.Invoke(assetName);
                if (source == null)
                {
                    result.Skipped++;
                    Message(result, log, "controller prompts: " + relative + " is not available");
                }
                return source;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                result.Skipped++;
                Message(result, log, "controller prompts: cannot read " + relative + ": " + ex.Message);
                return null;
            }
        }

        private static void RemoveGenerated(string destination, string relative, Dictionary<string, string> manifest,
            SyncResult result, Action<string>? log)
        {
            if (!manifest.TryGetValue(relative, out var recorded)) return;
            if (!File.Exists(destination) || IsReparsePoint(destination)) return;
            if (!string.Equals(HashFile(destination), recorded, StringComparison.OrdinalIgnoreCase))
            {
                manifest.Remove(relative);
                return;
            }
            try
            {
                File.Delete(destination);
                manifest.Remove(relative);
                Message(result, log, "controller prompts: removed a stale " + relative);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        private static void Message(SyncResult result, Action<string>? log, string text)
        {
            result.Messages.Add(text);
            log?.Invoke(text);
        }

        private static bool IsWithin(string root, string path)
        {
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(path, root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsProtected(string mods, IEnumerable<string?>? protectedPaths)
        {
            if (protectedPaths == null) return false;
            foreach (var candidate in protectedPaths)
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                string full;
                try { full = Path.GetFullPath(candidate); }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { continue; }
                if (IsWithin(full, mods) || IsWithin(mods, full)) return true;
            }
            return false;
        }

        private static string RelativeName(string name) => name.Replace('\\', '/');

        private static string? SafeDestination(string modsRoot, string relative)
        {
            var normalized = RelativeName(relative);
            var parts = normalized.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Any(p => p == "." || p == "..")) return null;
            if (Path.IsPathRooted(normalized) || normalized.IndexOf(':') >= 0) return null;
            var candidate = Path.GetFullPath(Path.Combine(modsRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsWithin(modsRoot, candidate) || string.Equals(candidate, modsRoot, StringComparison.OrdinalIgnoreCase)) return null;
            return candidate;
        }

        private static bool IsReparsePoint(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        private static bool IsUnsafeChain(string modsRoot, string destination)
        {
            var directory = Path.GetDirectoryName(destination);
            while (!string.IsNullOrEmpty(directory) && IsWithin(modsRoot, directory) &&
                   !string.Equals(directory, modsRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(directory)) { directory = Path.GetDirectoryName(directory); continue; }
                if (IsReparsePoint(directory)) return true;
                directory = Path.GetDirectoryName(directory);
            }
            return File.Exists(destination) && IsReparsePoint(destination);
        }

        private static void WriteAtomic(string destination, byte[] content)
        {
            var directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrEmpty(directory)) throw new IOException("no destination folder");
            Directory.CreateDirectory(directory);
            var temp = destination + ".tmp";
            File.WriteAllBytes(temp, content);
            if (File.Exists(destination)) File.Replace(temp, destination, null, true);
            else File.Move(temp, destination);
        }

        private static void PruneEmptyDirectories(string modsRoot, IEnumerable<string> directories)
        {
            var root = modsRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var start in directories)
            {
                var directory = start;
                while (!string.IsNullOrEmpty(directory) && !string.Equals(directory, root, StringComparison.OrdinalIgnoreCase) &&
                       IsWithin(root, directory))
                {
                    try
                    {
                        if (!Directory.Exists(directory) || Directory.GetFileSystemEntries(directory).Length != 0) break;
                        Directory.Delete(directory);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        break;
                    }
                    directory = Path.GetDirectoryName(directory);
                }
            }
        }

        private static Dictionary<string, string> ReadManifest(string path)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return files;
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                if (!document.RootElement.TryGetProperty("files", out var entries) ||
                    entries.ValueKind != JsonValueKind.Object) return files;
                foreach (var entry in entries.EnumerateObject())
                    if (entry.Value.ValueKind == JsonValueKind.String)
                        files[entry.Name] = entry.Value.GetString() ?? "";
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                files.Clear();
            }
            return files;
        }

        private static void WriteManifest(string path, Dictionary<string, string> files)
        {
            if (files.Count == 0)
            {
                DeleteManifest(path);
                return;
            }
            var payload = new
            {
                version = 1,
                files
            };
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        private static void DeleteManifest(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        private static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(stream));
        }

        private static string HashBytes(byte[] data)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(data));
        }

        private static string Hex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (var value in bytes) builder.Append(value.ToString("x2"));
            return builder.ToString();
        }

        private static bool SameHash(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            var difference = 0;
            for (var i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }

        private static byte[] Sha256(byte[] data)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(data);
        }

        internal static byte[] Deswizzle(byte[] tiled)
        {
            var elementsWide = 64;
            var elementsHigh = 64;
            var blocksPerRow = 1;
            var linear = new byte[elementsWide * elementsHigh * ElementBytes];
            for (var y = 0; y < elementsHigh; y++)
            {
                for (var x = 0; x < elementsWide; x++)
                {
                    var block = x / BlockElements + blocksPerRow * (y / BlockElements);
                    var source = block * 0x10000 + Thin64KOffset(x % BlockElements, y % BlockElements);
                    var destination = (y * elementsWide + x) * ElementBytes;
                    if (source + ElementBytes > tiled.Length)
                        throw new InvalidDataException("texture is smaller than its tile layout");
                    Buffer.BlockCopy(tiled, source, linear, destination, ElementBytes);
                }
            }
            return linear;
        }

        internal static byte[] Swizzle(byte[] linear)
        {
            var elementsWide = 64;
            var elementsHigh = 64;
            var blocksPerRow = 1;
            var tiled = new byte[blocksPerRow * ((elementsHigh + BlockElements - 1) / BlockElements) * 0x10000];
            for (var y = 0; y < elementsHigh; y++)
            {
                for (var x = 0; x < elementsWide; x++)
                {
                    var block = x / BlockElements + blocksPerRow * (y / BlockElements);
                    var destination = block * 0x10000 + Thin64KOffset(x % BlockElements, y % BlockElements);
                    var source = (y * elementsWide + x) * ElementBytes;
                    if (destination + ElementBytes > tiled.Length || source + ElementBytes > linear.Length)
                        throw new InvalidDataException("texture is larger than its tile layout");
                    Buffer.BlockCopy(linear, source, tiled, destination, ElementBytes);
                }
            }
            return tiled;
        }

        // Gen5 64 KiB block scatter (16-byte elements, BC7): the layout the game's UI textures use.
        private static int Thin64KOffset(int x, int y)
        {
            var offset = 0;
            offset ^= (x << 6) & 0xC0;
            offset ^= (x << 7) & 0x200;
            offset ^= (x << 8) & 0x800;
            offset ^= (x << 9) & 0x2000;
            offset ^= (x << 10) & 0x8000;
            offset ^= (y << 4) & 0x30;
            offset ^= (y << 6) & 0x100;
            offset ^= (y << 7) & 0x400;
            offset ^= (y << 8) & 0x1000;
            offset ^= (y << 9) & 0x4000;
            return offset;
        }

        private static string ReadUtf8(BinaryReader reader)
        {
            var length = reader.ReadUInt16();
            if (length == 0 || length > 1024) throw new InvalidDataException("controller prompt string is invalid");
            return Encoding.UTF8.GetString(reader.ReadBytes(length));
        }

        private static PromptBundle LoadBundle()
        {
            using var stream = typeof(ControllerPrompts).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException("controller prompt data is missing");
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);
            var magic = reader.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != (byte)'A' || magic[1] != (byte)'H' || magic[2] != (byte)'C' || magic[3] != (byte)'P')
                throw new InvalidDataException("controller prompt data has a wrong signature");
            var version = reader.ReadUInt32();
            if (version != 1 && version != 2) throw new InvalidDataException("controller prompt data has an unsupported version");

            var texCount = reader.ReadUInt32();
            if (texCount > 512) throw new InvalidDataException("controller prompt data is unreasonably large");
            var textures = new List<PromptAsset>((int)texCount);
            for (var i = 0; i < texCount; i++)
            {
                var name = ReadUtf8(reader);
                if (reader.ReadByte() != 32) throw new InvalidDataException("controller prompt hash is invalid");
                var hash = reader.ReadBytes(32);
                var patchCount = reader.ReadUInt32();
                if (patchCount > 20000) throw new InvalidDataException("controller prompt patch table is invalid");
                var patches = new List<PromptPatch>((int)patchCount);
                var seen = new HashSet<int>();
                for (var p = 0; p < patchCount; p++)
                {
                    var block = reader.ReadInt32();
                    if (block < 0 || block >= 64 * 64 || !seen.Add(block))
                        throw new InvalidDataException("controller prompt patch block is invalid: " + name);
                    patches.Add(new PromptPatch(block, reader.ReadBytes(ElementBytes)));
                }
                textures.Add(new PromptAsset(name, hash, patches));
            }

            var texts = new List<TextAsset>();
            if (version >= 2)
            {
                var textCount = reader.ReadUInt32();
                if (textCount > 64) throw new InvalidDataException("controller prompt text table is invalid");
                for (var i = 0; i < textCount; i++)
                {
                    var name = ReadUtf8(reader);
                    if (reader.ReadByte() != 32) throw new InvalidDataException("controller prompt text hash is invalid");
                    var hash = reader.ReadBytes(32);
                    var ruleCount = reader.ReadUInt32();
                    if (ruleCount > 4096) throw new InvalidDataException("controller prompt text rules are invalid");
                    var rules = new List<TextRule>((int)ruleCount);
                    for (var r = 0; r < ruleCount; r++)
                        rules.Add(new TextRule(ReadUtf8(reader), ReadUtf8(reader), ReadUtf8(reader), ReadUtf8(reader)));
                    texts.Add(new TextAsset(name, hash, rules));
                }
            }

            return new PromptBundle(textures, texts);
        }
    }
}
