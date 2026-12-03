using System;
using System.Collections.Generic;
using System.Linq;

namespace AstroHybrid.App.Models
{
    public enum CheatKind
    {
        Toggle,
        Multiplier
    }

    public enum CheatId
    {
        JumpHeight,
        InfiniteGlide,
        InfiniteHealth,
        MovementSpeed,
        CoinMultiplier
    }

    public sealed class CheatChoice
    {
        public CheatChoice(int value, string saved, string label)
        {
            Value = value;
            Saved = saved;
            Label = label;
        }

        public int Value { get; }
        public string Saved { get; }
        public string Label { get; }
    }

    public sealed class CheatDefinition
    {
        public CheatDefinition(CheatId id, string key, string label, string help, CheatKind kind,
            CheatChoice[] choices, string environmentVariable)
        {
            Id = id;
            Key = key;
            Label = label;
            Help = help;
            Kind = kind;
            Choices = choices;
            EnvironmentVariable = environmentVariable;
        }

        public CheatId Id { get; }
        public string Key { get; }
        public string Label { get; }
        public string Help { get; }
        public CheatKind Kind { get; }
        public CheatChoice[] Choices { get; }
        public string EnvironmentVariable { get; }
    }

    // The launcher-side copy of the native registry in Source/hybrid/cheats/astro_cheats.h.
    // Tests/cheats compare the labels, values and keys in both files.
    public static class CheatCatalog
    {
        public const int MaxCoins = 99999;
        public const string MenuKey = "F10";

        public static readonly CheatDefinition[] All =
        {
            new CheatDefinition(CheatId.JumpHeight, "cheatJumpHeight", "Jump Height",
                "Jump higher. Gravity stays the same, so 2x reaches about twice the normal height.",
                CheatKind.Multiplier,
                new[]
                {
                    new CheatChoice(0, "0", "Off"),
                    new CheatChoice(15, "1.5", "1.5x"),
                    new CheatChoice(20, "2", "2x"),
                    new CheatChoice(30, "3", "3x"),
                    new CheatChoice(40, "4", "4x"),
                    new CheatChoice(60, "6", "6x"),
                    new CheatChoice(100, "10", "10x")
                },
                "ASTROHYBRID_CHEAT_JUMP_HEIGHT"),
            new CheatDefinition(CheatId.InfiniteGlide, "cheatInfiniteGlide", "Infinite Glide",
                "Keep hovering or gliding while the button is held. Releasing it still drops Astro.",
                CheatKind.Toggle,
                new[]
                {
                    new CheatChoice(0, "0", "Off"),
                    new CheatChoice(1, "1", "On")
                },
                "ASTROHYBRID_CHEAT_INFINITE_GLIDE"),
            new CheatDefinition(CheatId.InfiniteHealth, "cheatInfiniteHealth", "Invincibility",
                "Become invulnerable to normal enemy damage.",
                CheatKind.Toggle,
                new[]
                {
                    new CheatChoice(0, "0", "Off"),
                    new CheatChoice(1, "1", "On")
                },
                "ASTROHYBRID_CHEAT_INFINITE_HEALTH"),
            new CheatDefinition(CheatId.MovementSpeed, "cheatMovementSpeed", "Movement Speed",
                "Move faster on the ground and in the air. Vertical speed, gravity and enemies are unchanged.",
                CheatKind.Multiplier,
                new[]
                {
                    new CheatChoice(0, "0", "Off"),
                    new CheatChoice(15, "1.5", "1.5x"),
                    new CheatChoice(20, "2", "2x"),
                    new CheatChoice(30, "3", "3x"),
                    new CheatChoice(40, "4", "4x")
                },
                "ASTROHYBRID_CHEAT_MOVEMENT_SPEED"),
            new CheatDefinition(CheatId.CoinMultiplier, "cheatCoinMultiplier", "Coin Multiplier",
                "Multiply coins gained from legitimate pickups. Existing balances, spending and saves are untouched.",
                CheatKind.Multiplier,
                new[]
                {
                    new CheatChoice(0, "0", "Off"),
                    new CheatChoice(2, "2", "2x"),
                    new CheatChoice(5, "5", "5x"),
                    new CheatChoice(10, "10", "10x"),
                    new CheatChoice(50, "50", "50x"),
                    new CheatChoice(100, "100", "100x")
                },
                "ASTROHYBRID_CHEAT_COIN_MULTIPLIER")
        };

        public static readonly CheatId[] DisplayOrder =
        {
            CheatId.InfiniteHealth,
            CheatId.InfiniteGlide,
            CheatId.JumpHeight,
            CheatId.MovementSpeed,
            CheatId.CoinMultiplier
        };

        public static IEnumerable<CheatDefinition> Ordered => DisplayOrder.Select(Get);

        public static CheatDefinition Get(CheatId id) => All[(int)id];

        public static int OffValue(CheatId id) => Get(id).Choices[0].Value;

        public static bool IsListed(CheatId id, int value)
        {
            foreach (var choice in Get(id).Choices)
            {
                if (choice.Value == value) return true;
            }
            return false;
        }

        public static int Sanitize(CheatId id, int value) => IsListed(id, value) ? value : OffValue(id);

        public static int Next(CheatId id, int value)
        {
            var choices = Get(id).Choices;
            int index = Array.FindIndex(choices, c => c.Value == value);
            if (index < 0) index = 0;
            return choices[(index + 1) % choices.Length].Value;
        }

        public static string Label(CheatId id, int value)
        {
            var choices = Get(id).Choices;
            foreach (var choice in choices)
            {
                if (choice.Value == value) return choice.Label;
            }
            return choices[0].Label;
        }

        public static string SavedText(CheatId id, int value)
        {
            var choices = Get(id).Choices;
            foreach (var choice in choices)
            {
                if (choice.Value == value) return choice.Saved;
            }
            return choices[0].Saved;
        }

        public static bool IsOff(CheatId id, int value) => Sanitize(id, value) == OffValue(id);

        public static string[] Labels(CheatId id) => Get(id).Choices.Select(c => c.Label).ToArray();

        public static int IndexOf(CheatId id, int value)
        {
            var choices = Get(id).Choices;
            for (int i = 0; i < choices.Length; i++)
            {
                if (choices[i].Value == value) return i;
            }
            return 0;
        }

        public static int ValueAt(CheatId id, int index)
        {
            var choices = Get(id).Choices;
            return index >= 0 && index < choices.Length ? choices[index].Value : OffValue(id);
        }

        // PPSA21567 01.019.000 has verified parameter blocks and the coin counter.
        // PPSA21564 01.007.000 has not been verified and stays unavailable.
        public static uint SupportedMask(string? titleId, string? version)
        {
            if (string.Equals(titleId, "PPSA21567", StringComparison.OrdinalIgnoreCase) &&
                (version ?? "").StartsWith("01.019", StringComparison.Ordinal))
            {
                return (1u << All.Length) - 1u;
            }
            return 0;
        }

        public static bool IsSupported(CheatId id, string? titleId, string? version) =>
            (SupportedMask(titleId, version) & (1u << (int)id)) != 0;
    }
}
