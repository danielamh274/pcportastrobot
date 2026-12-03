using System;
using AstroHybrid.App.Avalonia.Services;

internal static class DisplaySizeTests
{
    internal static void Check()
    {
        var custom = DisplaySizes.ForSavedSize(3840, 2160, ultrawideAvailable: false);
        Require(custom.Choices[custom.SelectedIndex] == new DisplaySize(3840, 2160, "saved"),
            "The saved 4K dimensions were replaced by a preset");

        var standard = DisplaySizes.ForSavedSize(2560, 1440, ultrawideAvailable: true);
        Require(standard.Choices.Length == 6 && standard.Choices[standard.SelectedIndex] == new DisplaySize(2560, 1440),
            "A built-in preset should stay selected");

        var missingVariant = DisplaySizes.ForSavedSize(3440, 1440, ultrawideAvailable: false);
        Require(missingVariant.Choices[missingVariant.SelectedIndex] == new DisplaySize(3440, 1440, "saved"),
            "Losing the ultrawide executable changed the saved window dimensions");

        var malformed = DisplaySizes.ForSavedSize(-1, 1080, ultrawideAvailable: false);
        Require(malformed.Choices[malformed.SelectedIndex] == new DisplaySize(1920, 1080),
            "Invalid dimensions should show the default preset");
        Require(DisplaySizes.BestFit(1919, 1080) == new DisplaySize(1600, 900),
            "The Best Settings recommendation changed");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
