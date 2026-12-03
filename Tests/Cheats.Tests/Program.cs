using System.Text.Json;
using AstroHybrid.App.Models;

int failures = 0;

void Check(bool condition, string name)
{
    if (!condition)
    {
        Console.Error.WriteLine("FAIL: " + name);
        failures++;
    }
}

void Same<T>(T expected, T actual, string name)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        Console.Error.WriteLine($"FAIL: {name}: expected {expected}, got {actual}");
        failures++;
    }
}

Same(5, CheatCatalog.All.Length, "registry count");
Same(CheatId.JumpHeight, CheatCatalog.All[0].Id, "internal id: jump");
Same(CheatId.InfiniteGlide, CheatCatalog.All[1].Id, "internal id: glide");
Same(CheatId.InfiniteHealth, CheatCatalog.All[2].Id, "internal id: health");
Same(CheatId.MovementSpeed, CheatCatalog.All[3].Id, "internal id: speed");
Same(CheatId.CoinMultiplier, CheatCatalog.All[4].Id, "internal id: coins");
Same("Invincibility", CheatCatalog.Get(CheatId.InfiniteHealth).Label, "Invincibility label");
Same("cheatInfiniteHealth", CheatCatalog.Get(CheatId.InfiniteHealth).Key, "Invincibility key preserved");
Same("ASTROHYBRID_CHEAT_INFINITE_HEALTH", CheatCatalog.Get(CheatId.InfiniteHealth).EnvironmentVariable,
    "Invincibility env preserved");
Check(CheatCatalog.DisplayOrder.SequenceEqual(new[]
{
    CheatId.InfiniteHealth,
    CheatId.InfiniteGlide,
    CheatId.JumpHeight,
    CheatId.MovementSpeed,
    CheatId.CoinMultiplier
}), "display order: Invincibility, Infinite Glide, Jump Height, Movement Speed, Coin Multiplier");
Check(CheatCatalog.Ordered.Select(c => c.Label).SequenceEqual(new[]
{
    "Invincibility",
    "Infinite Glide",
    "Jump Height",
    "Movement Speed",
    "Coin Multiplier"
}), "ordered labels match display order");

foreach (var info in CheatCatalog.All)
{
    Check(info.Choices.Length >= 2, info.Id + ": at least Off and one value");
    Same(0, info.Choices[0].Value, info.Id + ": first choice is Off");
    Same("0", info.Choices[0].Saved, info.Id + ": Off saved value");
    Same("Off", info.Choices[0].Label, info.Id + ": Off label");
    Check(info.EnvironmentVariable.StartsWith("ASTROHYBRID_CHEAT_", StringComparison.Ordinal),
        info.Id + ": environment variable");
    Check(!string.IsNullOrWhiteSpace(info.Key) && !string.IsNullOrWhiteSpace(info.Label) &&
          !string.IsNullOrWhiteSpace(info.Help), info.Id + ": text");
    Same(0, CheatCatalog.OffValue(info.Id), info.Id + ": default Off");
    Check(CheatCatalog.IsOff(info.Id, CheatCatalog.OffValue(info.Id)), info.Id + ": IsOff");
    Check(!CheatCatalog.IsListed(info.Id, 12345), info.Id + ": invalid value is not listed");
    Same(CheatCatalog.OffValue(info.Id), CheatCatalog.Sanitize(info.Id, 12345), info.Id + ": invalid sanitizes Off");
    Same(CheatCatalog.OffValue(info.Id), CheatCatalog.Sanitize(info.Id, -1), info.Id + ": negative sanitizes Off");
    int next = CheatCatalog.Next(info.Id, info.Choices[^1].Value);
    Same(info.Choices[0].Value, next, info.Id + ": next wraps to Off");
    for (int i = 0; i < info.Choices.Length; i++)
    {
        Same(i, CheatCatalog.IndexOf(info.Id, info.Choices[i].Value), info.Id + ": index " + i);
        Same(info.Choices[i].Value, CheatCatalog.ValueAt(info.Id, i), info.Id + ": value " + i);
        Same(info.Choices[i].Label, CheatCatalog.Label(info.Id, info.Choices[i].Value), info.Id + ": label " + i);
    }
}

Check(CheatCatalog.Labels(CheatId.JumpHeight).SequenceEqual(new[] { "Off", "1.5x", "2x", "3x", "4x", "6x", "10x" }), "jump labels");
Check(CheatCatalog.Labels(CheatId.CoinMultiplier).SequenceEqual(new[] { "Off", "2x", "5x", "10x", "50x", "100x" }), "coin labels");
Check(CheatCatalog.Labels(CheatId.InfiniteGlide).SequenceEqual(new[] { "Off", "On" }), "glide labels");

uint all = (1u << CheatCatalog.All.Length) - 1u;
Same(all, CheatCatalog.SupportedMask("PPSA21567", "01.019.000"), "01.019 supported");
Same(0u, CheatCatalog.SupportedMask("PPSA21564", "01.007.000"), "01.007 unavailable");
Same(0u, CheatCatalog.SupportedMask("UNKNOWN", "01.019.000"), "unknown title unavailable");
Same(0u, CheatCatalog.SupportedMask("PPSA21567", "01.007.000"), "wrong version unavailable");
Check(CheatCatalog.IsSupported(CheatId.JumpHeight, "PPSA21567", "01.019.000"), "jump supported on 01.019");
Check(!CheatCatalog.IsSupported(CheatId.JumpHeight, "PPSA21564", "01.007.000"), "jump unavailable on 01.007");

