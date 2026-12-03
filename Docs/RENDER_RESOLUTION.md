# Checking the effective render resolution

In the Windows or Linux launcher, select the detailed Performance Overlay. In the game, F2 toggles the overlay and Shift+F2 switches between the compact and detailed views. The Frames section shows the most recent temporal pass, the reconstruction path, the guest video-out buffer, the swapchain and the window drawable. During a menu, cutscene or loading screen the temporal pass may be absent.

| Stage | Meaning |
| --- | --- |
| Internal resolution | The size used to render the 3D scene. The game's dynamic resolution controller can change it between frames. |
| Temporal input and output | The dimensions the game passes to its temporal anti-aliasing shader. DLSS, FSR and XeSS use the same dimensions when they replace that pass. A request can fall back to the game shader for individual frames. |
| Render targets | The images backing the passes. Their dimensions can differ from the logical dimensions the pass uses. The diagnostic log reports the texture and first output attachment sizes described by the guest draw. |
| Guest video-out | The completed image the game submits for a flip. It can include game UI composited after the temporal pass. |
| Swapchain | The pixel dimensions of the Vulkan images submitted for presentation. The final blit or box filter resizes the guest image to the swapchain when the extents differ. |
| Window and display | The window's drawable size is measured in pixels. The desktop's active display mode and the physical monitor have their own dimensions. The current fullscreen toggle uses the desktop mode. |
| UI scale | The game HUD is drawn by the game. The PC performance overlay is drawn separately at the swapchain size and scales its text to fit. |

The current launcher resolution preset supplies the window dimensions. The game selects the internal resolution independently. On the stock PPSA21567 01.019.000 build, the identified DRS tier table contains 1920×1080, 2432×1368, 3328×1872 and 3840×2160, with two tiers sharing 2432×1368. The existing ultrawide variants adjust the game's aspect ratio. The frame presented to the host can still have a different aspect ratio from the game image. [SDL drawable size and fullscreen modes](https://wiki.libsdl.org/SDL3/README-migration), [Vulkan swapchain image extent](https://registry.khronos.org/vulkan/specs/latest/man/html/VkSwapchainCreateInfoKHR.html)

The early overlay's Guest output row used the configured display dimensions. Guest video-out now shows the source image that reaches the presenter. Configured display appears separately when the requested dimensions differ from the drawable.

The Windows launcher offers 1280×720 as a window preset. Avalonia's Best Settings also chooses a window preset from the desktop work area. That work area and the desktop mode can have different dimensions. Display scaling and the compositor can affect the actual drawable. Check the drawable and the temporal pass independently when investigating a 720p report. [Avalonia screen work area](https://docs.avaloniaui.net/api/avalonia/platform/screen#workingarea-property)

To collect dimensions for a support report, set `ASTROHYBRID_RESOLUTION_STATS=1` in the game's environment. The runtime logs a histogram of recorded temporal passes every 10 seconds. The video-out, destination picture, swapchain and drawable fields describe the most recent recorded presentation. A histogram can include several different DRS tiers. Counts are pass observations. Use the existing frame-time logs for performance measurement.

For a resolution comparison, record the scene, selected preset, fullscreen state, reconstruction request and effective path. Capture the temporal input and output and the final presentation dimensions together. A 1:1 temporal pass can still be followed by a resize during presentation.

## Measured examples

With PPSA21567 01.019.000 on Windows and an RTX 5070 Ti, the game used TAA with external reconstruction and frame generation disabled. The world map included 3840×2160 → 3840×2160 temporal passes. Sky Garden included 1920×1080 → 2432×1368 passes, with a 1920×1080 color texture and a 2432×1368 temporal target. Across these runs the presenter received a 3840×2160 video-out image.

| Requested display | Window mode | Vulkan swapchain and drawable |
| --- | --- | --- |
| 1920×1080 | Windowed | 1920×1080 |
| 2560×1440 | Windowed | 2560×1440 |
| 3440×1440 | Windowed, ultrawide executable | 3440×1440 |
| 3840×2160 | Windowed | 3840×2160 |
| 2560×1440 | Borderless on a 3440×1440 desktop | 3440×1440 |
