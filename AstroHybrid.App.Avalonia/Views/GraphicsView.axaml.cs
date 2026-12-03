using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AstroHybrid.App.Avalonia.Services;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.Avalonia.Views;

public partial class GraphicsView : UserControl, IPageRefresh
{
    private static readonly (int Width, int Height)[] WidescreenResolutions =
    {
        (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160),
    };

    private static readonly string[] WidescreenLabels =
    {
        "1280 x 720", "1600 x 900", "1920 x 1080", "2560 x 1440", "3840 x 2160",
    };

    private static readonly (int Width, int Height)[] UltrawideResolutions =
    {
        (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160), (2560, 1080), (3440, 1440),
    };

    private static readonly string[] UltrawideLabels =
    {
        "1280 x 720", "1600 x 900", "1920 x 1080", "2560 x 1440", "3840 x 2160", "2560 x 1080 (21:9)", "3440 x 1440 (21:9)",
    };

    private static readonly int[] FpsValues = { 30, 35, 45, 50, 55, 60, 0 };

    private static readonly string[] FpsLabels =
    {
        "30 FPS - steady (recommended)", "35 FPS", "45 FPS", "50 FPS", "55 FPS", "60 FPS", "No limit",
    };

    private static readonly string[] OverlayLabels =
    {
        "Off (F2 shows it)", "FPS only", "FPS + CPU, GPU, VRAM, RAM", "Everything (all stats)",
    };

    private static readonly string[] OverlayValues = { "", "fps", "compact", "full" };

    // ASTROHYBRID_PRESENT_FILTER, the same choices and order as the Windows launcher.
    private static readonly string[] PresentFilterLabels =
    {
        "Area (default): averages everything each screen pixel covers",
        "Bilinear: sharpest, can shimmer (earlier versions)",
        "Box: softest, removes fine dither patterns",
    };

    private static readonly string[] PresentFilterValues = { "area", "bilinear", "box" };

    private readonly Backend _backend;
    private readonly AppSettings _settings;
    private bool _loading = true;
    private bool? _lowLatencySupported;
    private bool _lowLatencyProbed;

    public GraphicsView(Backend backend, AppSettings settings)
    {
        _loading = true;
        InitializeComponent();
        _backend = backend;
        _settings = settings;

        FpsBox.ItemsSource = FpsLabels;
        OverlayBox.ItemsSource = OverlayLabels;
        PresentFilterBox.ItemsSource = PresentFilterLabels;

        // Windows-only rows keep the WPF labels and values so the page reads the
        // same; they are disabled and explained underneath.
        RayTracingBox.ItemsSource = new[]
        {
            "OFF - Faster lighting (Non-RT, recommended)", "ON - Ray Tracing (Original lighting)",
        };
        RayTracingBox.SelectedIndex = 0;
        UpscaleBox.ItemsSource = new[] { "Game's own (default)" };
        UpscaleBox.SelectedIndex = 0;
        FrameGenBox.ItemsSource = new[] { "Off (default)", "Auto - reach target (recommended)", "Fixed 2x", "Fixed 3x", "Fixed 4x" };
        FrameGenBox.SelectedIndex = 0;
        TargetFpsBox.ItemsSource = new[] { "No lock - game as fast as it can" };
        TargetFpsBox.SelectedIndex = 0;


        Loaded += (_, _) => RefreshPage();
    }

    private const string Fsr3Label = "FSR 3.1 - FidelityFX (experimental)";
    private const string Fsr4Label = "FSR 4.1.2 - FidelityFX (experimental)";

