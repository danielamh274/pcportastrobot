using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.Avalonia.Views;

public partial class CheatsView : UserControl, IPageRefresh
{
    private readonly Backend? _backend;
    private readonly AppSettings? _settings;
    private readonly Dictionary<CheatId, ComboBox> _combos = new();
    private readonly Dictionary<CheatId, TextBlock> _status = new();
    private (string? TitleId, string? Version) _build;

    public CheatsView()
    {
        InitializeComponent();
    }

    public CheatsView(Backend backend, AppSettings settings) : this()
    {
        _backend = backend;
        _settings = settings;
        _build = backend.GameBuild();
        BuildRows();
        RefreshPage();
    }

    public void RefreshPage()
    {
        if (_backend is null || _settings is null) return;
        _build = _backend.GameBuild();
        BuildText.Text = string.IsNullOrWhiteSpace(_build.TitleId) || string.IsNullOrWhiteSpace(_build.Version)
            ? "Build: the installed build is checked at launch."
            : $"Build: {_build.TitleId} {_build.Version}";
        foreach (var info in CheatCatalog.All)
        {
            bool available = Available(info.Id);
            if (_combos.TryGetValue(info.Id, out var combo))
            {
                combo.SelectedIndex = CheatCatalog.IndexOf(info.Id, Value(info.Id));
                combo.IsEnabled = available;
            }
            if (_status.TryGetValue(info.Id, out var status))
            {
                status.Text = available ? "" : UnavailableReason;
                status.IsVisible = !available;
            }
        }
    }

    private void BuildRows()
    {
        foreach (var info in CheatCatalog.Ordered)
        {
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto")
            };
            var text = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 20, 0) };
            text.Children.Add(new TextBlock
            {
                Text = info.Label,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            text.Children.Add(new TextBlock
            {
                Text = info.Help,
                Classes = { "muted" },
                TextWrapping = TextWrapping.Wrap
            });
            var status = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.Parse("#FFAA00")),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                IsVisible = false
            };
            text.Children.Add(status);
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);
            _status[info.Id] = status;

            var combo = new ComboBox
            {
                ItemsSource = CheatCatalog.Labels(info.Id),
                MinWidth = 120,
                MaxWidth = 180,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top
            };
            combo.SelectedIndex = CheatCatalog.IndexOf(info.Id, Value(info.Id));
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex < 0) return;
                SetValue(info.Id, CheatCatalog.ValueAt(info.Id, combo.SelectedIndex));
                _backend!.SaveSettings(_settings!);
            };
            Grid.SetColumn(combo, 1);
            grid.Children.Add(combo);
            _combos[info.Id] = combo;
            RowsPanel.Children.Add(grid);
        }
    }

    private string UnavailableReason =>
        string.Equals(_build.TitleId, "PPSA21564", StringComparison.OrdinalIgnoreCase)
            ? "Not verified for this game version. Update to PPSA21567 01.019.000."
            : "Not available in this build.";

    private bool Available(CheatId id)
    {
        if (string.IsNullOrWhiteSpace(_build.TitleId) || string.IsNullOrWhiteSpace(_build.Version)) return true;
        return CheatCatalog.IsSupported(id, _build.TitleId, _build.Version);
    }

    private int Value(CheatId id) => id switch
    {
        CheatId.JumpHeight => _settings!.CheatJumpHeight,
        CheatId.InfiniteGlide => _settings!.CheatInfiniteGlide,
        CheatId.InfiniteHealth => _settings!.CheatInfiniteHealth,
        CheatId.MovementSpeed => _settings!.CheatMovementSpeed,
        CheatId.CoinMultiplier => _settings!.CheatCoinMultiplier,
        _ => 0
    };

    private void SetValue(CheatId id, int value)
    {
        value = CheatCatalog.Sanitize(id, value);
        switch (id)
        {
            case CheatId.JumpHeight: _settings!.CheatJumpHeight = value; break;
            case CheatId.InfiniteGlide: _settings!.CheatInfiniteGlide = value; break;
            case CheatId.InfiniteHealth: _settings!.CheatInfiniteHealth = value; break;
            case CheatId.MovementSpeed: _settings!.CheatMovementSpeed = value; break;
            case CheatId.CoinMultiplier: _settings!.CheatCoinMultiplier = value; break;
        }
    }

    private void ResetAll(object? sender, RoutedEventArgs e)
    {
        foreach (var info in CheatCatalog.All)
        {
            SetValue(info.Id, CheatCatalog.OffValue(info.Id));
        }
        _backend!.SaveSettings(_settings!);
        RefreshPage();
    }
}
