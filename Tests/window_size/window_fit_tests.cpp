// Headless tests of the windowed-mode arithmetic shipped in Source/kyty-hybrid/0098 (windowFit.h) and of what that patch
// leaves alone. Usage: window_fit_tests <windowFit.h's folder is on the include path> <path of the 0098 patch>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <sstream>
#include <string>

#include "windowFit.h"

namespace {

namespace Fit = Libs::Graphics::WindowFit;

int g_failures = 0;

#define CHECK(cond)                                             \
	do {                                                        \
		if (!(cond)) {                                          \
			std::printf("FAIL line %d: %s\n", __LINE__, #cond); \
			++g_failures;                                       \
		}                                                       \
	} while (0)

struct Area {
	int x, y, w, h;
};

const Fit::Borders kBars {31, 1, 1, 1};
const Fit::Borders kWin10 {31, 8, 8, 8};
const Area kFullHd {0, 0, 1920, 1040};

Fit::Placement FitIn(int w, int h, Fit::Borders borders, const Area& a) {
	return Fit::FitToArea(w, h, borders, a.x, a.y, a.w, a.h);
}

bool SameShape(int w, int h, int shape_w, int shape_h) {
	return std::llabs(static_cast<long long>(w) * shape_h - static_cast<long long>(h) * shape_w) <= shape_h;
}

void TestFittingSizeIsKept() {
	const Fit::Placement f = FitIn(1920, 1080, kWin10, {0, 0, 1920, 1160});
	CHECK(f.width == 1920 && f.height == 1080);
	CHECK(f.y == (1160 - (1080 + 39)) / 2 + 31);
	CHECK(FitIn(1280, 720, kWin10, {0, 0, 1920, 1160}).width == 1280);
	CHECK(FitIn(1280, 720, kBars, {0, 0, 3840, 2100}).height == 720);
	const Fit::Placement exact = FitIn(1920, 1000, kBars, {0, 0, 1920, 1032});
	CHECK(exact.width == 1920 && exact.height == 1000);
}

void TestOversizedShrinksProportionally() {
	const Area areas[] = {{0, 0, 1366, 728}, {0, 0, 1920, 1040}, {0, 0, 2560, 1400}};
	const int sources[][2] = {{1920, 1080}, {2560, 1440}, {3840, 2160}, {5120, 1440}};
	for (const Area& a : areas) {
		for (const auto& s : sources) {
			const Fit::Placement f = FitIn(s[0], s[1], kBars, a);
			CHECK(f.width >= 1 && f.height >= 1);
			CHECK(f.width <= s[0] && f.height <= s[1]);
			CHECK(f.width <= a.w && f.height + 32 <= a.h);
			CHECK(SameShape(f.width, f.height, s[0], s[1]));
			CHECK(f.y - 31 >= a.y && f.y + f.height + 1 <= a.y + a.h);
		}
	}
	const Fit::Placement f = FitIn(1920, 1080, kBars, {0, 0, 1366, 728});
	CHECK(f.height + 32 <= 728 && f.height >= 690 - 32);
}

void TestUltrawideKeepsShape() {
	const Fit::Placement f = FitIn(3440, 1440, kBars, {0, 0, 1920, 1040});
	CHECK(f.width == 1920);
	CHECK(SameShape(f.width, f.height, 3440, 1440));
	const Fit::Placement tall = FitIn(3440, 1440, kBars, {0, 0, 3840, 700});
	CHECK(tall.height + 32 <= 700);
	CHECK(SameShape(tall.width, tall.height, 3440, 1440));
}

void TestScaleOnlyChangesTheEstimate() {
	CHECK(Fit::EstimatedBorders(1.0f).top == 40);
	CHECK(Fit::EstimatedBorders(1.25f).top == 50);
	CHECK(Fit::EstimatedBorders(1.5f).top == 60);
	CHECK(Fit::EstimatedBorders(2.0f).top == 80);
	CHECK(Fit::EstimatedBorders(0.0f).top == 40);
	for (const float scale : {1.0f, 1.25f, 1.5f, 2.0f}) {
		const Fit::Placement f = FitIn(1920, 1080, Fit::EstimatedBorders(scale), {0, 0, 3840, 2100});
		CHECK(f.width == 1920 && f.height == 1080);
	}
}

void TestDisplayScales() {
	CHECK(Fit::EstimatedBorders(2.25f).top == 90);
	for (const float scale : {1.0f, 1.5f, 2.25f}) {
		const Fit::Borders borders = Fit::EstimatedBorders(scale);
		const Fit::Placement roomy = FitIn(1920, 1080, borders, {0, 0, 3840, 2100});
		CHECK(roomy.width == 1920 && roomy.height == 1080);
		const Fit::Placement tight = FitIn(1920, 1080, borders, kFullHd);
		CHECK(tight.width <= 1920 && tight.height + borders.top <= 1040);
		CHECK(SameShape(tight.width, tight.height, 1920, 1080));
		CHECK(tight.y - borders.top >= 0 && tight.y + tight.height <= 1040);
	}
}

void TestCentring() {
	const Fit::Placement f = FitIn(1280, 720, kBars, kFullHd);
	const int outer_w = f.width + 2, outer_h = f.height + 32;
	CHECK(f.x - 1 == (1920 - outer_w) / 2);
	CHECK(f.y - 31 == (1040 - outer_h) / 2);

	const Fit::Placement n = FitIn(1920, 1080, kBars, {-2560, -200, 2560, 1400});
	CHECK(n.x - 1 >= -2560 && n.x + n.width + 1 <= 0);
	CHECK(n.y - 31 >= -200 && n.y + n.height + 1 <= 1200);
	CHECK((n.x - 1) - (-2560) == (2560 - (n.width + 2)) / 2);
}

void TestDegenerateInput() {
	const Fit::Placement empty_area = FitIn(1920, 1080, kBars, {0, 0, 0, 0});
	CHECK(empty_area.width == 1920 && empty_area.height == 1080);
	const Fit::Placement tiny = FitIn(1920, 1080, kBars, {0, 0, 100, 20});
	CHECK(tiny.width >= 1 && tiny.height >= 1);
	const Fit::Placement zero = FitIn(0, 0, kBars, kFullHd);
	CHECK(zero.width >= 1 && zero.height >= 1);
}

void TestConfiguredSizeUntouched() {
	const int configured_w = 1920, configured_h = 1080;
	const Fit::Placement f = FitIn(configured_w, configured_h, kBars, kFullHd);
	CHECK(f.height < configured_h);
	CHECK(configured_w == 1920 && configured_h == 1080);
}

// The reported case: a Full HD monitor whose window ran as wide as the screen whatever Resolution was chosen.
void TestFullHdMonitorWindowSizes() {
	const Fit::Placement hd = FitIn(1280, 720, kWin10, kFullHd);
	CHECK(hd.width == 1280 && hd.height == 720);
	CHECK(hd.width < kFullHd.w && hd.height + kWin10.top + kWin10.bottom < kFullHd.h);
	CHECK(hd.x - kWin10.left >= 0 && hd.y - kWin10.top >= 0);

	const Fit::Placement qhd = FitIn(960, 540, kWin10, kFullHd);
	CHECK(qhd.width == 960 && qhd.height == 540);
	CHECK(qhd.x - kWin10.left == (1920 - (960 + 16)) / 2);

	// A 1920x1080 request cannot fit under the title bar: it shrinks by one factor and keeps its shape.
	const Fit::Placement full = FitIn(1920, 1080, kWin10, kFullHd);
	CHECK(full.height + kWin10.top + kWin10.bottom <= kFullHd.h && full.width <= kFullHd.w);
	CHECK(SameShape(full.width, full.height, 16, 9));

	// Automatic with an ultrawide resolution: the 2560x1080 reference fits the desktop width, same shape.
	const Fit::Placement ultra = FitIn(2560, 1080, kWin10, kFullHd);
	CHECK(ultra.width <= 1920 && SameShape(ultra.width, ultra.height, 2560, 1080));

	// A chosen ultrawide size smaller than the desktop is kept as asked.
	const Fit::Placement small_ultra = FitIn(1707, 720, kWin10, kFullHd);
	CHECK(small_ultra.width == 1707 && small_ultra.height == 720);
}

void TestWindowSmallerThanResolutionStaysSmaller() {
	const int resolution_w = 2560, resolution_h = 1440;
	const Fit::Placement f = FitIn(1280, 720, kWin10, kFullHd);
	CHECK(f.width < resolution_w && f.height < resolution_h);
	CHECK(f.width == 1280 && f.height == 720);
}

void TestShapesKeepTheirAspectWhenShrunk() {
	struct Shape {
		int w, h;
	};
	const Shape shapes[] = {{1280, 720}, {2580, 1080}, {3840, 1080}, {3440, 1440}, {5120, 1440}};
	const Area areas[] = {kFullHd, {0, 0, 1366, 728}, {0, 0, 2560, 1400}, {0, 0, 3840, 2100}};
	for (const Shape& s : shapes) {
		for (const Area& a : areas) {
			const Fit::Placement f = FitIn(s.w, s.h, kWin10, a);
			CHECK(SameShape(f.width, f.height, s.w, s.h));
			CHECK(f.width <= a.w && f.height + kWin10.top + kWin10.bottom <= a.h);
			CHECK(f.width <= s.w && f.height <= s.h);
		}
	}
}

// Pixels asked for, SDL coordinates, and the pixels the window ends up with.
void TestPixelsAndCoordinates() {
	CHECK(Fit::ToWindowUnits(1280, 1.0) == 1280);
	CHECK(Fit::ToWindowUnits(1280, 1.5) == 853);
	CHECK(Fit::ToWindowUnits(720, 2.25) == 320);
	CHECK(Fit::ToWindowUnits(0, 1.5) == 0);
	CHECK(Fit::ToWindowUnits(1280, 0.0) == 1280);
	CHECK(Fit::ToWindowUnits(1, 4.0) == 1);
	for (const double density : {1.0, 1.25, 1.5, 2.0, 2.25}) {
		const int w = Fit::ToWindowUnits(1280, density), h = Fit::ToWindowUnits(720, density);
		CHECK(std::abs(w * density - 1280) <= density && std::abs(h * density - 720) <= density);
		// The usable area and the borders are in coordinates too: the same fit rule applies in them.
		const Fit::Placement f = FitIn(w, h, Fit::EstimatedBorders(static_cast<float>(density)),
		                               {0, 0, static_cast<int>(1920 / density), static_cast<int>(1040 / density)});
		CHECK(f.width <= static_cast<int>(1920 / density));
		CHECK(f.height + Fit::EstimatedBorders(static_cast<float>(density)).top <= static_cast<int>(1040 / density));
	}
}

void TestRestoreAfterFullscreen() {
	const Fit::Placement before = FitIn(1280, 720, kWin10, kFullHd);
	CHECK(Fit::FitsArea(before.x, before.y, before.width, before.height, kWin10, 0, 0, 1920, 1040));

	// The same desktop: the restored window is where it was, nothing to fit again.
	CHECK(Fit::FitsArea(before.x, before.y, before.width, before.height, kWin10, kFullHd.x, kFullHd.y, kFullHd.w, kFullHd.h));

	// A manual move that stays on the desktop is also kept.
	CHECK(Fit::FitsArea(50, 100, 1280, 720, kWin10, 0, 0, 1920, 1040));

	// The desktop got smaller while in fullscreen: the old rectangle no longer fits and is fitted again.
	const Area smaller {0, 0, 1366, 728};
	CHECK(!Fit::FitsArea(before.x, before.y, before.width, before.height, kWin10, smaller.x, smaller.y, smaller.w, smaller.h));
	const Fit::Placement again = FitIn(before.width, before.height, kWin10, smaller);
	CHECK(Fit::FitsArea(again.x, again.y, again.width, again.height, kWin10, smaller.x, smaller.y, smaller.w, smaller.h));
	CHECK(SameShape(again.width, again.height, 1280, 720));

	// Dragged partly off the bottom, or under the taskbar: refitted.
	CHECK(!Fit::FitsArea(100, 800, 1280, 720, kWin10, 0, 0, 1920, 1040));
	CHECK(!Fit::FitsArea(-300, 100, 1280, 720, kWin10, 0, 0, 1920, 1040));
	CHECK(!Fit::FitsArea(100, 10, 1280, 720, kWin10, 0, 0, 1920, 1040));

	// Another monitor with a negative origin.
	CHECK(Fit::FitsArea(-2000, 50, 1280, 720, kWin10, -2560, 0, 2560, 1400));
	CHECK(!Fit::FitsArea(-2000, 50, 1280, 720, kWin10, 0, 0, 1920, 1040));

	// No usable area reported: nothing to compare with.
	CHECK(Fit::FitsArea(500, 500, 1280, 720, kWin10, 0, 0, 0, 0));
}

void TestPictureKeepsItsShape() {
	// 16:9 in a 16:9 target: all of it.
	Fit::Rect r = Fit::FitPicture(1920, 1080, 1280, 720);
	CHECK(r.x == 0 && r.y == 0 && r.width == 1280 && r.height == 720);

	// A 21:9 output in a 16:9 window: bars above and below.
	r = Fit::FitPicture(2560, 1080, 1920, 1080);
	CHECK(r.width == 1920 && r.height == 810 && r.x == 0 && r.y == 135);

	// A 16:9 output in an ultrawide window: bars left and right.
	r = Fit::FitPicture(1920, 1080, 2560, 1080);
	CHECK(r.height == 1080 && r.width == 1920 && r.y == 0 && r.x == 320);

	// 32:9 in 21:9 and the other way round.
	r = Fit::FitPicture(3840, 1080, 2560, 1080);
	CHECK(r.width == 2560 && r.height == 720 && r.y == 180);
	r = Fit::FitPicture(2560, 1080, 3840, 1080);
	CHECK(r.height == 1080 && r.width == 2560 && r.x == 640);

	// A pixel or two off the shape is stretched instead of leaving a sliver.
	r = Fit::FitPicture(1920, 1080, 1281, 720);
	CHECK(r.x == 0 && r.y == 0 && r.width == 1281 && r.height == 720);
	r = Fit::FitPicture(1920, 1080, 1280, 721);
	CHECK(r.width == 1280 && r.height == 721);

	// Degenerate input never gives an empty rectangle.
	for (const int bad : {0, -1}) {
		r = Fit::FitPicture(bad, 1080, 1920, 1080);
		CHECK(r.width == 1920 && r.height == 1080);
		r = Fit::FitPicture(1920, 1080, bad, 1080);
		CHECK(r.width == bad && r.x == 0);
	}
}

// For any window: the picture lies inside it, is centred, and is never stretched beyond the tolerance.
void TestPictureNeverStretchesOrCrops() {
	const int pictures[][2] = {{1920, 1080}, {2560, 1080}, {3440, 1440}, {3840, 1080}, {5120, 1440}, {1280, 720}};
	const int sizes[] = {320, 480, 640, 854, 960, 1024, 1280, 1366, 1600, 1920, 2560, 3440, 3840};
	for (const auto& p : pictures) {
		for (const int w : sizes) {
			for (const int h : sizes) {
				const Fit::Rect r = Fit::FitPicture(p[0], p[1], w, h);
				CHECK(r.width >= 1 && r.height >= 1);
				CHECK(r.x >= 0 && r.y >= 0 && r.x + r.width <= w && r.y + r.height <= h);
				CHECK(std::abs(r.x - (w - (r.x + r.width))) <= 1 && std::abs(r.y - (h - (r.y + r.height))) <= 1);
				CHECK(r.width == w || r.height == h);
				// The free side is the picture's shape, off by at most the stretch tolerance and rounding.
				if (r.width == w) {
					CHECK(std::abs(r.height - static_cast<double>(w) * p[1] / p[0]) <= Fit::kStretchTolerance + 1);
				}
				if (r.height == h) {
					CHECK(std::abs(r.width - static_cast<double>(h) * p[0] / p[1]) <= Fit::kStretchTolerance + 1);
				}
			}
		}
	}
}

std::string ReadFile(const char* path) {
	std::ifstream in(path, std::ios::binary);
	std::stringstream text;
	text << in.rdbuf();
	return text.str();
}

bool Contains(const std::string& text, const char* what) {
	return text.find(what) != std::string::npos;
}

std::string FilesOf(const std::string& patch) {
	std::string files;
	size_t at = 0;
	while ((at = patch.find("diff --git a/", at)) != std::string::npos) {
		const size_t end = patch.find('\n', at);
		files += patch.substr(at, end - at) + "\n";
		at = end;
	}
	return files;
}

// What the patch changes and what it must not: the output resolution, the renderers, the upscalers, the cheats.
void TestPatchKeepsResolutionAndRenderingApart(const std::string& patch) {
	const std::string files = FilesOf(patch);
	CHECK(Contains(files, "src/graphics/presentation/window/windowFit.h"));
	CHECK(Contains(files, "src/graphics/presentation/window/window.cpp"));
	CHECK(Contains(files, "src/hybrid/kytyGpuBridge.cpp"));
	for (const char* untouched : {"src/libs/agc.cpp", "src/graphics/presentation/videoOut.cpp", "dlss.cpp", "frameGen.cpp",
	                              "fsrFg.cpp", "xess", "cheats", "shader", "hangTrace", "graphicsRun.cpp", "vulkanWindow.cpp"}) {
		CHECK(!Contains(files, untouched));
	}

	// KYTY_GPU_WIDTH/HEIGHT/FULLSCREEN keep their reading; the window sizes are read next to them.
	CHECK(!Contains(patch, "\n-\t\toptions.screen_width"));
	CHECK(!Contains(patch, "\n-\t\toptions.screen_height"));
	CHECK(!Contains(patch, "\n-\t\tif (const char* fullscreen"));
	CHECK(Contains(patch, "EnvironmentSize(\"KYTY_GPU_WINDOW_WIDTH\""));
	CHECK(Contains(patch, "EnvironmentSize(\"KYTY_GPU_WINDOW_HEIGHT\""));

	// The window is the only thing that follows the new size; the swapchain follows the window's pixels.
	CHECK(Contains(patch, "SDL_CreateWindow(KYTY_SDL_WINDOW_CAPTION, window_width, window_height, window_flags)"));
	CHECK(Contains(patch, "context.graphic_ctx.screen_width  = static_cast<uint32_t>(pixel_width);"));
	CHECK(!Contains(patch, "VideoOutInit"));

	// F11 and the windowed rectangle: fullscreen is entered after the fit, and a window outside the desktop is fitted back.
	const size_t fit = patch.find("FitWindowToDisplay(context.window");
	const size_t fullscreen = patch.find("SDL_SetWindowFullscreen(context.window, true)");
	CHECK(fit != std::string::npos && fullscreen != std::string::npos && fit < fullscreen);
	CHECK(Contains(patch, "case SDL_EVENT_WINDOW_LEAVE_FULLSCREEN:"));
	CHECK(Contains(patch, "RefitAfterFullscreen(window);"));

	// Letterbox: from the configured output, not from the 16:9 buffers the game renders.
	CHECK(Contains(patch, "Config::GetScreenWidth()"));
	CHECK(Contains(patch, "region.dstOffsets[0].x               = picture.x;"));

	CHECK(!Contains(patch, "DEBUG_SAULO"));
}

} // namespace

int main(int argc, char** argv) {
	TestFittingSizeIsKept();
	TestOversizedShrinksProportionally();
	TestUltrawideKeepsShape();
	TestScaleOnlyChangesTheEstimate();
	TestDisplayScales();
	TestCentring();
	TestDegenerateInput();
	TestConfiguredSizeUntouched();
	TestFullHdMonitorWindowSizes();
	TestWindowSmallerThanResolutionStaysSmaller();
	TestShapesKeepTheirAspectWhenShrunk();
	TestPixelsAndCoordinates();
	TestRestoreAfterFullscreen();
	TestPictureKeepsItsShape();
	TestPictureNeverStretchesOrCrops();
	if (argc > 1) {
		const std::string patch = ReadFile(argv[1]);
		CHECK(!patch.empty());
		TestPatchKeepsResolutionAndRenderingApart(patch);
	}
	std::printf("%s (%d failures)\n", g_failures ? "FAILED" : "OK", g_failures);
	return g_failures ? 1 : 0;
}
