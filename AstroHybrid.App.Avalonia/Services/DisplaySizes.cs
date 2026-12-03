using System;

namespace AstroHybrid.App.Avalonia.Services;

internal readonly record struct DisplaySize(int Width, int Height, string? LabelSuffix = null)
{
    public override string ToString() => LabelSuffix == null
        ? $"{Width} x {Height}"
        : $"{Width} x {Height} ({LabelSuffix})";
}

internal static class DisplaySizes
{
    private static readonly DisplaySize[] Widescreen =
    [
        new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440),
    ];

    private static readonly DisplaySize[] Ultrawide =
    [
        .. Widescreen, new(2560, 1080, "21:9"), new(3440, 1440, "21:9"),
    ];

    internal static (DisplaySize[] Choices, int SelectedIndex) ForSavedSize(int width, int height,
        bool ultrawideAvailable)
    {
        var choices = ultrawideAvailable ? Ultrawide : Widescreen;
        int index = Array.FindIndex(choices, choice => choice.Width == width && choice.Height == height);
        if (index >= 0) return (choices, index);
        if (width <= 0 || height <= 0) return (choices, 2);
        return ([.. choices, new DisplaySize(width, height, "saved")], choices.Length);
    }

    internal static DisplaySize BestFit(double width, double height)
    {
        var best = Widescreen[0];
        foreach (var candidate in Widescreen)
        {
            if (candidate.Width <= width && candidate.Height <= height)
                best = candidate;
        }
        return best;
    }
}
