#include "hybrid/cheats/astroCheatRuntime.h"
#include "fake_game.h"

#include <windows.h>

#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <string_view>
#include <thread>
#include <utility>

using astro::cheats::Cheat;
namespace cheats = astro::cheats;
namespace runtime = astro::cheats::runtime;

namespace {

int g_failures = 0;

void Check(bool condition, const char* name) {
    if (!condition) {
        std::fprintf(stdout, "FAIL: %s\n", name);
        ++g_failures;
    }
}

bool Near(float a, float b) {
    return std::fabs(a - b) < 0.001f;
}

// Real memory the nodes live in, addressed like the game's heap.
struct RealMemory {
    uint8_t* block = nullptr;
    size_t size = 0;

    explicit RealMemory(size_t bytes) : size(bytes) {
        block = static_cast<uint8_t*>(VirtualAlloc(nullptr, bytes, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE));
    }
    ~RealMemory() { VirtualFree(block, 0, MEM_RELEASE); }
    uintptr_t Base() const { return reinterpret_cast<uintptr_t>(block); }
    uintptr_t End() const { return Base() + size; }
    unsigned char* At(uintptr_t address) { return reinterpret_cast<unsigned char*>(address); }
};

// The synthetic executable: the verified image size, the code the runtime compares and the global
// pointers, committed page by page inside a reserved range of the real image's size.
struct FakeImage {
    uint8_t* base = nullptr;

    FakeImage() {
        base = static_cast<uint8_t*>(VirtualAlloc(nullptr, cheats::kImageSize, MEM_RESERVE, PAGE_NOACCESS));
        Commit(0, 0x1000);
        auto* dos = reinterpret_cast<IMAGE_DOS_HEADER*>(base);
        dos->e_magic = IMAGE_DOS_SIGNATURE;
        dos->e_lfanew = 0x80;
        auto* nt = reinterpret_cast<IMAGE_NT_HEADERS*>(base + 0x80);
        nt->Signature = IMAGE_NT_SIGNATURE;
        nt->OptionalHeader.SizeOfImage = cheats::kImageSize;
        for (const cheats::ImageBytes& check : cheats::kImageChecks) {
            Commit(check.rva, 16 + check.bytes.size());
            std::memcpy(base + check.rva, check.bytes.data(), check.bytes.size());
            if (check.global_rva != 0) {
                const int32_t displacement = static_cast<int32_t>(check.global_rva) - static_cast<int32_t>(check.rva + 7);
                std::memcpy(base + check.rva + 3, &displacement, sizeof(displacement));
            }
        }
        for (const uint32_t rva : {cheats::kHeroRva, cheats::kHeroMoveRva, cheats::kHeroSpeedRva,
                                   cheats::kHeroJumpRva, cheats::kHoverRva, cheats::kGameManagerRva}) {
            Commit(rva, 8);
        }
    }

    ~FakeImage() { VirtualFree(base, 0, MEM_RELEASE); }

    void Commit(uint32_t rva, size_t length) {
        const uintptr_t start = (reinterpret_cast<uintptr_t>(base) + rva) & ~uintptr_t{0xfff};
        const uintptr_t end = reinterpret_cast<uintptr_t>(base) + rva + length;
        VirtualAlloc(reinterpret_cast<void*>(start), end - start, MEM_COMMIT, PAGE_READWRITE);
    }

    void SetGlobal(uint32_t rva, uintptr_t value) { std::memcpy(base + rva, &value, sizeof(value)); }
};

void Pump(int ticks) {
    for (int i = 0; i < ticks; ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(11));
        runtime::GameThreadTick();
    }
}

template <typename T>
T Read(uintptr_t address) {
    T value;
    std::memcpy(&value, reinterpret_cast<const void*>(address), sizeof(value));
    return value;
}

template <typename T>
void Write(uintptr_t address, T value) {
    std::memcpy(reinterpret_cast<void*>(address), &value, sizeof(value));
}

float FloatOf(uintptr_t node) { return Read<float>(node + cheats::kParamValue); }
uint8_t BoolOf(uintptr_t node) { return Read<uint8_t>(node + cheats::kParamBoolValue); }

} // namespace