    public void RefreshPage()
    {
        _loading = true;

        var ultrawideAvailable = _backend.HasVariant("AstroBot-Ultrawide");
        var displaySizes = DisplaySizes.ForSavedSize(_settings.Width, _settings.Height, ultrawideAvailable);
        ResolutionBox.ItemsSource = displaySizes.Choices;

        var devices = VulkanDevices.Enumerate();
        var gpuLabels = new List<string> { "Automatic - best graphics card" };
        foreach (var device in devices)
        {
            gpuLabels.Add(device.Name);
        }

        GpuBox.ItemsSource = gpuLabels;
        GpuBox.IsEnabled = devices.Count > 1;
        GpuBox.SelectedIndex = _settings.GpuIndex >= 0 && _settings.GpuIndex < devices.Count
            ? _settings.GpuIndex + 1
            : 0;
        GpuNote.Text = devices.Count > 1
            ? "The selected adapter is passed to the renderer; Automatic lets the driver choose."
            : "Only one Vulkan device was found, so there is nothing to choose.";

        UltrawideBox.IsEnabled = ultrawideAvailable;
        UltrawideNote.Text = ultrawideAvailable
            ? "Renders at the 21:9 aspect; 16:9 users keep the original framing."
            : "The 21:9 patch is not in this runtime; re-run setup to build it.";

        var fsr4Ready = _backend.Fsr4ProviderReady;
        var fsr3Ready = _backend.Fsr3ProviderReady;
        var options = new List<string> { "Game's own temporal upscale (default)" };
        if (fsr3Ready) options.Add(Fsr3Label);
        if (fsr4Ready) options.Add(Fsr4Label);
        UpscaleBox.ItemsSource = options;
        UpscaleBox.SelectedIndex = _settings.Fsr switch
        {
            "fsr3" when fsr3Ready => options.IndexOf(Fsr3Label),
            "fsr4" when fsr4Ready => options.IndexOf(Fsr4Label),
            _ => 0,
        };
        UpscaleBox.IsEnabled = fsr3Ready || fsr4Ready;
        UpscaleNote.Text = UpscaleBox.IsEnabled
            ? "FSR uses the game's dynamic render resolution. A compatible Kyty build and GPU are required."
            : "The game uses its own temporal upscaler. See Docs/LINUX.md for the optional FSR providers and build requirements.";

        // Ray Tracing is the lighting build: 0 is the patched Non-RT executable,
        // 1 is the base executable with Kyty's software ray tracing.
        var lightingAvailable = _backend.HasVariant("AstroBot-NonRT");
        RayTracingBox.IsEnabled = lightingAvailable;
        RayTracingBox.SelectedIndex = _settings.Lighting == 1 ? 1 : 0;
        RayTracingNote.Text = !lightingAvailable
            ? "The lighting patches are not in this runtime; re-run setup to build AstroBot-NonRT."
            : _settings.Lighting == 1
                ? "ON: the base build. Kyty's software ray tracing runs the game's tiled lighting and GI passes (KYTY_RT_SOFTWARE)."
                : "OFF: AstroBot-NonRT, the faster lighting build. Switch to ON to play the original ray-traced lighting.";

        ResolutionBox.SelectedIndex = displaySizes.SelectedIndex;

        var fpsIndex = Array.IndexOf(FpsValues, _settings.FpsLimit);
        FpsBox.SelectedIndex = fpsIndex >= 0 ? fpsIndex : 5;

        var overlayIndex = Array.IndexOf(OverlayValues, _settings.OverlayMode ?? "");
        OverlayBox.SelectedIndex = overlayIndex >= 0 ? overlayIndex : 0;

        var filterIndex = Array.IndexOf(PresentFilterValues, _settings.PresentFilter ?? "");
        PresentFilterBox.SelectedIndex = filterIndex >= 0 ? filterIndex : 0;

        FullscreenBox.IsChecked = _settings.Fullscreen;
        RefreshWindowSize();
        UltrawideBox.IsChecked = _settings.Ultrawide && ultrawideAvailable;
        RenderResolutionBox.SelectedIndex = _settings.Fixed4K ? 2 : _settings.Fixed1080p ? 1 : 0;
        RenderScaleSlider.Value = Math.Clamp(_settings.RenderScalePercent, 50, 100);
        ShowRenderScale();
        VsyncBox.IsChecked = _settings.VSync;
        LowLatencyBox.IsChecked = _settings.LowLatency;

        HardwareText.Text = _backend.HardwareSummary();

        _loading = false;

        if (!_lowLatencyProbed)
        {
            // Until the probe answers, keep the row enabled: a missing vulkaninfo
            // is not evidence that the driver lacks the extension.
            ApplyLowLatencySupport(null);
            _ = ProbeLowLatencyAsync();
        }
        else
        {
            ApplyLowLatencySupport(_lowLatencySupported);
        }
    }

    private void ApplyLowLatencySupport(bool? supported)
    {
        // null means the probe could not run; the runtime decides in that case.
        LowLatencyBox.IsEnabled = supported != false;
        LowLatencyNote.IsVisible = supported != true;
        LowLatencyNote.Text = supported == false
            ? "Needs an NVIDIA driver exposing VK_NV_low_latency2 and VK_KHR_present_id; this system does not expose them."
            : "Applied only when the driver exposes VK_NV_low_latency2 and VK_KHR_present_id; the runtime logs the result.";
        if (supported == false && _settings.LowLatency)
        {
            _settings.LowLatency = false;
            _backend.SaveSettings(_settings);
            LowLatencyBox.IsChecked = false;
        }
    }

