// A parameter tree laid out like the game's: group nodes with a child list, 0x40-byte float nodes
// whose limits live where a group keeps its list, and 0x28-byte bool nodes. `Mem` only has to
// give a writable pointer for an address.
#pragma once

#include "hybrid/cheats/astro_cheats.h"
#include "hybrid/cheats/astro_param_tree.h"

#include <cstdint>
#include <cstring>

namespace fake_game {

using namespace astro::cheats;

template <typename T, typename Mem>
void Put(Mem& mem, uintptr_t address, T value) {
    std::memcpy(mem.At(address), &value, sizeof(value));
}

struct NodeSpec {
    uintptr_t address;
    uint32_t hash;
    ParamKind kind;
    uintptr_t parent = 0;
    uintptr_t next = 0;
};

inline constexpr uintptr_t kBoolNodeSize = 0x28;

template <typename Mem>
void PutHeader(Mem& mem, const NodeSpec& node) {
    Put<uint64_t>(mem, node.address, 0x8ce5068u);
    Put<uint64_t>(mem, node.address + kParamParent, node.parent);
    Put<uint64_t>(mem, node.address + kParamNext, node.next);
    Put<uint32_t>(mem, node.address + kParamId, node.hash ^ 0x5a5a5a5au);
    Put<uint32_t>(mem, node.address + kParamHash, node.hash);
    Put<uint8_t>(mem, node.address + kParamKind, static_cast<uint8_t>(node.kind));
}

template <typename Mem>
void MakeGroup(Mem& mem, const NodeSpec& node, uintptr_t first, uintptr_t last, uintptr_t overrides = 0) {
    PutHeader(mem, node);
    Put<uint64_t>(mem, node.address + kParamOverrideGroup, overrides);
    Put<uint64_t>(mem, node.address + kParamFirstChild, first);
    Put<uint64_t>(mem, node.address + kParamLastChild, last);
}

// The value, limits and step fill +0x28..+0x3f; the bytes at +0x30 are not a pointer.
template <typename Mem>
void MakeFloat(Mem& mem, const NodeSpec& node, float value) {
    PutHeader(mem, node);
    Put<float>(mem, node.address + kParamValue, value);
    Put<float>(mem, node.address + 0x2c, 0.0f);
    Put<float>(mem, node.address + 0x30, 100.0f);
    Put<float>(mem, node.address + 0x34, value);
    Put<float>(mem, node.address + 0x38, 0.01f);
}

template <typename Mem>
void MakeBool(Mem& mem, const NodeSpec& node, bool value) {
    PutHeader(mem, node);
    Put<uint8_t>(mem, node.address + kParamBoolValue, value ? 1 : 0);
}

struct TreeAddresses {
    uintptr_t hero = 0, move = 0, speed = 0, speed_base = 0, speed_max = 0;
    uintptr_t jump = 0, jump_min = 0, jump_max = 0, jump_max_speed_y = 0;
    uintptr_t hover = 0, continuous = 0, duration = 0;
    uintptr_t debug = 0, invincible = 0;
};

// Hero{Move{Speed{BaseSpeed, MaxSpeed}}, Jump{HeightMin, HeightMax, MaxSpeedY}, Debug{Invincible}}
// and Hover{Continuous, MaxDuration}. The Continuous bool node ends exactly at `end`.
template <typename Mem>
TreeAddresses BuildGameTree(Mem& mem, uintptr_t base, uintptr_t end) {
    TreeAddresses t;
    t.hero = base + 0x100;
    t.move = base + 0x180;
    t.speed = base + 0x200;
    t.speed_base = base + 0x280;
    t.speed_max = base + 0x300;
    t.jump = base + 0x380;
    t.jump_min = base + 0x400;
    t.jump_max = base + 0x480;
    t.jump_max_speed_y = base + 0x500;
    t.debug = base + 0x580;
    t.invincible = base + 0x600;

    MakeGroup(mem, {t.hero, kHeroHash, ParamKind::Group}, t.move, t.debug);
    MakeGroup(mem, {t.move, kMoveHash, ParamKind::Group, t.hero, t.jump}, t.speed, t.speed);
    MakeGroup(mem, {t.speed, kSpeedHash, ParamKind::Group, t.move, 0}, t.speed_base, t.speed_max);
    MakeFloat(mem, {t.speed_base, kBaseSpeedHash, ParamKind::Float, t.speed, t.speed_max}, 8.0f);
    MakeFloat(mem, {t.speed_max, kMaxSpeedHash, ParamKind::Float, t.speed, 0}, 10.0f);

    MakeGroup(mem, {t.jump, kJumpHash, ParamKind::Group, t.hero, t.debug}, t.jump_min, t.jump_max_speed_y);
    MakeFloat(mem, {t.jump_min, kHeightMinHash, ParamKind::Float, t.jump, t.jump_max}, 1.5f);
    MakeFloat(mem, {t.jump_max, kHeightMaxHash, ParamKind::Float, t.jump, t.jump_max_speed_y}, 3.0f);
    MakeFloat(mem, {t.jump_max_speed_y, kMaxSpeedYHash, ParamKind::Float, t.jump, 0}, 14.0f);

    MakeGroup(mem, {t.debug, kDebugHash, ParamKind::Group, t.hero, 0}, t.invincible, t.invincible);
    MakeBool(mem, {t.invincible, kInvincibleHash, ParamKind::Bool, t.debug, 0}, false);

    t.hover = base + 0x700;
    t.duration = base + 0x780;
    t.continuous = end - kBoolNodeSize;
    MakeGroup(mem, {t.hover, kHoverHash, ParamKind::Group}, t.continuous, t.duration);
    MakeBool(mem, {t.continuous, kContinuousHash, ParamKind::Bool, t.hover, t.duration}, false);
    MakeFloat(mem, {t.duration, kMaxDurationHash, ParamKind::Float, t.hover, 0}, 1.5f);
    return t;
}

} // namespace fake_game
