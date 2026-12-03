using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using AstroHybrid.App.Services.Trophies;
using AstroHybrid.App.ViewModels;

namespace AstroHybrid.App.Views
{
    public partial class TrophiesView : UserControl
    {
        private readonly TrophiesViewModel? _model;
        private TrophyPreviewWindow? _preview;

        public TrophiesView()
        {
            if (MainWindowViewModel.Current is MainWindowViewModel main)
            {
                _model = new TrophiesViewModel(main);
                _model.PreviewRequested += ShowPreview;
                DataContext = _model;
            }
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            var window = Window.GetWindow(this);
            if (window != null) window.Activated += OnWindowActivated;
            if (_model != null) await _model.RefreshAsync(false);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            var window = Window.GetWindow(this);
            if (window != null) window.Activated -= OnWindowActivated;
        }

        // Back from the game: read the progress again when the game wrote any.
        private async void OnWindowActivated(object? sender, EventArgs e)
        {
            if (_model != null && IsVisible) await _model.RefreshAsync(false);
        }

        private void ShowPreview(List<TrophyPreviewCard> cards)
        {
            var owner = Window.GetWindow(this);
            if (owner == null || _model == null) return;
            _preview?.Close();
            _preview = new TrophyPreviewWindow(owner, cards, _model.NotificationPosition, _model.NotificationSize,
                                               _model.NotificationDuration, _model.NotificationVolume);
            _preview.Closed += (s, a) => { if (ReferenceEquals(_preview, s)) _preview = null; };
            _preview.Start();
        }
    }
}