    /// <summary>
    /// Enables the low-latency row only when the driver exposes the extension the
    /// runtime asks for. vulkaninfo is read once and cached.
    /// </summary>
    private async Task ProbeLowLatencyAsync()
    {
        bool? supported;
        try
        {
            var start = new ProcessStartInfo("vulkaninfo")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = Process.Start(start);
            if (process is null)
            {
                supported = null;
            }
            else
            {
                var output = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
                supported = output.Contains("VK_NV_low_latency2", StringComparison.Ordinal) &&
                            output.Contains("VK_KHR_present_id", StringComparison.Ordinal);
            }
        }
        catch
        {
            supported = null;
        }

        _lowLatencyProbed = true;
        _lowLatencySupported = supported;
        await Dispatcher.UIThread.InvokeAsync(() => ApplyLowLatencySupport(supported));
    }

    private void OnCommitted(object? sender, SelectionChangedEventArgs e) => Commit();
    private void OnRenderScaleChanged(object? sender, RangeBaseValueChangedEventArgs e) => Commit();

    private void ShowRenderScale()
    {
        RenderScalePanel.IsVisible = _settings.Fixed4K;
        int percent = (int)RenderScaleSlider.Value;
        var size = AstroHybrid.App.Services.RenderResolutionPatcher.Scaled4KRenderSize(percent);
        RenderScaleText.Text = $"{percent}% ({size.Width} × {size.Height})";
    }

    private void OnCheckCommitted(object? sender, RoutedEventArgs e) => Commit();

    private void Commit(bool updateUpscale = false)
    {
        if (_loading)
        {
            return;
        }

        if (ResolutionBox.SelectedItem is DisplaySize resolution)
        {
            _settings.Width = resolution.Width;
            _settings.Height = resolution.Height;
        }
        _settings.FpsLimit = FpsBox.SelectedIndex >= 0 ? FpsValues[FpsBox.SelectedIndex] : 60;
        _settings.Fullscreen = FullscreenBox.IsChecked == true;
        if (WindowSizeBox.SelectedIndex >= 0)
        {
            _settings.WindowSize = WindowSizeOptions.Normalize(WindowSizeBox.SelectedIndex);
        }
        _settings.Ultrawide = UltrawideBox.IsChecked == true && UltrawideBox.IsEnabled;
        if (RenderResolutionBox.SelectedIndex >= 0)
        {
            _settings.Fixed1080p = RenderResolutionBox.SelectedIndex == 1;
            _settings.Fixed4K = RenderResolutionBox.SelectedIndex == 2;
        }
        if (_settings.Fixed4K)
            _settings.RenderScalePercent = (int)RenderScaleSlider.Value;
        ShowRenderScale();
        _settings.GpuIndex = GpuBox.SelectedIndex > 0 ? GpuBox.SelectedIndex - 1 : -1;
        _settings.VSync = VsyncBox.IsChecked == true;
        _settings.LowLatency = LowLatencyBox.IsChecked == true && LowLatencyBox.IsEnabled;
        _settings.Lighting = RayTracingBox.SelectedIndex == 1 ? 1 : 0;
        if (updateUpscale)
        {
            _settings.Fsr = (UpscaleBox.SelectedItem as string) switch
            {
                Fsr3Label => "fsr3",
                Fsr4Label => "fsr4",
                _ => "",
            };
        }
        _settings.OverlayMode = OverlayBox.SelectedIndex >= 0 ? OverlayValues[OverlayBox.SelectedIndex] : "";
        _settings.PresentFilter = PresentFilterBox.SelectedIndex >= 0 ? PresentFilterValues[PresentFilterBox.SelectedIndex] : "area";

        RayTracingNote.Text = _settings.Lighting == 1
            ? "ON: the base build. Kyty's software ray tracing runs the game's tiled lighting and GI passes (KYTY_RT_SOFTWARE)."
            : "OFF: AstroBot-NonRT, the faster lighting build. Switch to ON to play the original ray-traced lighting.";

        RefreshWindowSize();
        _backend.SaveSettings(_settings);
        _backend.SetStatus("Settings saved");
    }

    /// <summary>Largest 16:9 preset that fits the pixel work area, used by Best Settings.</summary>
    public static (int Width, int Height) PickResolution(PixelSize available)
    {
        var bestWidth = 1280;
        var bestHeight = 720;
        foreach (var candidate in WidescreenResolutions)
        {
            // Best Settings keeps its 1440p limit. Users can select a 4K display explicitly.
            if (candidate.Width <= 2560 && candidate.Width <= available.Width && candidate.Height <= available.Height)
            {
                bestWidth = candidate.Item1;
                bestHeight = candidate.Item2;
            }
        }

        return (bestWidth, bestHeight);
    }
}
