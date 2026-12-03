using AstroHybrid.App.ViewModels;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using AstroHybrid.App.Models;
using AstroHybrid.App.Services;

namespace AstroHybrid.App.Views
{
    public partial class ControllerSettingsView : UserControl
    {
        public ControllerSettingsView()
        {
            // Built before the controls, so every binding sees this page's view model at once.
            if (MainWindowViewModel.Current is MainWindowViewModel main)
            {
                DataContext = new ControllerSettingsViewModel(main);
            }
            InitializeComponent();
            PreviewKeyDown += Page_PreviewKeyDown;
            PreviewMouseDown += Page_PreviewMouseDown;
        }

        // The key box waiting for a key (Keyboard & Mouse card), and the text it showed before.
        private Button? _capturing;
        private object? _capturedContent;

        private void KeySlot_Click(object sender, RoutedEventArgs e)
        {
            CancelCapture();
            _capturing = (Button)sender;
            _capturedContent = _capturing.Content;
            _capturing.Content = "Press a key…";
            // The theme's accent edge marks the box that waits (the style's hover colour).
            _capturing.SetResourceReference(BorderBrushProperty, "PrimaryLightBrush");
            _capturing.Focus();
        }

        private void KeySlot_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (_capturing != null) return;
            Assign((Button)sender, null);
            e.Handled = true;
        }

        private void Page_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_capturing == null) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var name = KeyBindings.FromKey(key);
            e.Handled = true; // the key belongs to the box, not to page navigation
            if (name != null) Assign(_capturing, name);
        }

        private void Page_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_capturing == null) return;
            // A click on the waiting box binds that mouse button; a click elsewhere cancels.
            if (e.OriginalSource is DependencyObject source && IsInside(source, _capturing))
            {
                var name = KeyBindings.FromMouse(e.ChangedButton);
                if (name != null)
                {
                    Assign(_capturing, name);
                    e.Handled = true;
                }
                return;
            }
            CancelCapture();
        }

        private void Assign(Button slot, string? key)
        {
            if (slot.DataContext is KeyBindingRow row && DataContext is ControllerSettingsViewModel vm)
            {
                slot.ClearValue(BorderBrushProperty);
                _capturing = null;
                vm.AssignKey(row, int.Parse((string)slot.Tag, CultureInfo.InvariantCulture), key);
            }
        }

        private void CancelCapture()
        {
            if (_capturing == null) return;
            _capturing.Content = _capturedContent;
            _capturing.ClearValue(BorderBrushProperty);
            _capturing = null;
        }

        private static bool IsInside(DependencyObject element, DependencyObject ancestor)
        {
            for (var current = element; current != null; current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current))
            {
                if (current == ancestor) return true;
            }
            return false;
        }
    }

    public class ControllerTypeToIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string type)
            {
                return type switch
                {
                    "DualSense" => "🎮",
                    "DualShock 4" => "🎮",
                    "Xbox" => "🎮",
                    "Switch Pro" => "🎮",
                    _ => "🎮"
                };
            }
            return "🎮";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}