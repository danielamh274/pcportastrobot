# Astro Bot — Native PC Port (AstroHybrid)

<a href="https://recomplauncher.com/game/pcportastrobot"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

A native PC port of **Astro Bot** (PPSA21567, v01.019.000) for **Windows** and **Linux**, with **60+ FPS** support, **NVIDIA DLSS Super Resolution & (Multi) Frame Generation**, **AMD FSR Upscaling & Frame Generation**, **NVIDIA Reflex**, **Ultrawide (21:9 / 32:9)**, **Stability Mode**, **RecompLauncher** integration, and full controller support.

**No game files are in this repository or in the download**, and none will be: no game executable, assets, shaders, keys, saves, or game artwork. You need your own legally owned decrypted dump of the game; the setup converts it locally on your PC.

## How It Works

This is **not an emulator** — it is a native PC port:

- **AnyPS5:** Relinks the game's original x86-64 code directly into a native PC executable (`AstroBot.exe`), with PS5 system libraries (kernel, libc, audio, controller input, save data, etc.) implemented natively.
- **Vulkan Graphics Translation:** Translates the game's native PS5 graphics command buffers and shaders directly to **Vulkan**, with **NVIDIA DLSS**, **AMD FSR**, **Frame Generation**, and **NVIDIA Reflex** integrated on top.

## Download and Play

