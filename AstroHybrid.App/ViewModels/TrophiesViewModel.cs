using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AstroHybrid.App.Services;
using AstroHybrid.App.Services.Trophies;

namespace AstroHybrid.App.ViewModels
{
    public sealed class TrophyItem
    {
        public TrophyItem(TrophyRow row, ImageSource? icon)
        {
            Row = row;
            Icon = icon;
        }

        public TrophyRow Row { get; }
        public ImageSource? Icon { get; }
        public bool HasIcon => Icon != null;
        public string Name => Row.DisplayName;
        public string Detail => Row.DisplayDetail;
        public string Grade => Row.GradeLabel;
        public string Status => Row.StatusText;
        public bool Unlocked => Row.Unlocked;
        public double Opacity => Row.Unlocked ? 1.0 : 0.55;
        public bool HasProgress => Row.HasProgress;
        public double Progress => Row.ProgressFraction * 100.0;
        public string ProgressText => Row.ProgressText;
        public Brush GradeBrush => TrophyBrushes.Of(Row.Grade);
    }

    public static class TrophyBrushes
    {
        private static readonly Dictionary<TrophyGrade, Brush> Brushes = new Dictionary<TrophyGrade, Brush>
        {
            [TrophyGrade.Platinum] = Frozen(150, 210, 240),
            [TrophyGrade.Gold] = Frozen(222, 176, 64),
            [TrophyGrade.Silver] = Frozen(186, 192, 206),
            [TrophyGrade.Bronze] = Frozen(196, 124, 64),
            [TrophyGrade.Unknown] = Frozen(58, 134, 255),
        };

