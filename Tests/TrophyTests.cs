using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services.Trophies;

// Headless checks of the launcher's trophy code on synthetic packages; nothing from the game is used.
static class TrophyTests
{
    // std::filesystem::rename in AnyPS5's TrophyStore: an atomic replace of the record.
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool MoveFileEx(string from, string to, int flags);

    static int failures;
    static int checks;
    static string temp = "";

    static void Check(bool condition, string what)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + what);
    }

    static byte[] Ucp(IList<(string Name, byte[] Data)> files, uint magic = 0xB228C60A, int lengthBias = 0)
    {
        const int header = 0x40, tocHeader = 0x20, entry = 0x40;
        int toc = header;
        long offset = toc + tocHeader + files.Count * entry;
        var data = new MemoryStream();
        var table = new byte[tocHeader + files.Count * entry];
        var body = new MemoryStream();
        for (int i = 0; i < files.Count; i++)
        {
            var name = Encoding.ASCII.GetBytes(files[i].Name);
            Array.Copy(name, 0, table, tocHeader + i * entry, name.Length);
            Put(table, tocHeader + i * entry + 0x20, (ulong)(offset + body.Length), 8);
            Put(table, tocHeader + i * entry + 0x28, (ulong)(files[i].Data.Length + (i == 0 ? lengthBias : 0)), 8);
            body.Write(files[i].Data, 0, files[i].Data.Length);
        }
        long size = offset + body.Length;
        var head = new byte[header];
        Put(head, 0, magic, 4);
        Put(head, 4, 1, 4);
        Put(head, 8, (ulong)size, 8);
        Put(head, 0x10, (ulong)files.Count, 4);
        Put(head, 0x14, (ulong)toc, 4);
        data.Write(head, 0, head.Length);
        data.Write(table, 0, table.Length);
        body.Position = 0;
        body.CopyTo(data);
        return data.ToArray();
    }

    static void Put(byte[] buffer, int at, ulong value, int size)
    {
        for (int i = size - 1; i >= 0; i--) { buffer[at + i] = (byte)value; value >>= 8; }
    }

    static byte[] Text(string s) => Encoding.UTF8.GetBytes(s);

    const string Conf = "{\"defaultLanguage\":\"en-GB\",\"trophyNpCommId\":\"NPWR00000_00\",\"trophies\":[" +
        "{\"id\":\"0000\",\"grade\":\"P\",\"hidden\":false}," +
        "{\"id\":\"0001\",\"grade\":\"G\",\"platinumTrophyId\":\"0000\"}," +
        "{\"id\":\"0002\",\"grade\":\"S\",\"platinumTrophyId\":\"0000\",\"unlockCondition\":{\"udsStatId\":\"270\",\"comparator\":\"ge\",\"targetValue\":\"40\",\"progressive\":true}}," +
        "{\"id\":\"0003\",\"grade\":\"B\",\"hidden\":true,\"platinumTrophyId\":\"0000\"}," +
        "{\"id\":\"0004\",\"grade\":\"B\",\"hidden\":true,\"platinumTrophyId\":\"0000\"}," +
        "{\"id\":\"0005\",\"grade\":\"B\",\"groupId\":\"0001\"}]}";

    static string Meta(string prefix) => "{\"metadata\":{\"titleMetadata\":{\"name\":\"" + prefix + "Synthetic\"}," +
        "\"groupMetadata\":[{\"id\":\"0001\",\"name\":\"" + prefix + "Extra\"}],\"trophyMetadata\":[" +
        "{\"id\":\"0000\",\"name\":\"" + prefix + "All Done\",\"detail\":\"Earn every trophy\"}," +
        "{\"id\":\"0001\",\"name\":\"" + prefix + "Golden\",\"detail\":\"Find the gold\"}," +
        "{\"id\":\"0002\",\"name\":\"" + prefix + "Collector\",\"detail\":\"Collect 40 things\"}," +
        "{\"id\":\"0003\",\"name\":\"" + prefix + "Secret Door\",\"detail\":\"Open the secret door\"}," +
        "{\"id\":\"0004\",\"name\":\"" + prefix + "Secret Boss\",\"detail\":\"Beat the secret boss\"}," +
        "{\"id\":\"0005\",\"name\":\"" + prefix + "Extra Stage\",\"detail\":\"Clear the extra stage\"}]}}";

    static byte[] ValidPackage() => Ucp(new List<(string, byte[])>
    {
        ("tropconf.json", Text(Conf)),
        ("tropmeta_en-US.json", Text(Meta(""))),
        ("tropmeta_ja-JP.json", Text(Meta("JP "))),
        ("trop0001.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 }),
        ("trop0003.png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 4, 5, 6 }),
    });

    static string Root(string name, byte[]? package, string? unlocks = null, string? stats = null)
    {
        var root = Path.Combine(temp, name);
        Directory.CreateDirectory(root);
        if (package != null)
        {
            var dir = Path.Combine(root, "Build", "RunHybrid", "app0", "sce_sys", "trophy2");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "trophy00.ucp"), package);
        }
        var trophy = Path.Combine(root, "Build", "RunHybrid", "_trophy");
        if (unlocks != null || stats != null) Directory.CreateDirectory(trophy);
        if (unlocks != null) File.WriteAllText(Path.Combine(trophy, "268435456_0.txt"), unlocks);
        if (stats != null) File.WriteAllText(Path.Combine(trophy, "268435456_0.stats.txt"), stats);
        return root;
    }

    static void Metadata()
    {
        var package = TrophyPackage.Load(new MemoryUcpSource(ValidPackage()), "en-US");
        Check(package.Trophies.Count == 6 && package.Title == "Synthetic" && package.Language == "en-US", "valid package loads");
        Check(package.Languages.SequenceEqual(new[] { "en-US", "ja-JP" }), "languages are listed");
        Check(package.Trophies.Count(t => t.Grade == TrophyGrade.Bronze) == 3 && package.Trophies.Count(t => t.Hidden) == 2, "grades and hidden flags");
        Check(package.Trophies.First(t => t.Id == 2).Progressive && package.Trophies.First(t => t.Id == 2).Target == 40, "progressive target");
        Check(package.Groups[1] == "Extra" && package.Groups[-1] == "Synthetic", "groups");
        Check(TrophyPackage.Load(new MemoryUcpSource(ValidPackage()), "ja-JP").Trophies[1].Name == "JP Golden", "localized texts");
        Check(TrophyPackage.Load(new MemoryUcpSource(ValidPackage()), "fr-FR").Language == "en-US", "missing language falls back to en-US");
        Check(package.IconBytes(1)?.Length == 7 && package.IconBytes(2) == null, "icons present and missing");
        Check(TrophyLoader.LanguageTag(0) == "ja-JP" && TrophyLoader.LanguageTag(17) == "pt-BR" && TrophyLoader.LanguageTag(99) == "en-US", "language tags");

        Expect(() => TrophyPackage.Load(new MemoryUcpSource(Ucp(new List<(string, byte[])> { ("tropconf.json", Text(Conf)) }, 0x12345678)), "en-US"), "bad magic is refused");
        Expect(() => TrophyPackage.Load(new MemoryUcpSource(ValidPackage().Take(100).ToArray()), "en-US"), "truncated package is refused");
        Expect(() => TrophyPackage.Load(new MemoryUcpSource(Ucp(new List<(string, byte[])> { ("tropconf.json", Text(Conf)) }, lengthBias: 1 << 20)), "en-US"), "out-of-bounds entry is refused");
        Expect(() => TrophyPackage.Load(new MemoryUcpSource(Ucp(new List<(string, byte[])> { ("tropconf.json", Text("{not json")), ("tropmeta_en-US.json", Text(Meta(""))) })), "en-US"), "invalid JSON is refused");
        Expect(() => TrophyPackage.Load(new MemoryUcpSource(Ucp(new List<(string, byte[])> { ("tropconf.json", Text(Conf)) })), "en-US"), "package without texts is refused");
        Expect(() => TrophyPackage.Load(new MemoryUcpSource(new byte[3]), "en-US"), "tiny file is refused");
    }

    static void Expect(Action action, string what)
    {
        try { action(); Check(false, what); }
        catch (InvalidDataException) { Check(true, what); }
        catch (EndOfStreamException) { Check(true, what); }
    }

    static void Progress()
    {
        Check(TrophyProgress.TickToLocalTime(63931758351176030UL)?.ToUniversalTime() == new DateTime(639317583511760300L, DateTimeKind.Utc), "AnyPS5 ticks are microseconds since 0001");
        Check(TrophyProgress.TickToLocalTime(63931758351176030UL)?.Year == 2026, "an unlock tick is a 2026 date");
        Check(TrophyProgress.TickToLocalTime(0) == null && TrophyProgress.TickToLocalTime(ulong.MaxValue) == null, "invalid ticks");

        var root = Root("progress", ValidPackage(), "3 63931726578379202\n1 63931758351176030\n", "270 12\n");
        var result = TrophyLoader.Load(root, null, 1);
        var catalog = result.Catalog!;
        Check(result.Message == null && catalog.Summary.Unlocked == 2 && catalog.Summary.Total == 6, "existing progress is read");
        Check(catalog.Rows.First(r => r.Id == 1).UnlockedAt.HasValue, "unlock time is shown");
        Check(catalog.Rows.First(r => r.Id == 2).ProgressText == "12 / 40" && !catalog.Rows.First(r => r.Id == 2).Unlocked, "progressive stat");
        Check(catalog.Summary.GradeText(TrophyGrade.Gold) == "1 / 1" && catalog.Summary.GradeText(TrophyGrade.Bronze) == "1 / 3", "per-grade counts");
        Check(catalog.Summary.CountPercent == 33, "percentage by count");
        Check(catalog.Summary.WeightedPercent == 7 * 100 / 11, "weighted percentage (Gold 6, Silver 2, Bronze 1)");
        Check(TrophyLoader.Load(root, null, 1).Catalog!.Summary.Unlocked == 2, "progress survives a reload");

        var duplicate = TrophyLoader.Load(Root("duplicate", ValidPackage(), "1 5\n1 6\n"), null, 1);
        Check(duplicate.Message != null && duplicate.Catalog!.Summary.Unlocked == 0, "duplicate unlock lines are reported, not guessed");
        var corrupt = TrophyLoader.Load(Root("corrupt", ValidPackage(), "garbage\n"), null, 1);
        Check(corrupt.Message != null, "corrupt progress is reported");
        var platinum = TrophyLoader.Load(Root("platinum", ValidPackage(), "0 7\n1 7\n2 7\n3 7\n4 7\n"), null, 1).Catalog!;
        Check(platinum.Summary.GradeText(TrophyGrade.Platinum) == "1 / 1" && platinum.Rows.First(r => r.Id == 2).ProgressText == "40 / 40", "platinum and earned progress");
        var other = Root("labels", ValidPackage(), "1 5\n");
        File.WriteAllText(Path.Combine(other, "Build", "RunHybrid", "_trophy", "268435456_1.txt"), "2 5\n");
        Check(TrophyLoader.Load(other, null, 1).Catalog!.Summary.Unlocked == 1, "other service labels are not mixed in");

        // The game replaces its record while the launcher reads it.
        var live = Root("live", ValidPackage(), "1 5\n");
        var record = Path.Combine(live, "Build", "RunHybrid", "_trophy", "268435456_0.txt");
        var stop = false;
        var writer = new Thread(() =>
        {
            int n = 0;
            while (!Volatile.Read(ref stop))
            {
                var tmp = record + ".tmp";
                File.WriteAllText(tmp, "1 5\n" + (n++ % 2 == 0 ? "2 9\n" : ""));
                MoveFileEx(tmp, record, 1);
            }
        });
        writer.Start();
        int read = 0;
        for (int i = 0; i < 200; i++)
        {
            var loaded = TrophyLoader.Load(live, null, 1);
            if (loaded.Catalog != null && loaded.Catalog.Summary.Unlocked >= 1 && loaded.Message == null) read++;
        }
        Volatile.Write(ref stop, true);
        writer.Join();
        Check(read == 200, "concurrent reads succeed (" + read + "/200)");
    }

    static void Catalog()
    {
        var catalog = TrophyLoader.Load(Root("catalog", ValidPackage(), "3 63931726578379202\n1 63931758351176030\n"), null, 1).Catalog!;
        var masked = catalog.Rows.First(r => r.Id == 4);
        Check(masked.Masked && masked.DisplayName == TrophyRow.HiddenName && masked.DisplayDetail == TrophyRow.HiddenDetail, "locked hidden trophy is masked");
        Check(!catalog.Rows.First(r => r.Id == 3).Masked && catalog.Rows.First(r => r.Id == 3).DisplayName == "Secret Door", "earned hidden trophy is revealed");
        Check(catalog.Query(TrophyFilter.All, "boss", TrophySort.Default).Count == 0, "search never reveals a locked hidden trophy");
        Check(catalog.Query(TrophyFilter.All, "secret", TrophySort.Default).Select(r => r.Id).SequenceEqual(new[] { 3 }), "search finds the earned hidden trophy");
        Check(catalog.Query(TrophyFilter.All, "collect 40", TrophySort.Default).Count == 1, "search covers descriptions");
        Check(catalog.Query(TrophyFilter.Hidden, null, TrophySort.Default).Count == 2, "hidden filter");
        Check(catalog.Query(TrophyFilter.Unlocked, null, TrophySort.Default).Count == 2 && catalog.Query(TrophyFilter.Locked, null, TrophySort.Default).Count == 4, "lock filters");
        Check(catalog.Query(TrophyFilter.Bronze, null, TrophySort.Default).Count == 3 && catalog.Query(TrophyFilter.Platinum, null, TrophySort.Default).Count == 1, "grade filters");
        Check(catalog.Query(TrophyFilter.All, null, TrophySort.RecentlyUnlocked).Take(2).Select(r => r.Id).SequenceEqual(new[] { 1, 3 }), "recently unlocked order");
        Check(catalog.Query(TrophyFilter.All, null, TrophySort.Grade).First().Grade == TrophyGrade.Platinum, "grade order");
        Check(catalog.Query(TrophyFilter.All, null, TrophySort.Name).Last().Masked, "name order keeps masked trophies last");
        Check(catalog.Query(TrophyFilter.Silver, null, TrophySort.Default).Single().HasProgress, "progress bar data");
        Check(!masked.HasProgress, "a masked trophy shows no progress");
    }

    static void Locations()
    {
        var none = TrophyLoader.Load(Path.Combine(temp, "nothing"), null, 1);
        Check(none.Catalog == null && none.Message != null && none.Message.Contains("Installation"), "missing package explains what to do");
        var broken = TrophyLoader.Load(Root("broken", new byte[200]), null, 1);
        Check(broken.Catalog == null && broken.Message != null && broken.Message.Contains("untouched"), "unreadable package keeps progress");
        var dump = Path.Combine(temp, "dump");
        Directory.CreateDirectory(Path.Combine(dump, "sce_sys", "trophy2"));
        File.WriteAllBytes(Path.Combine(dump, "sce_sys", "trophy2", "trophy00.ucp"), ValidPackage());
        Check(TrophyLoader.Load(Path.Combine(temp, "empty-root"), dump, 1).Catalog?.Rows.Count == 6, "dump folder fallback");
        var archive = Path.Combine(temp, "game.zar");
        File.WriteAllBytes(archive, new byte[] { 1 });
        string? asked = null;
        var zar = TrophyLoader.Load(Path.Combine(temp, "empty-root"), archive, 1, (path, entry) => { asked = entry; return ValidPackage(); });
        Check(zar.Catalog?.Rows.Count == 6 && asked == "sce_sys/trophy2/trophy00.ucp", "archive entry fallback reads one entry");
    }

    static void Settings()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var fresh = JsonSerializer.Deserialize<AppSettings>("{}", options)!;
        Check(fresh.TrophyNotifications && fresh.TrophyNotificationPosition == "top_right" && fresh.TrophyNotificationDuration == 5 &&
              fresh.TrophyNotificationSize == 100 && fresh.TrophyNotificationSound && fresh.TrophyNotificationVolume == 70, "defaults");
        var invalid = JsonSerializer.Deserialize<AppSettings>("{\"trophyNotificationPosition\":\"middle\",\"trophyNotificationDuration\":99,\"trophyNotificationSize\":110,\"trophyNotificationVolume\":33,\"rumble\":2}", options)!;
        invalid.NormalizeTrophyNotifications();
        Check(invalid.TrophyNotificationPosition == "top_right" && invalid.TrophyNotificationDuration == 5 && invalid.TrophyNotificationSize == 100 &&
              invalid.TrophyNotificationVolume == 70 && invalid.Rumble == 2, "invalid values fall back, other settings kept");
        var saved = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { TrophyNotifications = false, TrophyNotificationPosition = "bottom_left", TrophyNotificationVolume = 35 }), options)!;
        Check(!saved.TrophyNotifications && saved.TrophyNotificationPosition == "bottom_left" && saved.TrophyNotificationVolume == 35, "settings persist");
        saved.ResetTrophyNotifications();
        Check(saved.TrophyNotifications && saved.TrophyNotificationPosition == "top_right" && saved.TrophyNotificationVolume == 70, "restore defaults");
        var env = TrophyNotificationOptions.Environment(false, "bottom_center", 10, 150, false, 35);
        Check(env["ASTROHYBRID_TROPHY_NOTIFICATIONS"] == "0" && env["ASTROHYBRID_TROPHY_POSITION"] == "bottom_center" && env["ASTROHYBRID_TROPHY_DURATION"] == "10" &&
              env["ASTROHYBRID_TROPHY_SIZE"] == "150" && env["ASTROHYBRID_TROPHY_SOUND"] == "0" && env["ASTROHYBRID_TROPHY_VOLUME"] == "35", "environment for the game");
        Check(TrophyNotificationOptions.PositionKeys.Length == 6 && TrophyNotificationOptions.Durations.First() == 3 && TrophyNotificationOptions.Durations.Last() == 10, "choices");
    }

    static void Notices()
    {
        long total = TrophyNoticeTimeline.TotalMs(5);
        Check(total == 5000 && TrophyNoticeTimeline.TotalMs(1) == 3000 && TrophyNoticeTimeline.TotalMs(60) == 10000, "duration bounds");
        Check(TrophyNoticeTimeline.At(0, total).Phase == TrophyNoticePhase.Enter && TrophyNoticeTimeline.At(2000, total).Visibility == 1.0, "timeline");
        Check(TrophyNoticeTimeline.At(total, total).Phase == TrophyNoticePhase.Done, "card leaves on time");

        var wav = TrophyChime.Wav(70);
        Check(wav.Length == 44 + TrophyChime.Synthesize().Length * 2 && Encoding.ASCII.GetString(wav, 0, 4) == "RIFF", "chime WAV");
        Check(TrophyChime.Wav(0).Skip(44).All(b => b == 0), "volume 0 is silent");
        Check(TrophyChime.Wav(100).Skip(44).Any(b => b != 0), "volume 100 is audible");

        var root = Root("preview", ValidPackage(), "1 5\n");
        var trophyDir = Path.Combine(root, "Build", "RunHybrid", "_trophy");
        var before = string.Join("|", Directory.GetFiles(trophyDir).Select(f => f + File.ReadAllText(f)));
        var package = TrophyLoader.Load(root, null, 1).Package;
        var random = new Random(3);
        var four = TrophyPreview.Cards(5, package, random);
        Check(four.Select(c => c.Grade).SequenceEqual(new[] { TrophyGrade.Bronze, TrophyGrade.Silver, TrophyGrade.Gold, TrophyGrade.Platinum }), "All Four shows each grade in order");
        Check(four.All(c => c.Name.EndsWith("(Preview)")), "previews are labelled");
        Check(TrophyPreview.Cards(1, package, random).Single().Name == "Silver Trophy (Preview)", "single grade preview");
        Check(TrophyPreview.Cards(0, null, random).Single().Icon == null, "preview without a package uses the generic icon");
        Check(TrophyPreview.Cards(4, package, random).Count == 1, "random preview");
        var after = string.Join("|", Directory.GetFiles(trophyDir).Select(f => f + File.ReadAllText(f)));
        Check(before == after, "previews never write trophy progress");
    }

    static int Main(string[] args)
    {
        temp = args[0];
        Metadata();
        Progress();
        Catalog();
        Locations();
        Settings();
        Notices();
        Console.WriteLine(failures == 0 ? "all " + checks + " trophy checks passed" : failures + " of " + checks + " trophy checks failed");
        return failures == 0 ? 0 : 1;
    }
}
