using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AstroHybrid.App.Services.Trophies;
using AstroHybrid.App.ViewModels;

namespace AstroHybrid.App.Views
{
    public sealed class TrophyPreviewWindow : Window
    {
        private const double DesignHeight = 92, DesignIcon = 68, Margin24 = 24, Slide = 46;
        private readonly Window _owner;
        private readonly Queue<TrophyPreviewCard> _cards;
        private readonly string _position;
        private readonly int _size;
        private readonly long _totalMs;
        private readonly int _volume;
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly TranslateTransform _offset = new TranslateTransform();
        private Border _glow = new Border();
        private double _unit = 1;

        public TrophyPreviewWindow(Window owner, IEnumerable<TrophyPreviewCard> cards, string position, int size, int durationSeconds, int volume)
        {
            _owner = owner;
            _cards = new Queue<TrophyPreviewCard>(cards);
            _position = TrophyNotificationOptions.NormalizePosition(position);
            _size = TrophyNotificationOptions.NormalizeSize(size);
            _totalMs = TrophyNoticeTimeline.TotalMs(durationSeconds);
            _volume = volume;
            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            _timer.Tick += (s, e) => Step();
            owner.Closed += (s, e) => Close();
        }

        public void Start()
        {
            if (!NextCard()) return;
            Show();
            _timer.Start();
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            base.OnClosed(e);
        }

        private bool NextCard()
        {
            if (_cards.Count == 0) return false;
            var card = _cards.Dequeue();
            _unit = Math.Max(0.5, Math.Min(1.4, _owner.ActualHeight / 1080.0 * 1.35)) * _size / 100.0;
            Content = Build(card);
            Opacity = 0;
            _clock.Restart();
            if (_volume > 0) TrophySoundPlayer.Play(_volume);
            return true;
        }

        private void Step()
        {
            var frame = TrophyNoticeTimeline.At(_clock.ElapsedMilliseconds, _totalMs);
            if (frame.Phase == TrophyNoticePhase.Done)
            {
                if (!NextCard()) Close();
                return;
            }
            Opacity = frame.Visibility;
            _glow.Opacity = frame.Glow * 0.6;
            bool centered = _position.EndsWith("center", StringComparison.Ordinal);
            double hidden = (1 - frame.Visibility) * Slide * _unit;
            _offset.X = centered ? 0 : (_position.EndsWith("left", StringComparison.Ordinal) ? -hidden : hidden);
            _offset.Y = !centered ? 0 : (_position.StartsWith("top", StringComparison.Ordinal) ? -hidden : hidden);
            Place();
        }

        private void Place()
        {
            if (!IsLoaded || ActualWidth <= 0) return;
            var source = PresentationSource.FromVisual(_owner);
            if (source?.CompositionTarget == null) return;
            var origin = source.CompositionTarget.TransformFromDevice.Transform(_owner.PointToScreen(new Point(0, 0)));
            double margin = Margin24 * _unit, width = ActualWidth, height = ActualHeight;
            double x = _position.EndsWith("left", StringComparison.Ordinal) ? margin
                : _position.EndsWith("center", StringComparison.Ordinal) ? (_owner.ActualWidth - width) / 2
                : _owner.ActualWidth - width - margin;
            double y = _position.StartsWith("top", StringComparison.Ordinal) ? margin + 56 : _owner.ActualHeight - height - margin;
            Left = origin.X + x;
            Top = origin.Y + y;
        }

        private FrameworkElement Build(TrophyPreviewCard card)
        {
            double u = _unit;
            var metal = TrophyBrushes.Of(card.Grade);
            var icon = TrophyBrushes.Decode(card.Icon, 136);
            var cup = Cup;

            var iconBox = new Border
            {
                Width = DesignIcon * u, Height = DesignIcon * u, CornerRadius = new CornerRadius(7 * u),
                Background = new SolidColorBrush(Color.FromRgb(18, 24, 38)), BorderBrush = metal, BorderThickness = new Thickness(1.5 * u),
                ClipToBounds = true,
                Child = icon != null
                    ? (UIElement)new Image { Source = icon, Stretch = Stretch.UniformToFill }
                    : new Path { Data = cup, Fill = metal, Stretch = Stretch.Uniform, Margin = new Thickness(16 * u) },
            };
            var grade = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4 * u, 0, 0) };
            grade.Children.Add(new Path { Data = cup, Fill = metal, Stretch = Stretch.Uniform, Width = 14 * u, Height = 14 * u, Margin = new Thickness(0, 0, 6 * u, 0) });
            grade.Children.Add(new TextBlock { Text = TrophyCatalog.GradeLabel(card.Grade), Foreground = metal, FontSize = 15 * u, FontWeight = FontWeights.SemiBold });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14 * u, 0, 18 * u, 0) };
            text.Children.Add(new TextBlock { Text = "Trophy earned! (Preview)", Foreground = new SolidColorBrush(Color.FromRgb(176, 190, 214)), FontSize = 15 * u });
            text.Children.Add(new TextBlock { Text = card.Name, Foreground = Brushes.White, FontSize = 22 * u, FontWeight = FontWeights.SemiBold, MaxWidth = 380 * u, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(grade);

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(iconBox);
            row.Children.Add(text);
            bool platinum = card.Grade == TrophyGrade.Platinum;
            var body = new Border
            {
                MinWidth = 340 * u, Height = DesignHeight * u, Padding = new Thickness(12 * u, 0, 0, 0),
                CornerRadius = new CornerRadius(10 * u), Background = new SolidColorBrush(Color.FromArgb(235, 10, 13, 20)),
                BorderBrush = platinum ? metal : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), BorderThickness = new Thickness((platinum ? 1.5 : 1) * u),
                Child = row,
            };
            _glow = new Border();
            _glow.CornerRadius = new CornerRadius(14 * u);
            _glow.BorderBrush = metal;
            _glow.BorderThickness = new Thickness((platinum ? 4 : 2.5) * u);
            _glow.Margin = new Thickness(-4 * u);
            _glow.Opacity = 0;
            var grid = new Grid { Margin = new Thickness(8 * u), RenderTransform = _offset };
            grid.Children.Add(_glow);
            grid.Children.Add(body);
            return grid;
        }

        private static readonly Geometry Cup = Frozen(Geometry.Parse(CupData));

        private static Geometry Frozen(Geometry geometry)
        {
            geometry.Freeze();
            return geometry;
        }

        private const string CupData = "M6.75,18a.75.75,0,0,1,0-1.5H9s0-.007,0-.011V13.456A6.278,6.278,0,0,1,3.871,9.418,4.748,4.748,0,0,1,0,4.75v-2A.751.751,0,0,1,.75,2H3.087L3,.8A.75.75,0,0,1,3.75,0h12A.75.75,0,0,1,16.5.8L16.412,2H18.75a.75.75,0,0,1,.751.751v2a4.752,4.752,0,0,1-3.871,4.669A6.279,6.279,0,0,1,10.5,13.455v3.034s0,.007,0,.011h2.25a.75.75,0,0,1,0,1.5ZM4.989,7.567a4.774,4.774,0,0,0,9.523,0L14.944,1.5H4.556Zm11.019.106c0,.026,0,.052-.006.077a3.253,3.253,0,0,0,2-3V3.5H16.305ZM1.5,4.75A3.249,3.249,0,0,0,3.454,7.732L3.164,3.5H1.5Z";
    }
}