int main() {
    _putenv_s("ASTROHYBRID_CHEAT_JUMP_HEIGHT", "2");
    _putenv_s("ASTROHYBRID_CHEAT_INFINITE_GLIDE", "1");
    _putenv_s("ASTROHYBRID_CHEAT_INFINITE_HEALTH", "1");
    _putenv_s("ASTROHYBRID_CHEAT_MOVEMENT_SPEED", "2");
    _putenv_s("ASTROHYBRID_CHEAT_COIN_MULTIPLIER", "10");
    _putenv_s("ASTROHYBRID_GAME_TITLE_ID", "PPSA21567");
    _putenv_s("ASTROHYBRID_GAME_VERSION", "01.019.000");

    FakeImage image;
    RealMemory heap(0x4000);
    const fake_game::TreeAddresses tree = fake_game::BuildGameTree(heap, heap.Base(), heap.End());

    // GameManager -> CoinCounter, which holds the balance and the pending coins.
    alignas(8) uint8_t manager[0x200] = {};
    alignas(8) int32_t counter[2] = {46, 0};
    const uintptr_t counter_address = reinterpret_cast<uintptr_t>(counter);
    std::memcpy(manager + 0x128, &counter_address, sizeof(counter_address));
    image.SetGlobal(cheats::kGameManagerRva, reinterpret_cast<uintptr_t>(manager));

    runtime::UseImageForTesting(reinterpret_cast<uintptr_t>(image.base));
    runtime::Initialize();

    // Title screen: the game has built no gameplay block yet; only the coin counter exists.
    Pump(3);
    Check(runtime::SupportedMask() == cheats::Bit(Cheat::CoinMultiplier), "before a level only the coin multiplier is available");
    Check(!runtime::Usable(Cheat::JumpHeight) && !runtime::Usable(Cheat::MovementSpeed) &&
              !runtime::Usable(Cheat::InfiniteGlide) && !runtime::Usable(Cheat::InfiniteHealth),
          "the gameplay cheats wait for their blocks");
    Check(runtime::MenuValue(Cheat::JumpHeight) == 0, "an unavailable cheat reads Off even though the launcher chose 2x");
    Check(runtime::CoinCounterFound(), "the coin counter is found");

    // The level loads: Hero and Hover are published first; Move/Speed/Jump also resolve via Hero.
    image.SetGlobal(cheats::kHeroRva, tree.hero);
    image.SetGlobal(cheats::kHoverRva, tree.hover);
    Pump(4);
    Check(runtime::SupportedMask() == (uint32_t{1} << cheats::kCheatCount) - 1u,
          "all five cheats resolve from Hero and Hover even before lazy Speed/Jump globals are cached");

    // A Move global that holds another group is rejected by its hash; the Hero child is used instead.
    image.SetGlobal(cheats::kHeroMoveRva, tree.hover);
    Pump(4);
    Check(runtime::Usable(Cheat::MovementSpeed) && Near(FloatOf(tree.speed_base), 16.0f),
          "a wrong-named Move root falls back to Hero.Move");
    Check(Near(FloatOf(tree.duration), 3600.0f), "the rejected root is never written as Move");

    // Publish the dedicated Hero Move, Speed and Jump globals as well.
    image.SetGlobal(cheats::kHeroMoveRva, tree.move);
    image.SetGlobal(cheats::kHeroSpeedRva, tree.speed);
    image.SetGlobal(cheats::kHeroJumpRva, tree.jump);
    Pump(4);
    Check(runtime::SupportedMask() == (uint32_t{1} << cheats::kCheatCount) - 1u, "all five cheats are available once the blocks exist");

    // The launcher's values apply at once: 2x speed, 2x jump height, glide, invincibility.
    Check(Near(FloatOf(tree.speed_base), 16.0f), "Movement Speed 2x doubles BaseSpeed");
    Check(Near(FloatOf(tree.speed_max), 20.0f), "Movement Speed 2x doubles MaxSpeed");
    Check(Near(FloatOf(tree.jump_min), 3.0f), "Jump Height 2x doubles HeightMin");
    Check(Near(FloatOf(tree.jump_max), 6.0f), "Jump Height 2x doubles HeightMax");
    Check(Near(FloatOf(tree.jump_max_speed_y), 14.0f * std::sqrt(2.0f)), "Jump Height 2x scales MaxSpeedY by sqrt(2)");
    Check(Near(FloatOf(tree.duration), 3600.0f), "Infinite Glide raises MaxDuration");
    Check(BoolOf(tree.continuous) == 1, "Infinite Glide sets Continuous");
    Check(BoolOf(tree.invincible) == 1, "Invincibility sets Invincible");
    Pump(12);
    Check(Near(FloatOf(tree.speed_base), 16.0f) && Near(FloatOf(tree.speed_max), 20.0f) &&
              Near(FloatOf(tree.jump_min), 3.0f) && Near(FloatOf(tree.jump_max), 6.0f) &&
              Near(FloatOf(tree.jump_max_speed_y), 14.0f * std::sqrt(2.0f)),
          "repeated ticks never multiply again");

    // Each multiplier step applies to the original value; Off restores it exactly.
    for (const auto& [value, scale] : {std::pair{15, 1.5f}, std::pair{20, 2.0f}, std::pair{30, 3.0f}, std::pair{40, 4.0f}, std::pair{60, 6.0f}, std::pair{100, 10.0f}}) {
        while (runtime::MenuValue(Cheat::JumpHeight) != value) runtime::Change(Cheat::JumpHeight, 0);
        const float speed_scale = value <= 40 ? scale : 4.0f;
        if (value <= 40) while (runtime::MenuValue(Cheat::MovementSpeed) != value) runtime::Change(Cheat::MovementSpeed, 0);
        Pump(3);
        Check(Near(FloatOf(tree.jump_min), 1.5f * scale) && Near(FloatOf(tree.jump_max), 3.0f * scale) &&
                  Near(FloatOf(tree.jump_max_speed_y), 14.0f * std::sqrt(scale)),
              "Jump Height scales the heights by the step and MaxSpeedY by its square root");
        Check(Near(FloatOf(tree.speed_base), 8.0f * speed_scale) && Near(FloatOf(tree.speed_max), 10.0f * speed_scale),
              "Movement Speed scales BaseSpeed and MaxSpeed by the step");
        Check(Near(FloatOf(tree.duration), 3600.0f) && BoolOf(tree.invincible) == 1,
              "Jump and speed steps leave glide and invincibility alone");
    }
    while (runtime::MenuValue(Cheat::JumpHeight) != 0) runtime::Change(Cheat::JumpHeight, 0);
    while (runtime::MenuValue(Cheat::MovementSpeed) != 0) runtime::Change(Cheat::MovementSpeed, 0);
    Pump(3);
    Check(Near(FloatOf(tree.jump_min), 1.5f) && Near(FloatOf(tree.jump_max), 3.0f) &&
              Near(FloatOf(tree.jump_max_speed_y), 14.0f) && Near(FloatOf(tree.speed_base), 8.0f) &&
              Near(FloatOf(tree.speed_max), 10.0f),
          "Off restores the original jump and speed values");
    runtime::Change(Cheat::JumpHeight, 0);
    runtime::Change(Cheat::MovementSpeed, 0);
    Pump(3);
    Check(Near(FloatOf(tree.jump_min), 1.5f * 1.5f) && Near(FloatOf(tree.speed_base), 8.0f * 1.5f),
          "the cycle starts again from the original values");
    runtime::ResetAll();
    Pump(2);
    while (runtime::MenuValue(Cheat::JumpHeight) != 20) runtime::Change(Cheat::JumpHeight, 0);
    while (runtime::MenuValue(Cheat::MovementSpeed) != 20) runtime::Change(Cheat::MovementSpeed, 0);
    while (runtime::MenuValue(Cheat::InfiniteGlide) != 1) runtime::Change(Cheat::InfiniteGlide, 0);
    while (runtime::MenuValue(Cheat::InfiniteHealth) != 1) runtime::Change(Cheat::InfiniteHealth, 0);
    Pump(3);

    // F10 changes are session-only and take effect on the next tick.
    runtime::Change(Cheat::JumpHeight, 1);
    Pump(2);
    Check(Near(FloatOf(tree.jump_min), 4.5f) && Near(FloatOf(tree.jump_max), 9.0f) &&
              Near(FloatOf(tree.jump_max_speed_y), 14.0f * std::sqrt(3.0f)),
          "an F10 change to 3x applies");
    runtime::ResetAll();
    Pump(2);
    Check(Near(FloatOf(tree.speed_base), 8.0f) && Near(FloatOf(tree.speed_max), 10.0f) &&
              Near(FloatOf(tree.jump_min), 1.5f) && Near(FloatOf(tree.jump_max), 3.0f) &&
              Near(FloatOf(tree.jump_max_speed_y), 14.0f),
          "ResetAll restores the floats");
    Check(Near(FloatOf(tree.duration), 1.5f) && BoolOf(tree.continuous) == 0 && BoolOf(tree.invincible) == 0,
          "ResetAll restores the glide and the bools");

    // The game writes a new baseline (a level reload); the next application scales that one.
    runtime::Change(Cheat::MovementSpeed, 1);
    Pump(2);
    Check(Near(FloatOf(tree.speed_base), 8.0f * 1.5f) && Near(FloatOf(tree.speed_max), 10.0f * 1.5f),
          "the first step is 1.5x");
    Write<float>(tree.speed_base + cheats::kParamValue, 10.0f);
    Pump(2);
    Check(Near(FloatOf(tree.speed_base), 15.0f), "a new baseline from the game is scaled, not overwritten");

    // The game reads a node through an override child: the write must land on that child.
    alignas(8) uint8_t overrides[0x200] = {};
    struct OverrideMemory {
        uint8_t* block;
        unsigned char* At(uintptr_t address) { return reinterpret_cast<unsigned char*>(address); }
    } override_memory{overrides};
    const uintptr_t group = reinterpret_cast<uintptr_t>(overrides);
    const uintptr_t child = group + 0x80;
    fake_game::MakeGroup(override_memory, {group, 0x77777777u, cheats::ParamKind::Group}, child, child);
    fake_game::MakeFloat(override_memory, {child, cheats::kBaseSpeedHash, cheats::ParamKind::Float, group, 0}, 5.0f);
    Write<uint64_t>(tree.speed + cheats::kParamOverrideGroup, group);
    Write<float>(tree.speed_base + cheats::kParamValue, 8.0f);
    runtime::Change(Cheat::MovementSpeed, 1);
    Pump(3);
    Check(Near(FloatOf(child), 5.0f * 2.0f), "the override child the game reads is the one scaled");
    Check(Near(FloatOf(tree.speed_base), 8.0f), "the shadowed node is left alone");
    runtime::ResetAll();
    Pump(2);
    Check(Near(FloatOf(child), 5.0f), "the override child is restored");
    Write<uint64_t>(tree.speed + cheats::kParamOverrideGroup, 0);

    // Coins: only a pickup is multiplied.
    for (int step = 0; step < 3; ++step) runtime::Change(Cheat::CoinMultiplier, 1);
    Pump(2);
    const int32_t total_before = Read<int32_t>(counter_address);
    Write<int32_t>(counter_address + 4, 1);
    Pump(2);
    Check(Read<int32_t>(counter_address + 4) == 10 && Read<int32_t>(counter_address) == total_before,
          "a one-coin pickup at 10x leaves ten pending coins and the balance alone");
    Write<int32_t>(counter_address + 4, 15);
    Pump(2);
    Check(Read<int32_t>(counter_address + 4) == 60, "a five-coin pickup adds forty-five");
    Write<int32_t>(counter_address, 2000);
    Write<int32_t>(counter_address + 4, 0);
    Pump(2);
    Check(Read<int32_t>(counter_address) == 2000 && Read<int32_t>(counter_address + 4) == 0, "a loaded save is left alone");
    Write<int32_t>(counter_address + 4, 4);
    Pump(2);
    const int32_t pending = Read<int32_t>(counter_address + 4);
    Check(pending == 40, "a four-coin pickup adds thirty-six");
    Write<int32_t>(counter_address, 2000 + pending);
    Write<int32_t>(counter_address + 4, 0);
    Pump(2);
    Check(Read<int32_t>(counter_address) == 2040 && Read<int32_t>(counter_address + 4) == 0, "banking pending coins is not a pickup");
    Write<int32_t>(counter_address + 4, 700);
    Pump(2);
    Check(Read<int32_t>(counter_address + 4) == 700, "a restored pending count is not a pickup");
    Write<int32_t>(counter_address + 4, 0);
    Pump(2);
    // The level unloads: Hero disappears and nothing is written to it any more.
    runtime::Change(Cheat::MovementSpeed, 0);
    Pump(2);
    image.SetGlobal(cheats::kHeroRva, 0);
    image.SetGlobal(cheats::kHeroMoveRva, 0);
    image.SetGlobal(cheats::kHeroSpeedRva, 0);
    image.SetGlobal(cheats::kHeroJumpRva, 0);
    Write<float>(tree.jump_min + cheats::kParamValue, 123.0f);
    Pump(4);
    Check(!runtime::Usable(Cheat::JumpHeight) && !runtime::Usable(Cheat::MovementSpeed) &&
              !runtime::Usable(Cheat::InfiniteHealth),
          "the Hero cheats become unavailable");
    Check(runtime::Usable(Cheat::InfiniteGlide), "the Hover cheat stays available");
    Check(Near(FloatOf(tree.jump_min), 123.0f), "a block that is gone is never written");
    image.SetGlobal(cheats::kHeroRva, tree.hero);
    image.SetGlobal(cheats::kHeroMoveRva, tree.move);
    image.SetGlobal(cheats::kHeroSpeedRva, tree.speed);
    image.SetGlobal(cheats::kHeroJumpRva, tree.jump);
    Pump(3);
    Check(runtime::Usable(Cheat::JumpHeight) && runtime::Usable(Cheat::MovementSpeed),
          "blocks that come back are resolved again");

    // Shutdown restores on the next tick.
    runtime::Shutdown();
    Pump(2);
    Check(runtime::Stopped(), "shutdown stops the runtime");
    Check(Near(FloatOf(tree.duration), 1.5f) && BoolOf(tree.invincible) == 0, "shutdown restored the values");
    Pump(2);
    Check(runtime::SupportedMask() == 0, "a stopped runtime stays Off");

    runtime::UseImageForTesting(0);
    if (g_failures != 0) {
        std::printf("%d runtime test(s) failed\n", g_failures);
        return 1;
    }
    std::printf("Runtime tests passed\n");
    return 0;
}
