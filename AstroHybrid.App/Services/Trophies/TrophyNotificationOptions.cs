using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AstroHybrid.App.Services.Trophies
{
    // Mirrors astroTrophyNotice.h in kyty_gpu.dll: the launcher writes these, the game reads them once.
    public static class TrophyNotificationOptions
    {
        public const bool DefaultEnabled = true;
        public const string DefaultPosition = "top_right";
        public const int DefaultDuration = 5;
        public const int DefaultSize = 100;
        public const bool DefaultSound = true;
        public const int DefaultVolume = 70;
        public const int MinDuration = 3;
        public const int MaxDuration = 10;
        public const int VolumeStep = 5;

        public static readonly string[] PositionKeys = { "top_right", "top_left", "top_center", "bottom_right", "bottom_left", "bottom_center" };
        public static readonly string[] PositionLabels = { "Top Right", "Top Left", "Top Center", "Bottom Right", "Bottom Left", "Bottom Center" };
        public static readonly int[] Sizes = { 75, 100, 125, 150 };
        public static readonly string[] SizeLabels = { "75%", "100%", "125%", "150%" };
        public static readonly int[] Durations = Enumerable.Range(MinDuration, MaxDuration - MinDuration + 1).ToArray();
        public static readonly string[] DurationLabels = Durations.Select(d => d.ToString(CultureInfo.InvariantCulture) + " seconds").ToArray();
        public static readonly string[] PreviewLabels = { "Bronze", "Silver", "Gold", "Platinum", "Random", "All Four" };

        public static string NormalizePosition(string? value) =>
            value != null && Array.IndexOf(PositionKeys, value) >= 0 ? value : DefaultPosition;
        public static int NormalizeDuration(int value) => value >= MinDuration && value <= MaxDuration ? value : DefaultDuration;
        public static int NormalizeSize(int value) => Sizes.Contains(value) ? value : DefaultSize;
        public static int NormalizeVolume(int value) => value >= 0 && value <= 100 && value % VolumeStep == 0 ? value : DefaultVolume;

        public static Dictionary<string, string> Environment(bool enabled, string? position, int duration, int size, bool sound, int volume)
        {
            return new Dictionary<string, string>
            {
                ["ASTROHYBRID_TROPHY_NOTIFICATIONS"] = enabled ? "1" : "0",
                ["ASTROHYBRID_TROPHY_POSITION"] = NormalizePosition(position),
                ["ASTROHYBRID_TROPHY_DURATION"] = NormalizeDuration(duration).ToString(CultureInfo.InvariantCulture),
                ["ASTROHYBRID_TROPHY_SIZE"] = NormalizeSize(size).ToString(CultureInfo.InvariantCulture),
                ["ASTROHYBRID_TROPHY_SOUND"] = sound ? "1" : "0",
                ["ASTROHYBRID_TROPHY_VOLUME"] = NormalizeVolume(volume).ToString(CultureInfo.InvariantCulture),
            };
        }
    }
}
