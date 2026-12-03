using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;

namespace AstroHybrid.App.ViewModels
{
    public class ControllerSettingsViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public ControllerSettingsViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _mainViewModel.PropertyChanged += (sender, e) => OnPropertyChanged(string.Empty);
        }

        // Index 5 is KeyBindings.KeyboardControllerIndex.
        public string[] ControllerLabels => new[] { "Auto - the controller you press (recommended)", "PlayStation (DualSense, DualShock 4)", "Xbox", "Switch Pro (and compatible pads)", "Other / generic", "Keyboard & Mouse" };

        public int ControllerIndex
        {
            get => _mainViewModel.Settings.Controller;
            set
            {
                if (_mainViewModel.Settings.Controller != value)
                {
                    _mainViewModel.Settings.Controller = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsKeyboardMode));
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

<<<<<<< HEAD
        public string[] PromptLabels => new[] { ControllerPrompts.PlayStationLabel, ControllerPrompts.XboxLabel };

        public int PromptIndex
        {
            get => _mainViewModel.Settings.ControllerPrompts;
            set
            {
                int prompt = value == ControllerPrompts.Xbox ? ControllerPrompts.Xbox : ControllerPrompts.PlayStation;
                if (_mainViewModel.Settings.ControllerPrompts != prompt)
                {
                    _mainViewModel.Settings.ControllerPrompts = prompt;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
=======
        public bool IsKeyboardMode => ControllerIndex == KeyBindings.KeyboardControllerIndex;

        private ObservableCollection<KeyBindingRow>? _keyRows;

        public ObservableCollection<KeyBindingRow> KeyRows => _keyRows ??= new ObservableCollection<KeyBindingRow>(
            KeyBindings.Actions.Select(action => new KeyBindingRow(action)));

        // Sets one key slot (0 main, 1 second) of an action; null clears it. A key drives one action, so it
        // leaves any other slot that had it.
        public void AssignKey(KeyBindingRow row, int slot, string? key)
        {
            var bindings = KeyBindings.Effective(_mainViewModel.Settings);
            if (key != null)
            {
                foreach (var keys in bindings.Values)
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        if (keys[i] == key) keys[i] = null;
                    }
                }
            }
            bindings[row.Control][slot] = key;
            _mainViewModel.Settings.KeyBindings = bindings;
            RefreshKeyRows();
            _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
        }

        public ICommand ResetKeysCommand => new RelayCommand(() =>
        {
            _mainViewModel.Settings.KeyBindings = null;
            RefreshKeyRows();
            _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
        });

        private void RefreshKeyRows()
        {
            var bindings = KeyBindings.Effective(_mainViewModel.Settings);
            foreach (var row in KeyRows) row.Update(bindings[row.Control]);
        }

        public double MouseSensitivity
        {
            get => KeyBindings.ClampSensitivity(_mainViewModel.Settings.MouseSensitivity);
            set
            {
                double clamped = Math.Round(KeyBindings.ClampSensitivity(value), 1);
                if (Math.Abs(_mainViewModel.Settings.MouseSensitivity - clamped) < 0.001) return;
                _mainViewModel.Settings.MouseSensitivity = clamped;
                OnPropertyChanged();
                _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
>>>>>>> refs/remotes/upstream/pr/423
            }
        }

        public string[] RumbleLabels => new[] { "Off", "Almost off (5%)", "Minimal (10%)", "Very light (20%)", "Light (40%)", "Medium (70%, recommended)", "Full (100%)", "Strong (150%)", "Custom..." };

        // Percent behind every label; -1 is the "Custom" row, which uses the number box.
        static readonly int[] RumblePresets = { 0, 5, 10, 20, 40, 70, 100, 150, -1 };

        public int RumbleIndex
        {
            get
            {
                int percent = _mainViewModel.Settings.EffectiveRumblePercent;
                int index = Array.IndexOf(RumblePresets, percent);
                return index >= 0 ? index : RumblePresets.Length - 1;
            }
            set
            {
                if (value < 0 || value >= RumblePresets.Length) return;
                if (RumblePresets[value] < 0)
                {
                    // "Custom": keep the strength and unlock the number box.
                    OnPropertyChanged(nameof(RumbleIndex));
                    OnPropertyChanged(nameof(IsCustomRumble));
                    return;
                }
                SetRumblePercent(RumblePresets[value]);
            }
        }

        public bool IsCustomRumble => RumblePresets[RumbleIndex] < 0;

        public int RumbleCustomPercent
        {
            get => _mainViewModel.Settings.EffectiveRumblePercent;
            set => SetRumblePercent(value);
        }

        private void SetRumblePercent(int percent)
        {
            var settings = _mainViewModel.Settings;
            int clamped = RumbleSetting.ClampPercent(percent);
            if (settings.RumblePercent == clamped) return;
            settings.RumblePercent = clamped;
            settings.Rumble = RumbleSetting.ToLegacyIndex(clamped);
            OnPropertyChanged(nameof(RumbleIndex));
            OnPropertyChanged(nameof(RumbleCustomPercent));
            OnPropertyChanged(nameof(IsCustomRumble));
            _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
        }

        public bool SwitchBoost
        {
            get => _mainViewModel.Settings.SwitchBoost;
            set
            {
                if (_mainViewModel.Settings.SwitchBoost != value)
                {
                    _mainViewModel.Settings.SwitchBoost = value;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        // Xbox/generic pads: how View/Back turns the right-stick tilt on (#146).
        public string[] TiltModeLabels => new[] { "Hold View/Back to tilt", "Press View/Back to turn tilt on/off" };

        public int TiltModeIndex
        {
            get => _mainViewModel.Settings.TiltToggle ? 1 : 0;
            set
            {
                bool toggle = value == 1;
                if (_mainViewModel.Settings.TiltToggle != toggle)
                {
                    _mainViewModel.Settings.TiltToggle = toggle;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(MotionNote));
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        public string[] TiltStrengthLabels => new[] { "Very gentle (25%)", "Gentle (50%)", "Reduced (75%)", "Default (100%)", "Strong (150%)", "Very strong (200%)" };
        static readonly int[] TiltStrengthPresets = { 25, 50, 75, 100, 150, 200 };

        public int TiltStrengthIndex
        {
            get
            {
                int index = Array.IndexOf(TiltStrengthPresets, _mainViewModel.Settings.TiltStrength);
                return index >= 0 ? index : 3;
            }
            set
            {
                if (value < 0 || value >= TiltStrengthPresets.Length) return;
                if (_mainViewModel.Settings.TiltStrength != TiltStrengthPresets[value])
                {
                    _mainViewModel.Settings.TiltStrength = TiltStrengthPresets[value];
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        // DualSense adaptive triggers: off, lighter, or as the game asks (#160).
        public string[] TriggerStrengthLabels => new[] { "Off", "Light (33%)", "Medium (66%)", "Full (as the game asks)" };
        static readonly int[] TriggerStrengthPresets = { 0, 33, 66, 100 };

        public int TriggerStrengthIndex
        {
            get
            {
                int index = Array.IndexOf(TriggerStrengthPresets, _mainViewModel.Settings.TriggerStrength);
                return index >= 0 ? index : TriggerStrengthPresets.Length - 1;
            }
            set
            {
                if (value < 0 || value >= TriggerStrengthPresets.Length) return;
                if (_mainViewModel.Settings.TriggerStrength != TriggerStrengthPresets[value])
                {
                    _mainViewModel.Settings.TriggerStrength = TriggerStrengthPresets[value];
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        // DualSense speaker on or off (#143).
        public bool DualSenseSpeaker
        {
            get => _mainViewModel.Settings.DualSenseSpeaker;
            set
            {
                if (_mainViewModel.Settings.DualSenseSpeaker != value)
                {
                    _mainViewModel.Settings.DualSenseSpeaker = value;
                    OnPropertyChanged();
                    _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
                }
            }
        }

        public int DualSenseSpeakerVolume
        {
            get => _mainViewModel.Settings.DualSenseSpeakerVolume;
            set
            {
                int volume = Math.Max(0, Math.Min(100, value));
                if (_mainViewModel.Settings.DualSenseSpeakerVolume == volume) return;
                _mainViewModel.Settings.DualSenseSpeakerVolume = volume;
                OnPropertyChanged();
                _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
            }
        }

        public string MotionNote => _mainViewModel.Settings.TiltToggle
            ? "Motion sensors (shake/tilt) work on DualSense and Switch Pro controllers. Xbox and generic pads: press View/Back to tilt with the right stick, press it again to get the camera back."
            : "Motion sensors (shake/tilt) work on DualSense and Switch Pro controllers. Xbox and generic pads: hold View/Back and move the right stick to tilt; release it to get the camera back.";

        public string VibrationNote => "Vibration sets Xbox, Switch and other pads; a DualSense keeps its own haptics. " +
                                      "Pick Custom to type any strength from 0 to 200%. A very light setting can be too weak for a third-party Switch-style pad, which then needs 'Stronger vibration' or a higher strength.";

        public string TriggerNote => "DualSense adaptive triggers are supported. Trigger effect state is sent to the game so L2/R2 work correctly.";

        public System.Collections.ObjectModel.ObservableCollection<ControllerInfo> ConnectedControllers => _mainViewModel.Controllers;

        public string RecommendedController => _mainViewModel.Controllers.Count > 0
            ? _mainViewModel.Controllers[0].Type
            : "None detected";

        public void RefreshControllers() => _mainViewModel.RefreshControllersCommand.Execute(null);
    }

    // One action on the Keyboard & Mouse card: its label and two key slots.
    public class KeyBindingRow : ViewModelBase
    {
        private string?[] _keys = new string?[2];

        public KeyBindingRow(KeyBindings.Action action)
        {
            Control = action.Control;
            Label = action.Label;
            if (MainWindowViewModel.Current is MainWindowViewModel main)
            {
                Update(KeyBindings.Effective(main.Settings)[Control]);
            }
        }

        public string Control { get; }
        public string Label { get; }
        public string MainKey => KeyBindings.Display(_keys[0]);
        public string SecondKey => KeyBindings.Display(_keys[1]);

        public void Update(string?[] keys)
        {
            _keys = keys;
            OnPropertyChanged(nameof(MainKey));
            OnPropertyChanged(nameof(SecondKey));
        }
    }
}
