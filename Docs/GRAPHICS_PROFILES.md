# Display and render resolution

Choose the display resolution in Graphics for the size requested from the window and presenter. In borderless fullscreen the drawable follows the desktop display mode. Vulkan creates swapchain images for the drawable within the surface's limits. The render profile controls the game separately.

| Render profile | Scene resolution | Temporal output |
| --- | --- | --- |
| Dynamic (game) | Varies with the game's dynamic resolution controller | Selected by the game |
| Fixed 1920 × 1080 | 1920 × 1080 | Selected by the game |
| Fixed 4K temporal output | The displayed render scale sets the scene size | 3840 × 2160 |

In the 4K profile, the render scale ranges from 50% to 100% of the output width and height. The launcher displays the resulting dimensions after rounding to a 16:9 size that fits the game's alignment. For example, 60% gives 2304 × 1296 and 67% gives 2560 × 1440.

For 1:1 rendering and presentation at 4K, select the fixed 4K profile at 100%, choose the 3840 × 2160 display preset, and use the game's TAA. Check that the drawable and swapchain are also 3840 × 2160. In borderless mode the desktop must be running at 3840 × 2160 for this match.

Fixed profiles create a local executable from the installed game variant. The launcher checks the render signatures before generating it and reports a launch error when the selected profile cannot be applied. Dynamic uses the original render policy.

## Game and presentation limits

The measurements used PPSA21567 01.019.000. Sky Garden at 1080p internal could use a 2432 × 1368 temporal output. The game composited a 3840 × 2160 video-out image, then the presenter resized it for smaller drawables. A 1:1 temporal pass at 1080p or 1440p can still be followed by that composition and resize.

The 3440 × 1440 display preset controls host presentation. The ultrawide game variant supplies the wider projection while using the game's existing render targets. Game UI is part of the composed video-out image. The PC performance overlay is drawn separately at presentation size.

Use the detailed Performance Overlay and F2 to inspect the actual temporal input and output, reconstruction path, video-out, and swapchain when resolution diagnostics are available. A scale sets the scene dimensions. The upscaler choice separately selects which reconstruction API the runtime requests.
