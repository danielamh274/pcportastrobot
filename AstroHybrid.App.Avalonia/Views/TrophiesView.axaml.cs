using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.App.Services.Trophies;

namespace AstroHybrid.App.Avalonia.Views;

public sealed class TrophyListItem
{
    public TrophyListItem(TrophyRow row, Bitmap? icon)
    {
        Row = row;
        Icon = icon;
    }

    public TrophyRow Row { get; }
    public Bitmap? Icon { get; }
    public bool HasIcon => Icon != null;
    public string Name => Row.DisplayName;
    public string Detail => Row.DisplayDetail;
    public string Grade => Row.GradeLabel;
    public string Status => Row.StatusText;
    public double Opacity => Row.Unlocked ? 1.0 : 0.55;
    public bool HasProgress => Row.HasProgress;
    public double Progress => Row.ProgressFraction * 100.0;
    public string ProgressText => Row.ProgressText;
    public IBrush GradeBrush => TrophyBrushes.Of(Row.Grade);
}

public static class TrophyBrushes
{
    private static readonly Dictionary<TrophyGrade, IBrush> Brushes = new()
    {
        [TrophyGrade.Platinum] = new ImmutableSolidColorBrush(Color.FromRgb(150, 210, 240)),
        [TrophyGrade.Gold] = new ImmutableSolidColorBrush(Color.FromRgb(222, 176, 64)),
        [TrophyGrade.Silver] = new ImmutableSolidColorBrush(Color.FromRgb(186, 192, 206)),
        [TrophyGrade.Bronze] = new ImmutableSolidColorBrush(Color.FromRgb(196, 124, 64)),
        [TrophyGrade.Unknown] = new ImmutableSolidColorBrush(Color.FromRgb(58, 134, 255)),
    };

    public static IBrush Of(TrophyGrade grade) => Brushes[grade];

    // A small bitmap of the package's PNG; null when it is missing or not an image.
    public static Bitmap? Decode(byte[]? png, int width)
    {
        if (png == null || png.Length == 0) return null;
        try
        {
            using var stream = new MemoryStream(png);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception)
        {
            return null;
        }
    }
}

public partial class TrophiesView : UserControl, IPageRefresh
{
    private static readonly string[] FilterLabels = { "All Trophies", "Unlocked", "Locked", "Hidden", "Platinum", "Gold", "Silver", "Bronze" };
    private static readonly string[] SortLabels = { "Default", "Recently unlocked", "Name", "Grade" };

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private readonly Random _random = new();
    private readonly Dictionary<int, Bitmap?> _icons = new();
    private TrophyLoadResult? _result;
    private DateTime _loadedStamp;
    private bool _loading;
    private bool _syncing = true;
    private TrophyPreviewWindow? _preview;

    // For the XAML runtime loader and previewer; the launcher passes its own backend and settings.
    public TrophiesView() : this(new Backend(), new AppSettings())
    {
    }

    public TrophiesView(Backend backend, AppSettings settings)
    {
        InitializeComponent();
        _backend = backend;
        _settings = settings;
        FilterBox.ItemsSource = FilterLabels;
        FilterBox.SelectedIndex = 0;
        SortBox.ItemsSource = SortLabels;
        SortBox.SelectedIndex = 0;
        PositionBox.ItemsSource = TrophyNotificationOptions.PositionLabels;
        DurationBox.ItemsSource = TrophyNotificationOptions.DurationLabels;
        SizeBox.ItemsSource = TrophyNotificationOptions.SizeLabels;
        PreviewBox.ItemsSource = TrophyNotificationOptions.PreviewLabels;
        PreviewBox.SelectedIndex = 5;
        _backend.GameRunningChanged += running =>
        {
            if (!running) Dispatcher.UIThread.Post(() => _ = RefreshAsync(false));
        };
        SyncSettings();
    }