var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
var oldFile = JsonSerializer.Deserialize<AstroHybrid.App.Models.AppSettings>("{}", jsonOptions)!;
Same(0, oldFile.CheatJumpHeight, "old file jump default");
Same(0, oldFile.CheatInfiniteGlide, "old file glide default");
Same(0, oldFile.CheatInfiniteHealth, "old file health default");
Same(0, oldFile.CheatMovementSpeed, "old file speed default");
Same(0, oldFile.CheatCoinMultiplier, "old file coin default");

var invalid = JsonSerializer.Deserialize<AstroHybrid.App.Models.AppSettings>(
    "{\"cheatJumpHeight\":999,\"cheatInfiniteGlide\":7,\"cheatInfiniteHealth\":-4," +
    "\"cheatMovementSpeed\":31,\"cheatCoinMultiplier\":101}", jsonOptions)!;
invalid.Sanitize();
Same(0, invalid.CheatJumpHeight, "invalid jump sanitized");
Same(0, invalid.CheatInfiniteGlide, "invalid glide sanitized");
Same(0, invalid.CheatInfiniteHealth, "invalid health sanitized");
Same(0, invalid.CheatMovementSpeed, "invalid speed sanitized");
Same(0, invalid.CheatCoinMultiplier, "invalid coin sanitized");

var valid = new AstroHybrid.App.Models.AppSettings
{
    CheatJumpHeight = 20,
    CheatInfiniteGlide = 1,
    CheatInfiniteHealth = 1,
    CheatMovementSpeed = 30,
    CheatCoinMultiplier = 50
};
valid.Sanitize();
Same(20, valid.CheatJumpHeight, "valid jump kept");
Same(1, valid.CheatInfiniteGlide, "valid glide kept");
Same(1, valid.CheatInfiniteHealth, "valid health kept");
Same(30, valid.CheatMovementSpeed, "valid speed kept");
Same(50, valid.CheatCoinMultiplier, "valid coin kept");

string roundTripJson = JsonSerializer.Serialize(valid, new JsonSerializerOptions { WriteIndented = true });
var roundTrip = JsonSerializer.Deserialize<AstroHybrid.App.Models.AppSettings>(roundTripJson, jsonOptions)!;
roundTrip.Sanitize();
Same(valid.CheatJumpHeight, roundTrip.CheatJumpHeight, "round-trip jump");
Same(valid.CheatInfiniteGlide, roundTrip.CheatInfiniteGlide, "round-trip glide");
Same(valid.CheatInfiniteHealth, roundTrip.CheatInfiniteHealth, "round-trip health");
Same(valid.CheatMovementSpeed, roundTrip.CheatMovementSpeed, "round-trip speed");
Same(valid.CheatCoinMultiplier, roundTrip.CheatCoinMultiplier, "round-trip coin");

// Reset All returns every row to Off; the JSON names are the contract with the native header.
string resetJson = JsonSerializer.Serialize(new AstroHybrid.App.Models.AppSettings());
foreach (var info in CheatCatalog.All)
{
    Check(resetJson.Contains("\"" + info.Key + "\"", StringComparison.Ordinal), info.Key + ": saved in JSON");
}

// Each displayed row reads and writes only its own saved key, whatever its position.
foreach (var id in CheatCatalog.DisplayOrder)
{
    var info = CheatCatalog.Get(id);
    var single = new AstroHybrid.App.Models.AppSettings();
    int value = info.Choices[^1].Value;
    single.SetCheat(id, value);
    Same(value, single.GetCheat(id), info.Label + ": row reads back its value");
    using var saved = JsonDocument.Parse(JsonSerializer.Serialize(single));
    foreach (var other in CheatCatalog.All)
    {
        int expected = other.Id == id ? value : CheatCatalog.OffValue(other.Id);
        Same(expected, saved.RootElement.GetProperty(other.Key).GetInt32(), info.Label + " row -> " + other.Key);
    }
}

// The launcher's Reset All Cheats sets every saved key Off.
var launcherReset = new AstroHybrid.App.Models.AppSettings
{
    CheatJumpHeight = 100, CheatInfiniteGlide = 1, CheatInfiniteHealth = 1, CheatMovementSpeed = 40, CheatCoinMultiplier = 100
};
foreach (var info in CheatCatalog.All) launcherReset.SetCheat(info.Id, CheatCatalog.OffValue(info.Id));
foreach (var info in CheatCatalog.All)
{
    Check(CheatCatalog.IsOff(info.Id, launcherReset.GetCheat(info.Id)), info.Key + ": launcher reset turns it Off");
}

foreach (var info in CheatCatalog.All)
{
    string choices = string.Join(";", info.Choices.Select(c => $"{c.Value}:{c.Saved}:{c.Label}"));
    Console.WriteLine($"PARITY|{(int)info.Id}|{info.Key}|{info.Label}|{info.EnvironmentVariable}|{choices}");
}

Console.WriteLine(failures == 0 ? "Launcher cheat tests passed" : $"{failures} launcher cheat test(s) failed");
return failures == 0 ? 0 : 1;
