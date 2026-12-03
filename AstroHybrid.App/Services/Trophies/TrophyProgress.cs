using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace AstroHybrid.App.Services.Trophies
{
    // Read-only view of AnyPS5's trophy store (_trophy/<user>_<label>[.stats].txt); the game replaces the files atomically.
    public sealed class TrophyProgress
    {
        public const int DefaultUserId = 0x10000000;

        public int? UserId { get; private set; }
        public IReadOnlyDictionary<int, ulong> Unlocks { get; private set; } = new Dictionary<int, ulong>();
        public IReadOnlyDictionary<ulong, ulong> Stats { get; private set; } = new Dictionary<ulong, ulong>();
        public string? Problem { get; private set; }

        public static TrophyProgress Load(string trophyDirectory, uint serviceLabel)
        {
            var progress = new TrophyProgress();
            if (!Directory.Exists(trophyDirectory)) return progress;
            string suffix = "_" + serviceLabel.ToString(CultureInfo.InvariantCulture) + ".txt";
            var records = new List<(int User, string Path, DateTime Written)>();
            foreach (var path in Directory.GetFiles(trophyDirectory, "*" + suffix))
            {
                var name = Path.GetFileName(path);
                if (!name.EndsWith(suffix, StringComparison.Ordinal)) continue;
                if (int.TryParse(name.Substring(0, name.Length - suffix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var user))
                    records.Add((user, path, File.GetLastWriteTimeUtc(path)));
            }
            if (records.Count == 0) return progress;
            var chosen = records.FirstOrDefault(r => r.User == DefaultUserId);
            if (chosen.Path == null) chosen = records.OrderByDescending(r => r.Written).First();
            progress.UserId = chosen.User;
            try
            {
                progress.Unlocks = ReadPairs(chosen.Path, s => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture));
                var statsPath = Path.Combine(trophyDirectory, chosen.User.ToString(CultureInfo.InvariantCulture) + "_" +
                                                              serviceLabel.ToString(CultureInfo.InvariantCulture) + ".stats.txt");
                if (File.Exists(statsPath))
                    progress.Stats = ReadPairs(statsPath, s => ulong.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture));
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                progress.Problem = "Trophy progress could not be read right now (" + ex.Message + "). It is unchanged; try Refresh.";
                progress.Unlocks = new Dictionary<int, ulong>();
                progress.Stats = new Dictionary<ulong, ulong>();
            }
            return progress;
        }

        // AnyPS5's tick: microseconds since 0001-01-01 UTC (DateTime counts 100 ns from the same day).
        public static DateTime? TickToLocalTime(ulong tick)
        {
            if (tick == 0 || tick > (ulong)(DateTime.MaxValue.Ticks / 10)) return null;
            return new DateTime((long)tick * 10, DateTimeKind.Utc).ToLocalTime();
        }

        internal static Dictionary<TKey, ulong> ReadPairs<TKey>(string path, Func<string, TKey> parseKey) where TKey : notnull
        {
            string text = ReadShared(path);
            var values = new Dictionary<TKey, ulong>();
            int number = 0;
            foreach (var raw in text.Split('\n'))
            {
                number++;
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                int space = line.IndexOf(' ');
                try
                {
                    if (space <= 0) throw new FormatException();
                    var key = parseKey(line.Substring(0, space));
                    var value = ulong.Parse(line.Substring(space + 1), NumberStyles.None, CultureInfo.InvariantCulture);
                    if (values.ContainsKey(key)) throw new FormatException();
                    values[key] = value;
                }
                catch (Exception ex) when (ex is FormatException || ex is OverflowException)
                {
                    throw new InvalidDataException(Path.GetFileName(path) + " line " + number + " is malformed");
                }
            }
            return values;
        }

        // The game may be replacing the file: share every access and retry briefly.
        private static string ReadShared(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (stream.Length > (1 << 20)) throw new InvalidDataException(Path.GetFileName(path) + " is too large");
                    using var reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < 6)
                {
                    Thread.Sleep(25);
                }
            }
        }
    }
}
