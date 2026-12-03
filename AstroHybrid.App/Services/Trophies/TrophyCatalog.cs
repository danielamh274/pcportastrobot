using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AstroHybrid.App.Services.Trophies
{
    public enum TrophyFilter { All, Unlocked, Locked, Hidden, Platinum, Gold, Silver, Bronze }

    public enum TrophySort { Default, RecentlyUnlocked, Name, Grade }

    public sealed class TrophyRow
    {
        public const string HiddenName = "Hidden Trophy";
        public const string HiddenDetail = "Earn this trophy to reveal it.";

        public TrophyDefinition Definition { get; }
        public bool Unlocked { get; }
        public DateTime? UnlockedAt { get; }
        public ulong? ProgressValue { get; }
        public ulong? ProgressTarget { get; }

        public TrophyRow(TrophyDefinition definition, bool unlocked, DateTime? unlockedAt, ulong? progressValue, ulong? progressTarget)
        {
            Definition = definition;
            Unlocked = unlocked;
            UnlockedAt = unlockedAt;
            ProgressValue = progressValue;
            ProgressTarget = progressTarget;
        }

        public int Id => Definition.Id;
        public TrophyGrade Grade => Definition.Grade;
        // A locked hidden trophy shows nothing of itself: not its name, text or icon.
        public bool Masked => Definition.Hidden && !Unlocked;
        public string DisplayName => Masked ? HiddenName :
            Definition.Name.Length > 0 ? Definition.Name : "Trophy " + Definition.Id.ToString(CultureInfo.InvariantCulture);
        public string DisplayDetail => Masked ? HiddenDetail : Definition.Detail;
        public string GradeLabel => TrophyCatalog.GradeLabel(Grade);
        public bool HasProgress => !Masked && ProgressTarget.HasValue && ProgressTarget.Value > 0;
        public double ProgressFraction => HasProgress ? Math.Min(1.0, (double)(ProgressValue ?? 0) / ProgressTarget!.Value) : 0.0;
        public string ProgressText => HasProgress
            ? (ProgressValue ?? 0).ToString(CultureInfo.CurrentCulture) + " / " + ProgressTarget!.Value.ToString(CultureInfo.CurrentCulture)
            : "";
        public string StatusText => Unlocked
            ? (UnlockedAt.HasValue ? "Unlocked " + UnlockedAt.Value.ToString("g", CultureInfo.CurrentCulture) : "Unlocked")
            : "Locked";
    }

    public sealed class TrophySummary
    {
        public int Total { get; internal set; }
        public int Unlocked { get; internal set; }
        public int[] GradeTotals { get; } = new int[5];
        public int[] GradeUnlocked { get; } = new int[5];
        public int CountPercent => Total == 0 ? 0 : Unlocked * 100 / Total;
        // AnyPS5's (and the PS5's) progress: Gold 6, Silver 2, Bronze 1 points; the Platinum counts nothing.
        public int WeightedPercent
        {
            get
            {
                int Points(int[] grades) => grades[(int)TrophyGrade.Gold] * 6 + grades[(int)TrophyGrade.Silver] * 2 + grades[(int)TrophyGrade.Bronze];
                int total = Points(GradeTotals);
                return total == 0 ? 0 : Points(GradeUnlocked) * 100 / total;
            }
        }

        public string GradeText(TrophyGrade grade) =>
            GradeUnlocked[(int)grade].ToString(CultureInfo.CurrentCulture) + " / " + GradeTotals[(int)grade].ToString(CultureInfo.CurrentCulture);
    }

    public sealed class TrophyCatalog
    {
        public TrophyCatalog(IReadOnlyList<TrophyRow> rows)
        {
            Rows = rows;
            Summary = new TrophySummary { Total = rows.Count, Unlocked = rows.Count(r => r.Unlocked) };
            foreach (var row in rows)
            {
                Summary.GradeTotals[(int)row.Grade]++;
                if (row.Unlocked) Summary.GradeUnlocked[(int)row.Grade]++;
            }
        }

        public IReadOnlyList<TrophyRow> Rows { get; }
        public TrophySummary Summary { get; }

        public static TrophyCatalog Build(TrophyPackage package, TrophyProgress progress)
        {
            var rows = new List<TrophyRow>();
            foreach (var trophy in package.Trophies)
            {
                bool unlocked = progress.Unlocks.TryGetValue(trophy.Id, out var tick);
                ulong? target = trophy.Progressive && trophy.Grade != TrophyGrade.Platinum ? trophy.Target : null;
                ulong? value = null;
                if (target.HasValue)
                {
                    progress.Stats.TryGetValue(trophy.StatId ?? ulong.MaxValue, out var stat);
                    value = unlocked ? target : Math.Min(stat, target.Value);
                }
                rows.Add(new TrophyRow(trophy, unlocked, unlocked ? TrophyProgress.TickToLocalTime(tick) : null, value, target));
            }
            return new TrophyCatalog(rows);
        }

        public static string GradeLabel(TrophyGrade grade)
        {
            switch (grade)
            {
                case TrophyGrade.Platinum: return "Platinum";
                case TrophyGrade.Gold: return "Gold";
                case TrophyGrade.Silver: return "Silver";
                case TrophyGrade.Bronze: return "Bronze";
                default: return "";
            }
        }

        public IReadOnlyList<TrophyRow> Query(TrophyFilter filter, string? search, TrophySort sort)
        {
            IEnumerable<TrophyRow> rows = Rows.Where(row => Matches(row, filter));
            var text = (search ?? "").Trim();
            if (text.Length > 0)
            {
                rows = rows.Where(row => row.DisplayName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                                         row.DisplayDetail.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0);
            }
            switch (sort)
            {
                case TrophySort.RecentlyUnlocked:
                    rows = rows.OrderByDescending(r => r.Unlocked).ThenByDescending(r => r.UnlockedAt ?? DateTime.MinValue).ThenBy(r => r.Id);
                    break;
                case TrophySort.Name:
                    rows = rows.OrderBy(r => r.Masked).ThenBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Id);
                    break;
                case TrophySort.Grade:
                    rows = rows.OrderBy(r => r.Grade == TrophyGrade.Unknown ? 9 : (int)r.Grade).ThenBy(r => r.Id);
                    break;
                default:
                    rows = rows.OrderBy(r => r.Id);
                    break;
            }
            return rows.ToList();
        }

        private static bool Matches(TrophyRow row, TrophyFilter filter)
        {
            switch (filter)
            {
                case TrophyFilter.Unlocked: return row.Unlocked;
                case TrophyFilter.Locked: return !row.Unlocked;
                case TrophyFilter.Hidden: return row.Definition.Hidden;
                case TrophyFilter.Platinum: return row.Grade == TrophyGrade.Platinum;
                case TrophyFilter.Gold: return row.Grade == TrophyGrade.Gold;
                case TrophyFilter.Silver: return row.Grade == TrophyGrade.Silver;
                case TrophyFilter.Bronze: return row.Grade == TrophyGrade.Bronze;
                default: return true;
            }
        }
    }

    public sealed class TrophyLoadResult
    {
        public TrophyPackage? Package { get; internal set; }
        public TrophyCatalog? Catalog { get; internal set; }
        public string PackageSource { get; internal set; } = "";
        public string? Message { get; internal set; }
    }

    public static class TrophyLoader
    {
        public const uint ServiceLabel = 0;

        public static readonly string[] LanguageTags =
        {
            "ja-JP", "en-US", "fr-FR", "es-ES", "de-DE", "it-IT", "nl-NL", "pt-PT", "ru-RU", "ko-KR", "zh-Hant",
            "zh-Hans", "fi-FI", "sv-SE", "da-DK", "no-NO", "pl-PL", "pt-BR", "en-GB", "tr-TR", "es-419", "ar-AE",
            "fr-CA", "cs-CZ", "hu-HU", "el-GR", "ro-RO", "th-TH", "vi-VN", "id-ID", "uk-UA"
        };

        public static string LanguageTag(int consoleLanguage) =>
            consoleLanguage >= 0 && consoleLanguage < LanguageTags.Length ? LanguageTags[consoleLanguage] : "en-US";

        public static string TrophyDirectory(string rootDirectory) => Path.Combine(rootDirectory, "Build", "RunHybrid", "_trophy");

        // Order: the setup's app0, the dump folder, then one entry of the chosen .zar.
        public static TrophyLoadResult Load(string rootDirectory, string? gamePath, int consoleLanguage,
                                            Func<string, string, byte[]?>? readArchiveEntry = null)
        {
            var result = new TrophyLoadResult();
            string entryName = "sce_sys/trophy2/trophy" + ServiceLabel.ToString("D2", CultureInfo.InvariantCulture) + ".ucp";
            var candidates = new List<string> { Path.Combine(rootDirectory, "Build", "RunHybrid", "app0", "sce_sys", "trophy2", Path.GetFileName(entryName)) };
            var game = (gamePath ?? "").Trim().Trim('"');
            if (game.Length > 0 && Directory.Exists(game)) candidates.Add(Path.Combine(game, "sce_sys", "trophy2", Path.GetFileName(entryName)));

            IUcpSource? source = null;
            foreach (var candidate in candidates)
            {
                if (!File.Exists(candidate)) continue;
                source = new FileUcpSource(candidate);
                result.PackageSource = candidate;
                break;
            }
            string? problem = null;
            if (source == null && readArchiveEntry != null && File.Exists(game) &&
                string.Equals(Path.GetExtension(game), ".zar", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var bytes = readArchiveEntry(game, entryName);
                    if (bytes != null)
                    {
                        source = new MemoryUcpSource(bytes);
                        result.PackageSource = game;
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
                {
                    problem = ex.Message;
                }
            }
            if (source == null)
            {
                result.Message = problem != null
                    ? "The game's trophy list could not be read from the selected archive (" + problem + ")."
                    : "No trophy list was found. Set up the game on the Installation page; the list comes from your own dump (sce_sys/trophy2).";
                return result;
            }
            try
            {
                result.Package = TrophyPackage.Load(source, LanguageTag(consoleLanguage));
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
            {
                result.Message = "The game's trophy list could not be read (" + ex.Message + "). Your trophy progress is untouched.";
                return result;
            }
            var progress = TrophyProgress.Load(TrophyDirectory(rootDirectory), ServiceLabel);
            result.Catalog = TrophyCatalog.Build(result.Package, progress);
            result.Message = progress.Problem;
            return result;
        }
    }
}
