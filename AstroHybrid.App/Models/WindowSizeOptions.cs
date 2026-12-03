using System;

namespace AstroHybrid.App.Models
{
    // The Window size choices of both launchers, the sizes they hand the runtime and what they save.
    // The index is saved: 0 is Automatic, 1..7 pick a height from Heights at the shape of the selected Resolution.
    public static class WindowSizeOptions
    {
        public const int Automatic = 0;
        public const string AutomaticLabel = "Automatic (fit to screen)";
        public const string Description =
            "The game window's size in pixels in Windowed mode. The picture keeps its aspect ratio and fits within the available desktop area.";

        public const string WidthVariable = "KYTY_GPU_WINDOW_WIDTH";
        public const string HeightVariable = "KYTY_GPU_WINDOW_HEIGHT";

        public static readonly int[] Heights = { 360, 540, 720, 900, 1080, 1440, 2160 };

        public static int Count => Heights.Length + 1;

        public static int Normalize(int index) => index < 0 || index >= Count ? Automatic : index;

        // 16, 21 or 32: the family of a Resolution preset.
        public static int AspectOf(int width, int height)
        {
            if (width <= 0 || height <= 0) return 16;
            double ratio = (double)width / height;
            return ratio > 3.0 ? 32 : ratio > 2.0 ? 21 : 16;
        }

        // The choice's height, and the width that gives the Resolution's shape (16:9 for an unusable Resolution).
        public static void SizeFor(int index, int resolutionWidth, int resolutionHeight, out int width, out int height)
        {
            height = Heights[Math.Max(0, Math.Min(Heights.Length - 1, index - 1))];
            if (resolutionWidth <= 0 || resolutionHeight <= 0)
            {
                resolutionWidth = 16;
                resolutionHeight = 9;
            }
            width = (int)(((long)height * resolutionWidth * 2 + resolutionHeight) / (2L * resolutionHeight));
        }

        public static string Label(int index, int resolutionWidth, int resolutionHeight)
        {
            index = Normalize(index);
            if (index == Automatic) return AutomaticLabel;
            SizeFor(index, resolutionWidth, resolutionHeight, out int width, out int height);
            int aspect = AspectOf(resolutionWidth, resolutionHeight);
            string suffix = aspect == 32 ? " (32:9)" : aspect == 21 ? " (21:9)" : "";
            return width + " x " + height + suffix;
        }

        public static string[] Labels(int resolutionWidth, int resolutionHeight)
        {
            var labels = new string[Count];
            for (int i = 0; i < labels.Length; i++) labels[i] = Label(i, resolutionWidth, resolutionHeight);
            return labels;
        }

        // What the runtime gets: the requested window size, or 0 x 0 for Automatic.
        public static void RuntimeSize(int index, int resolutionWidth, int resolutionHeight, out int width, out int height)
        {
            index = Normalize(index);
            if (index == Automatic)
            {
                width = 0;
                height = 0;
                return;
            }
            SizeFor(index, resolutionWidth, resolutionHeight, out width, out height);
        }
    }
}