1. Download the **AstroBotPC-AstroHybrid** zip from the [latest release](https://github.com/imnotsharingmyname/pcportastrobot/releases/latest) and extract it anywhere with ~1 GB free (your game dump stays where it is).
2. Run **AstroHybrid.exe**. Select your Astro Bot dump folder, any standalone ZArchive (`.zar`, no rename required), or a PS5 fake package (`.pkg`) or image (`.ffpfsc`, `.ffpfs`, `.ffpkg`, `.exfat`), read in place (see [Docs/PKG.md](Docs/PKG.md)), and click **Check source**. The quick check validates the index and required startup files with byte progress before enabling **Install**; it does not decompress every optional game-data block. Setup extracts only the startup files it needs and builds the Windows version locally in about two minutes without modifying your source.
3. On first launch, the app automatically detects your CPU, GPU, RAM, and display and applies the best settings for your PC. You can customize anything on the **Graphics**, **Controller**, and **Advanced** pages.
4. Click **Play**.

Other Astro Bot versions are accepted (only v01.019.000 has been fully tested).  
Command line: `AstroHybrid.exe --setup "<dump folder, .zar, .pkg or image>"` runs setup headless; `--remove-game` removes what setup built.

## What You Need for 60 FPS

### 60+ FPS with Frame Generation (Recommended)
- **OS:** Windows 10 / 11 (64-bit) or Linux
- **CPU:** 6-core / 12-thread modern processor (e.g., Ryzen 5 5600 / Core i5-12400 or better)
- **GPU:** NVIDIA RTX 40/50-series (DLSS Frame Generation) or Vulkan 1.3 GPU (AMD FSR Frame Generation), 8 GB+ VRAM
- **RAM:** 16–32 GB

### 60 FPS Native (without Frame Generation)
- **OS:** Windows 10 / 11 (64-bit) or Linux
- **CPU:** 8-core / 16-thread high single-thread processor (e.g., Ryzen 7 7700X / 7800X3D or Core i7-13700K+)
- **GPU:** Vulkan 1.3 GPU, RTX 4060 Ti / 5060 or equivalent AMD GPU (with DLSS / FSR Quality or Balanced for 1440p)
- **RAM:** 32 GB recommended

### Minimum (30 FPS)
- **OS:** Windows 10 / 11 (64-bit) or Linux
- **CPU:** 6-core / 12-thread modern processor
- **GPU:** Vulkan 1.3 capable GPU (8 GB VRAM recommended)
- **RAM:** 16 GB

**Controllers:** DualSense (HD haptics, controller speaker, light bar, adaptive triggers, motion sensors), DualShock 4, Xbox, Switch Pro and compatible pads, and generic pads (whichever pad you press becomes Player 1).

## Screenshots

### Gameplay
![Sky Garden Gameplay](docs/screenshots/gameplay-skygarden.png)

### Launcher
| Home | Graphics |
|---|---|
| ![Home page](docs/screenshots/app-home.png) | ![Graphics page](docs/screenshots/app-graphics.png) |
| **Controller** | **Advanced** |
| ![Controller page](docs/screenshots/app-controller.png) | ![Advanced page](docs/screenshots/app-advanced.png) |

## Features & Progress

- **Upscaling & Frame Generation (NVIDIA & AMD):**
  - **NVIDIA DLSS Super Resolution** (Quality / Balanced / Performance / DLAA) on any RTX GPU, **DLSS Frame Generation (2x)** on RTX 40-series+, **Multi Frame Generation (3x / 4x)** on RTX 50-series, **Adaptive Frame Generation**, and **NVIDIA Reflex**.
  - **AMD FSR** upscaling (FSR 4 / 3.1 / 2) and **FSR Frame Generation** for AMD, Intel, and non-RTX GPUs. FSR 4.1.2 runs on Radeon RX 9000 and, through the AMD FSR SDK 2.4 runtime's INT8 model, on RX 6000 / 7000 (verified on an RX 6800 XT); other GPUs get FSR 3.1.
- **60+ FPS & Real-Time Game Speed:** Full real-time game speed at any frame rate (no slow motion below 60 FPS), with stable cloth and physics simulation.
- **Pre-Launch Shader Prep & Stability:** Smooth shader preparation before gameplay, VSync default, and stability guards.
- **Windows & Native Linux Support:** Full Windows launcher (`AstroHybrid.exe`) with built-in auto-updater and **RecompLauncher** integration, plus native Linux support.
- **Ultrawide Display Support:** Native 21:9 and 32:9 ultrawide render-space support.
- **Window Size:** Graphics > Advanced > Window size sets the windowed size apart from Resolution (Automatic fits the screen, or 360p to 2160p at the shape of the Resolution). The picture keeps its aspect ratio with bars, the window is fitted to the desktop's usable area, and `F11` restores the windowed size and position. Runtime variables: `KYTY_GPU_WINDOW_WIDTH` / `KYTY_GPU_WINDOW_HEIGHT` (0 or unset: Automatic).
- **Standalone ZArchive & Mods Support:** Supports standard dump folders, `app0.zar` within them, and standalone `.zar` files with quick required-entry validation, plus a dedicated `mods` folder.
- **Built-in Performance Overlay:** Shows on-screen FPS and native game FPS (`F2`). Use `Shift+F2` for the detailed view, including the [effective render resolution](Docs/RENDER_RESOLUTION.md). `F11` / `Alt+Enter` toggles fullscreen.
- **Laptop / Hybrid GPU Support:** Automatically detects discrete GPUs on Optimus / dual-GPU laptops and lets you pick your Vulkan adapter in Graphics settings.
- **Local Trophies:** A Trophies page lists the game's trophies with your progress and shows an in-game notification for each new one, no PSN account or key needed ([details](Docs/TROPHIES.md)).
- **Full Controller Support:**
  - **DualSense:** HD haptics, controller speaker, adaptive triggers (adjustable strength), light bar, and gyro/accelerometer motion.
  - **DualShock 4, Xbox, Switch Pro & Generic Pads:** Full support with customizable vibration strength, Switch gyro calibration, and right-stick tilt/motion controls.
  - **Controller Prompts:** Controller page → Preferred Controller → Controller Prompts switches the in-game button icons and Accessibility button text (31 languages) between PlayStation (default) and Xbox. The choice is independent of the pad you use and is applied on the next start: the launcher writes the patched files to `mods/`, so the dump and your own mods are left untouched. Verified with PPSA21564 01.007.000 and PPSA21567 01.019.000 (face buttons, L1/L2/R1/R2, discovery prompts, and Accessibility button text); the D-pad, touch pad, microphone icons, and pre-rendered tutorial videos are unchanged.

## Notes on Upscaling & Frame Generation

- **NVIDIA DLSS Super Resolution & Reflex:** Any NVIDIA RTX GPU.
- **NVIDIA DLSS Frame Generation:** RTX 40-series or newer (3x / 4x Multi Frame Generation requires RTX 50-series).
- **AMD FSR Upscaling & Frame Generation:** Supported across Vulkan 1.3 GPUs (AMD, NVIDIA, Intel).
- **Intel XeSS Super Resolution** (Graphics page → Upscaling → Intel XeSS, `ASTROHYBRID_XESS=1`; Kyty patch
  0064): replaces the game's temporal upscale pass, on the XMX engines of Intel Arc (cards, and the Arc
  graphics of Lunar Lake / Panther Lake such as Arc 140V and Arc B390) and through DP4a on most other GPUs.
  Needs `libxess.dll` (XeSS SDK 2.0 or newer, [github.com/intel/xess](https://github.com/intel/xess)) next to
  the game or in the install folder; tested with 2.0.2 on an Arc B390. XeSS frame generation and Xe Low
  Latency are D3D12-only in the SDK, so they are not available here; best settings pick XeSS on Intel Arc
  and Iris Xe.
- **GPU statistics in the overlay on Windows** (Kyty patch 0063): utilization (busiest engine, the game's own
  share), dedicated / shared memory, clock, power and temperature of the GPU the renderer uses, on every
  vendor (Intel Graphics Control Library on Intel, D3DKMT on NVIDIA / AMD, SoC temperature from ACPI on
  integrated GPUs). Before, Windows showed "GPU n/a".
- **AMD FSR Frame Generation on Intel Arc** (Kyty patch 0065): GPUs with a single graphics queue take FSR's
  three queues from a compute family that presents, and FSR's oversized descriptor pools (which Intel's
  driver refused, so the context was never created) are reduced. Tested on an Arc B390 with XeSS: 46 FPS
  on screen with the game at 23 FPS.
- Frame Generation is active while the game window is focused. Do not combine it with NVIDIA Smooth Motion.

## Status

Work in progress, personal research project. Not affiliated with or endorsed by Sony Interactive Entertainment, Team ASOBI, NVIDIA, or AMD. Astro Bot is a trademark of its owners; NVIDIA, DLSS, and Reflex are trademarks of NVIDIA; AMD and FidelityFX / FSR are trademarks of AMD.
