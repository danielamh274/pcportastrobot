using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Input;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.Services
{
    // Keyboard and mouse bindings for Kyty's host input (Build\RunHybrid\keymap.txt, read through
    // ASTROHYBRID_KEYMAP by Kyty patch 0098). Control names are Kyty's (hostInput.cpp CONTROL_INFO);
    // key names are SDL's (SDL_GetKeyFromName) or Kyty's "Mouse:Left" style mouse buttons.
    public static class KeyBindings
    {
        public const int KeyboardControllerIndex = 5;
        public const string FileName = "keymap.txt";

        public sealed class Action
        {
            public Action(string control, string label, params string[] defaults)
            {
                Control = control;
                Label = label;
                Defaults = defaults;
            }

            public string Control { get; }
            public string Label { get; }
            public string[] Defaults { get; }
        }

        public static readonly Action[] Actions =
        {
            new Action("LeftStickUp", "Move forward", "W"),
            new Action("LeftStickDown", "Move back", "S"),
            new Action("LeftStickLeft", "Move left", "A"),
            new Action("LeftStickRight", "Move right", "D"),
            new Action("Cross", "Jump / hover, confirm (✕)", "Space", "Return"),
            new Action("Square", "Punch / spin, interact (□)", "Mouse:Left"),
            new Action("L2", "Left hand: frog punch, monkey grab (L2)", "Q"),
            new Action("R2", "Right hand: frog punch, monkey grab, boost (R2)", "E"),
            new Action("Triangle", "Call the bots (△)", "F"),
            new Action("Circle", "Back (○)", "Left Ctrl", "Backspace"),
            new Action("Options", "Pause menu (Options)", "Escape", "Tab"),
            new Action("Up", "D-pad up", "Up"),
            new Action("Down", "D-pad down, dance", "Down", "G"),
            new Action("Left", "D-pad left", "Left"),
            new Action("Right", "D-pad right", "Right"),
            new Action("L1", "L1", "Z"),
            new Action("R1", "R1", "C"),
            new Action("L3", "L3 (left stick press)", "Left Shift"),
            new Action("R3", "R3 (right stick press)", "Mouse:Middle"),
            new Action("TouchPad", "Touchpad press", "T"),
            new Action("RightStickUp", "Camera up (the mouse moves the camera too)"),
            new Action("RightStickDown", "Camera down"),
            new Action("RightStickLeft", "Camera left"),
            new Action("RightStickRight", "Camera right"),
            new Action("GyroToggle", "Tilt with the camera keys (toggle)"),
        };

        // The two keys of every action: the saved ones, or the defaults when nothing is saved.
        public static Dictionary<string, string?[]> Effective(AppSettings settings)
        {
            var result = new Dictionary<string, string?[]>();
            foreach (var action in Actions)
            {
                var keys = new string?[2];
                string?[] source = settings.KeyBindings != null
                    ? (settings.KeyBindings.TryGetValue(action.Control, out var saved) && saved != null ? saved : Array.Empty<string?>())
                    : action.Defaults;
                for (int i = 0; i < keys.Length && i < source.Length; i++) keys[i] = string.IsNullOrEmpty(source[i]) ? null : source[i];
                result[action.Control] = keys;
            }
            return result;
        }

        // Writes the file Kyty reads. Every key is listed: one line replaces Kyty's whole default layout.
        public static void WriteFile(string runHybridPath, AppSettings settings)
        {
            var lines = new List<string> { "# Written by AstroHybrid.exe (Controller page); changes here are overwritten at launch." };
            foreach (var pair in Effective(settings))
            {
                foreach (var key in pair.Value.Where(k => k != null))
                {
                    lines.Add($"{pair.Key}={key}");
                }
            }
            lines.Add("MouseSensitivity=" + ClampSensitivity(settings.MouseSensitivity).ToString("0.0#", CultureInfo.InvariantCulture));
            File.WriteAllLines(Path.Combine(runHybridPath, FileName), lines);
        }

        public static double ClampSensitivity(double value) => double.IsNaN(value) ? 1.0 : Math.Max(0.1, Math.Min(5.0, value));

        // F1, F2, F6, F7, F8 and F11 are Kyty's own shortcuts (window.cpp); Kyty refuses or never sees them.
        static readonly HashSet<Key> Reserved = new HashSet<Key> { Key.F1, Key.F2, Key.F6, Key.F7, Key.F8, Key.F11 };

        // shortcut: letters, digits, F keys, arrows, modifiers and the editing keys only; punctuation and
        // national letters (ş, ğ, é) differ between keyboard layouts, add them through SDL scancodes if asked.
        public static string? FromKey(Key key)
        {
            if (Reserved.Contains(key)) return null;
            if (key >= Key.A && key <= Key.Z) return key.ToString();
            if (key >= Key.D0 && key <= Key.D9) return ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture);
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Keypad " + (int)(key - Key.NumPad0);
            if (key >= Key.F1 && key <= Key.F12) return "F" + (key - Key.F1 + 1);
            switch (key)
            {
                case Key.Space: return "Space";
                case Key.Enter: return "Return";
                case Key.Escape: return "Escape";
                case Key.Tab: return "Tab";
                case Key.Back: return "Backspace";
                case Key.Up: return "Up";
                case Key.Down: return "Down";
                case Key.Left: return "Left";
                case Key.Right: return "Right";
                // Kyty treats the right modifier keys as the left ones (NormalizeKey).
                case Key.LeftShift: case Key.RightShift: return "Left Shift";
                case Key.LeftCtrl: case Key.RightCtrl: return "Left Ctrl";
                case Key.LeftAlt: case Key.RightAlt: return "Left Alt";
                case Key.CapsLock: return "CapsLock";
                case Key.Insert: return "Insert";
                case Key.Delete: return "Delete";
                case Key.Home: return "Home";
                case Key.End: return "End";
                case Key.PageUp: return "PageUp";
                case Key.PageDown: return "PageDown";
                default: return null;
            }
        }

        public static string? FromMouse(MouseButton button)
        {
            switch (button)
            {
                case MouseButton.Left: return "Mouse:Left";
                case MouseButton.Right: return "Mouse:Right";
                case MouseButton.Middle: return "Mouse:Middle";
                case MouseButton.XButton1: return "Mouse:X1";
                case MouseButton.XButton2: return "Mouse:X2";
                default: return null;
            }
        }

        public static string Display(string? key)
        {
            switch (key)
            {
                case null: return "—";
                case "Mouse:Left": return "Left click";
                case "Mouse:Right": return "Right click";
                case "Mouse:Middle": return "Middle click";
                case "Mouse:X1": return "Mouse back";
                case "Mouse:X2": return "Mouse forward";
                case "Return": return "Enter";
                case "Escape": return "Esc";
                case "Left Ctrl": return "Ctrl";
                case "Left Shift": return "Shift";
                case "Left Alt": return "Alt";
                case "Up": return "↑";
                case "Down": return "↓";
                case "Left": return "←";
                case "Right": return "→";
                default: return key;
            }
        }
    }
}