    protected override void OnAttachedToVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is Window window) window.Activated += OnWindowActivated;
    }

    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window) window.Activated -= OnWindowActivated;
        base.OnDetachedFromVisualTree(e);
    }

    // Back from the game: read the progress again when the game wrote any.
    private void OnWindowActivated(object? sender, EventArgs e) => _ = RefreshAsync(false);

    public void RefreshPage()
    {
        SyncSettings();
        _ = RefreshAsync(false);
    }

    private void OnRefresh(object? sender, RoutedEventArgs e) => _ = RefreshAsync(true);

    private async Task RefreshAsync(bool force)
    {
        if (_loading) return;
        var stamp = ProgressStamp();
        if (!force && _result != null && stamp == _loadedStamp) return;
        _loading = true;
        EmptyText.Text = "Reading the trophy list...";
        EmptyText.IsVisible = true;
        try
        {
            var root = _backend.Root;
            var game = _settings.GamePath;
            // AnyPS5 uses English (US) when the launcher sets no language.
            var language = _settings.Language >= 0 && _settings.Language <= 30 ? _settings.Language : 1;
            var result = await Task.Run(() => TrophyLoader.Load(root, game, language));
            var icons = await Task.Run(() => LoadIcons(result));
            _result = result;
            _icons.Clear();
            foreach (var pair in icons) _icons[pair.Key] = pair.Value;
            _loadedStamp = stamp;
        }
        finally
        {
            _loading = false;
        }
        ShowSummary();
        ApplyQuery();
    }

    private static Dictionary<int, Bitmap?> LoadIcons(TrophyLoadResult result)
    {
        var icons = new Dictionary<int, Bitmap?>();
        if (result.Package == null || result.Catalog == null) return icons;
        foreach (var row in result.Catalog.Rows)
            icons[row.Id] = row.Masked ? null : TrophyBrushes.Decode(result.Package.IconBytes(row.Id), 96);
        return icons;
    }

    private DateTime ProgressStamp()
    {
        try
        {
            var directory = TrophyLoader.TrophyDirectory(_backend.Root);
            return Directory.Exists(directory)
                ? Directory.GetFiles(directory).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max()
                : DateTime.MinValue;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }

    private void ShowSummary()
    {
        var summary = _result?.Catalog?.Summary;
        UnlockedText.Text = summary == null ? "-" : $"{summary.Unlocked} / {summary.Total}";
        PercentText.Text = summary == null ? "-" : $"{summary.CountPercent}%";
        CompletionBar.Value = summary?.CountPercent ?? 0;
        WeightedText.Text = summary == null ? "" : $"PSN-style weighted progress: {summary.WeightedPercent}% (Gold 6, Silver 2, Bronze 1 points)";
        PlatinumText.Text = "Platinum " + (summary?.GradeText(TrophyGrade.Platinum) ?? "-");
        GoldText.Text = "Gold " + (summary?.GradeText(TrophyGrade.Gold) ?? "-");
        SilverText.Text = "Silver " + (summary?.GradeText(TrophyGrade.Silver) ?? "-");
        BronzeText.Text = "Bronze " + (summary?.GradeText(TrophyGrade.Bronze) ?? "-");
        MessageText.Text = _result?.Message ?? "";
        MessageText.IsVisible = !string.IsNullOrEmpty(_result?.Message);
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => ApplyQuery();
    private void OnQuerySelection(object? sender, SelectionChangedEventArgs e) => ApplyQuery();

    private void ApplyQuery()
    {
        var catalog = _result?.Catalog;
        var items = new List<TrophyListItem>();
        if (catalog != null)
        {
            foreach (var row in catalog.Query((TrophyFilter)Math.Max(0, FilterBox.SelectedIndex), SearchBox.Text, (TrophySort)Math.Max(0, SortBox.SelectedIndex)))
                items.Add(new TrophyListItem(row, row.Masked ? null : _icons.GetValueOrDefault(row.Id)));
        }
        TrophyList.ItemsSource = items;
        EmptyText.IsVisible = items.Count == 0;
        EmptyText.Text = catalog == null
            ? (string.IsNullOrEmpty(_result?.Message) ? "No trophy list yet." : _result!.Message!)
            : "No trophies match the current filter and search.";
    }

    private void SyncSettings()
    {
        _syncing = true;
        EnabledBox.IsChecked = _settings.TrophyNotifications;
        PositionBox.SelectedIndex = Math.Max(0, Array.IndexOf(TrophyNotificationOptions.PositionKeys, _settings.TrophyNotificationPosition));
        DurationBox.SelectedIndex = Math.Max(0, Array.IndexOf(TrophyNotificationOptions.Durations, _settings.TrophyNotificationDuration));
        SizeBox.SelectedIndex = Math.Max(0, Array.IndexOf(TrophyNotificationOptions.Sizes, _settings.TrophyNotificationSize));
        SoundBox.IsChecked = _settings.TrophyNotificationSound;
        VolumeSlider.Value = _settings.TrophyNotificationVolume;
        VolumeText.Text = _settings.TrophyNotificationVolume + "%";
        UpdateEnabled();
        _syncing = false;
    }

    private void UpdateEnabled()
    {
        SettingsGrid.IsEnabled = _settings.TrophyNotifications;
        PreviewPanel.IsEnabled = _settings.TrophyNotifications;
        VolumePanel.IsEnabled = _settings.TrophyNotifications && _settings.TrophyNotificationSound;
    }

    private void OnSettingChecked(object? sender, RoutedEventArgs e) => CommitSettings();
    private void OnSettingSelected(object? sender, SelectionChangedEventArgs e) => CommitSettings();

    private void CommitSettings()
    {
        if (_syncing) return;
        _settings.TrophyNotifications = EnabledBox.IsChecked == true;
        if (PositionBox.SelectedIndex >= 0) _settings.TrophyNotificationPosition = TrophyNotificationOptions.PositionKeys[PositionBox.SelectedIndex];
        if (DurationBox.SelectedIndex >= 0) _settings.TrophyNotificationDuration = TrophyNotificationOptions.Durations[DurationBox.SelectedIndex];
        if (SizeBox.SelectedIndex >= 0) _settings.TrophyNotificationSize = TrophyNotificationOptions.Sizes[SizeBox.SelectedIndex];
        _settings.TrophyNotificationSound = SoundBox.IsChecked == true;
        _backend.SaveSettings(_settings);
        UpdateEnabled();
    }

    private void OnVolumeChanged(object? sender, global::Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncing) return;
        _settings.TrophyNotificationVolume = TrophyNotificationOptions.NormalizeVolume((int)(Math.Round(VolumeSlider.Value / 5.0) * 5));
        VolumeText.Text = _settings.TrophyNotificationVolume + "%";
        _backend.SaveSettings(_settings);
    }

    private void OnRestoreDefaults(object? sender, RoutedEventArgs e)
    {
        _settings.ResetTrophyNotifications();
        _backend.SaveSettings(_settings);
        SyncSettings();
    }

    private void OnPreview(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var cards = TrophyPreview.Cards(Math.Max(0, PreviewBox.SelectedIndex), _result?.Package, _random);
        _preview?.Close();
        _preview = new TrophyPreviewWindow(owner, cards, _settings.TrophyNotificationPosition, _settings.TrophyNotificationSize,
            _settings.TrophyNotificationDuration, _settings.TrophyNotificationSound ? _settings.TrophyNotificationVolume : 0);
        _preview.Closed += (s, _) => { if (ReferenceEquals(s, _preview)) _preview = null; };
        _preview.Start();
    }
}