        public static Brush Of(TrophyGrade grade) => Brushes[grade];

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static ImageSource? Decode(byte[]? png, int width)
        {
            if (png == null || png.Length == 0) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = width;
                image.StreamSource = new MemoryStream(png);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is InvalidOperationException || ex is ArgumentException)
            {
                return null;
            }
        }
    }

    public class TrophiesViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _main;
        private readonly Random _random = new Random();
        private TrophyLoadResult? _result;
        private readonly Dictionary<int, ImageSource?> _icons = new Dictionary<int, ImageSource?>();
        private string _search = "";
        private int _filterIndex;
        private int _sortIndex;
        private int _previewIndex = 5;
        private bool _loading;
        private DateTime _loadedStamp;

        public TrophiesViewModel(MainWindowViewModel main)
        {
            _main = main;
            Items = new ObservableCollection<TrophyItem>();
            RefreshCommand = new RelayCommand(async () => await RefreshAsync(true));
            RestoreDefaultsCommand = new RelayCommand(RestoreDefaults);
            PreviewCommand = new RelayCommand(Preview);
        }

        public event Action<List<TrophyPreviewCard>>? PreviewRequested;

        public ObservableCollection<TrophyItem> Items { get; }
        public ICommand RefreshCommand { get; }
        public ICommand RestoreDefaultsCommand { get; }
        public ICommand PreviewCommand { get; }

        public string[] FilterLabels { get; } = { "All Trophies", "Unlocked", "Locked", "Hidden", "Platinum", "Gold", "Silver", "Bronze" };
        public string[] SortLabels { get; } = { "Default", "Recently unlocked", "Name", "Grade" };
        public string[] PositionLabels => TrophyNotificationOptions.PositionLabels;
        public string[] DurationLabels => TrophyNotificationOptions.DurationLabels;
        public string[] SizeLabels => TrophyNotificationOptions.SizeLabels;
        public string[] PreviewLabels => TrophyNotificationOptions.PreviewLabels;

        public bool IsLoading { get => _loading; private set { if (SetProperty(ref _loading, value)) OnPropertyChanged(nameof(EmptyText)); } }
        public bool HasCatalog => _result?.Catalog != null;
        public bool HasMessage => !string.IsNullOrEmpty(_result?.Message);
        public string Message => _result?.Message ?? "";
        public bool ShowEmpty => !IsLoading && Items.Count == 0;
        public string EmptyText => IsLoading ? "Reading the trophy list..." :
            !HasCatalog ? (Message.Length > 0 ? Message : "No trophy list yet.") : "No trophies match the current filter and search.";

        public string GameTitle => _result?.Package?.Title ?? "";
        private TrophySummary? Summary => _result?.Catalog?.Summary;
        public string TotalText => Summary == null ? "-" : Summary.Total.ToString();
        public string UnlockedText => Summary == null ? "-" : Summary.Unlocked.ToString();
        public double CountPercent => Summary?.CountPercent ?? 0;
        public string CountPercentText => Summary == null ? "-" : Summary.CountPercent + "%";
        public string WeightedText => Summary == null ? "" : "PSN-style weighted progress: " + Summary.WeightedPercent + "% (Gold 6, Silver 2, Bronze 1 points)";
        public string PlatinumText => Summary?.GradeText(TrophyGrade.Platinum) ?? "-";
        public string GoldText => Summary?.GradeText(TrophyGrade.Gold) ?? "-";
        public string SilverText => Summary?.GradeText(TrophyGrade.Silver) ?? "-";
        public string BronzeText => Summary?.GradeText(TrophyGrade.Bronze) ?? "-";

        public string SearchText
        {
            get => _search;
            set { if (SetProperty(ref _search, value ?? "")) ApplyQuery(); }
        }

        public int FilterIndex
        {
            get => _filterIndex;
            set { if (SetProperty(ref _filterIndex, value)) ApplyQuery(); }
        }

        public int SortIndex
        {
            get => _sortIndex;
            set { if (SetProperty(ref _sortIndex, value)) ApplyQuery(); }
        }

        public int PreviewIndex
        {
            get => _previewIndex;
            set => SetProperty(ref _previewIndex, value);
        }

        public bool NotificationsEnabled
        {
            get => _main.Settings.TrophyNotifications;
            set { _main.Settings.TrophyNotifications = value; SettingsChanged(); }
        }

        public int PositionIndex
        {
            get => Math.Max(0, Array.IndexOf(TrophyNotificationOptions.PositionKeys, _main.Settings.TrophyNotificationPosition));
            set { if (value >= 0 && value < TrophyNotificationOptions.PositionKeys.Length) { _main.Settings.TrophyNotificationPosition = TrophyNotificationOptions.PositionKeys[value]; SettingsChanged(); } }
        }

        public int DurationIndex
        {
            get => Math.Max(0, Array.IndexOf(TrophyNotificationOptions.Durations, _main.Settings.TrophyNotificationDuration));
            set { if (value >= 0 && value < TrophyNotificationOptions.Durations.Length) { _main.Settings.TrophyNotificationDuration = TrophyNotificationOptions.Durations[value]; SettingsChanged(); } }
        }

        public int SizeIndex
        {
            get => Math.Max(0, Array.IndexOf(TrophyNotificationOptions.Sizes, _main.Settings.TrophyNotificationSize));
            set { if (value >= 0 && value < TrophyNotificationOptions.Sizes.Length) { _main.Settings.TrophyNotificationSize = TrophyNotificationOptions.Sizes[value]; SettingsChanged(); } }
        }

        public bool SoundEnabled
        {
            get => _main.Settings.TrophyNotificationSound;
            set { _main.Settings.TrophyNotificationSound = value; SettingsChanged(); }
        }

        public double Volume
        {
            get => _main.Settings.TrophyNotificationVolume;
            set { _main.Settings.TrophyNotificationVolume = TrophyNotificationOptions.NormalizeVolume((int)(Math.Round(value / 5.0) * 5)); SettingsChanged(); }
        }

        public string VolumeText => _main.Settings.TrophyNotificationVolume + "%";
        public bool VolumeEnabled => NotificationsEnabled && SoundEnabled;

        public int NotificationDuration => _main.Settings.TrophyNotificationDuration;
        public int NotificationSize => _main.Settings.TrophyNotificationSize;
        public string NotificationPosition => _main.Settings.TrophyNotificationPosition;
        public int NotificationVolume => _main.Settings.TrophyNotificationSound ? _main.Settings.TrophyNotificationVolume : 0;

        private void SettingsChanged()
        {
            OnPropertyChanged(string.Empty);
            _main.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
        }

        private void RestoreDefaults()
        {
            _main.Settings.ResetTrophyNotifications();
            SettingsChanged();
        }

        private void Preview()
        {
            var cards = TrophyPreview.Cards(PreviewIndex, _result?.Package, _random);
            PreviewRequested?.Invoke(cards);
        }

        public async Task RefreshAsync(bool force)
        {
            if (IsLoading) return;
            var stamp = ProgressStamp();
            if (!force && _result != null && stamp == _loadedStamp) return;
            IsLoading = true;
            try
            {
                string root = _main.RootDirectory;
                string? game = _main.Settings.GameDumpPath;
                int language = _main.Settings.Language >= 0 && _main.Settings.Language <= 30 ? _main.Settings.Language : LauncherService.WindowsLanguage();
                var result = await Task.Run(() => TrophyLoader.Load(root, game, language, TrophyArchive.ReadEntry));
                var icons = await Task.Run(() => LoadIcons(result));
                _result = result;
                _icons.Clear();
                foreach (var pair in icons) _icons[pair.Key] = pair.Value;
                _loadedStamp = stamp;
                ApplyQuery();
            }
            finally
            {
                IsLoading = false;
                OnPropertyChanged(string.Empty);
            }
        }

        private static Dictionary<int, ImageSource?> LoadIcons(TrophyLoadResult result)
        {
            var icons = new Dictionary<int, ImageSource?>();
            if (result.Package == null || result.Catalog == null) return icons;
            foreach (var row in result.Catalog.Rows)
                icons[row.Id] = row.Masked ? null : TrophyBrushes.Decode(result.Package.IconBytes(row.Id), 96);
            return icons;
        }

        private DateTime ProgressStamp()
        {
            try
            {
                var directory = TrophyLoader.TrophyDirectory(_main.RootDirectory);
                if (!Directory.Exists(directory)) return DateTime.MinValue;
                return Directory.GetFiles(directory).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
            }
            catch (IOException)
            {
                return DateTime.MinValue;
            }
            catch (UnauthorizedAccessException)
            {
                return DateTime.MinValue;
            }
        }

        private void ApplyQuery()
        {
            Items.Clear();
            var catalog = _result?.Catalog;
            if (catalog != null)
            {
                foreach (var row in catalog.Query((TrophyFilter)FilterIndex, SearchText, (TrophySort)SortIndex))
                    Items.Add(new TrophyItem(row, row.Masked ? null : _icons.TryGetValue(row.Id, out var icon) ? icon : null));
            }
            OnPropertyChanged(nameof(ShowEmpty));
            OnPropertyChanged(nameof(EmptyText));
        }
    }
}
