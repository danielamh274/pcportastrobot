#include "hybrid/cheats/astro_cheat_menu_logic.h"
#include "hybrid/cheats/astro_cheats.h"
#include "hybrid/cheats/astro_param_tree.h"
#include "fake_game.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <initializer_list>
#include <string>
#include <tuple>
#include <type_traits>
#include <vector>

using namespace astro::cheats;
namespace menu = astro::cheats::menu;

namespace {

int g_failures = 0;

void Check(bool condition, const char* name) {
    if (!condition) {
        std::fprintf(stderr, "FAIL: %s\n", name);
        ++g_failures;
    }
}

template <typename T>
void Same(T expected, T actual, const char* name) {
    if (expected != actual) {
        if constexpr (std::is_arithmetic_v<T>) {
            std::fprintf(stderr, "FAIL: %s (expected %lld, got %lld)\n", name,
                         static_cast<long long>(expected), static_cast<long long>(actual));
        } else {
            std::fprintf(stderr, "FAIL: %s (text mismatch)\n", name);
        }
        ++g_failures;
    }
}

void TestRegistry() {
    Check(std::size(kCheats) == kCheatCount, "registry count");
    Check(CheatsInOrder(), "registry order");
    Check(Info(Cheat::JumpHeight).cheat == Cheat::JumpHeight, "jump lookup");
    Check(Info(Cheat::CoinMultiplier).cheat == Cheat::CoinMultiplier, "coin lookup");
    for (const CheatInfo& info : kCheats) {
        Check(info.choices.size() >= 2, "at least Off and one value");
        Same(0, info.choices[0].value, "first choice Off");
        Same(std::string_view("0"), std::string_view(info.choices[0].saved), "Off saved");
        Same(std::string_view("Off"), std::string_view(info.choices[0].label), "Off label");
        Check(std::string_view(info.environment).starts_with("ASTROHYBRID_CHEAT_"), "env name");
        Check(std::string_view(info.key).size() > 0, "key");
        Check(std::string_view(info.label).size() > 0, "label");
        Check(std::string_view(info.help).size() > 0, "help");
        Same(0, OffValue(info.cheat), "default Off");
        Check(IsOff(info.cheat, 0), "IsOff");
        Check(!IsListed(info.cheat, 12345), "invalid not listed");
        Same(0, Listed(info.cheat, 12345), "invalid listed as Off");
        Same(0, ValueFromSaved(info.cheat, "12345"), "invalid saved as Off");
        Same(info.choices[0].value, NextValue(info.cheat, info.choices[info.choices.size() - 1].value, 0),
             "next wraps");
        for (size_t i = 0; i < info.choices.size(); ++i) {
            Same(static_cast<int>(i), ChoiceIndex(info.cheat, info.choices[i].value), "choice index");
            Same(info.choices[i].value, Listed(info.cheat, info.choices[i].value), "listed value");
            Same(std::string_view(info.choices[i].label),
                 std::string_view(Label(info.cheat, info.choices[i].value)), "label text");
            Same(std::string_view(info.choices[i].saved),
                 std::string_view(SavedText(info.cheat, info.choices[i].value)), "saved text");
        }
    }
    Same(std::string_view("Invincibility"), std::string_view(Info(Cheat::InfiniteHealth).label), "Invincibility label");
    Same(std::string_view("cheatInfiniteHealth"), std::string_view(Info(Cheat::InfiniteHealth).key), "Invincibility key preserved");
    Same(std::string_view("ASTROHYBRID_CHEAT_INFINITE_HEALTH"), std::string_view(Info(Cheat::InfiniteHealth).environment),
         "Invincibility env preserved");
    Check(CheatAtRow(0) == Cheat::InfiniteHealth && CheatAtRow(1) == Cheat::InfiniteGlide &&
              CheatAtRow(2) == Cheat::JumpHeight && CheatAtRow(3) == Cheat::MovementSpeed &&
              CheatAtRow(4) == Cheat::CoinMultiplier,
          "display order: Invincibility, Infinite Glide, Jump Height, Movement Speed, Coin Multiplier");
    Same(1, ValueFromSaved(Cheat::InfiniteGlide, "1"), "glide saved on");
    Same(1, ValueFromSaved(Cheat::InfiniteGlide, "true"), "glide saved true");
    Same(0, ValueFromSaved(Cheat::InfiniteGlide, "yes?"), "glide saved invalid");
    Same(15, ValueFromSaved(Cheat::JumpHeight, "1.5"), "jump saved 1.5");
    Same(20, ValueFromSaved(Cheat::MovementSpeed, "2"), "speed saved 2");
}

void TestJumpChoices() {
    const std::array<int, 7> expected = {0, 15, 20, 30, 40, 60, 100};
    const auto choices = Info(Cheat::JumpHeight).choices;
    Same(expected.size(), choices.size(), "jump has seven choices");
    for (size_t i = 0; i < expected.size() && i < choices.size(); ++i) Same(expected[i], choices[i].value, "jump choice value");
    Same(std::string_view("6"), std::string_view(SavedText(Cheat::JumpHeight, 60)), "jump 6x saved text");
    Same(std::string_view("10x"), std::string_view(Label(Cheat::JumpHeight, 100)), "jump 10x label");
    Same(100, ValueFromSaved(Cheat::JumpHeight, "10"), "jump 10 loads as 10x");
    Same(0, Listed(Cheat::JumpHeight, 50), "an unlisted jump value is Off");
    Same(5, static_cast<int>(Info(Cheat::MovementSpeed).choices.size()), "speed keeps five choices");
    Session session;
    Same(60, session.Change(Cheat::JumpHeight, 40, 1), "right from 4x is 6x");
    Same(100, session.Change(Cheat::JumpHeight, 40, 1), "right from 6x is 10x");
    Same(100, session.Change(Cheat::JumpHeight, 40, 1), "right stops at 10x");
    Same(0, session.Change(Cheat::JumpHeight, 40, 0), "confirm wraps 10x to Off");
}

void TestSession() {
    Session session;
    Same(20, session.Effective(Cheat::JumpHeight, 20), "session follows saved");
    Check(!session.Overridden(Cheat::JumpHeight), "not overridden");
    Same(30, session.Change(Cheat::JumpHeight, 20, 1), "change to 3x");
    Same(30, session.Effective(Cheat::JumpHeight, 20), "effective override");
    Check(session.Overridden(Cheat::JumpHeight), "overridden");
    Same(20, session.Change(Cheat::JumpHeight, 20, -1), "change back");
    Check(!session.Overridden(Cheat::JumpHeight), "follows saved again");
    Same(1, session.Change(Cheat::InfiniteGlide, 0, 0), "toggle on");
    session.Reset();
    Same(0, session.Effective(Cheat::InfiniteGlide, 0), "reset follows saved");
    Check(!session.Overridden(Cheat::InfiniteGlide), "reset clears override");
    session.Set(Cheat::CoinMultiplier, 10, 50);
    Same(50, session.Effective(Cheat::CoinMultiplier, 10), "explicit session value");
}

void TestGating() {
    const uint32_t supported = Bit(Cheat::JumpHeight) | Bit(Cheat::MovementSpeed);
    Same(20, GatedValue(Cheat::JumpHeight, 20, false, supported), "gated supported");
    Same(0, GatedValue(Cheat::JumpHeight, 20, false, 0), "gated unsupported");
    Same(0, GatedValue(Cheat::JumpHeight, 20, true, supported), "gated online");
    Same(40, GatedValue(Cheat::MovementSpeed, 40, false, supported), "gated speed");
    Same(0, GatedValue(Cheat::CoinMultiplier, 10, false, supported), "gated coin unsupported");
}

void TestMath() {
    Same(15, static_cast<int>(std::lround(SpeedMultiplier(15) * 10.0f)), "speed 1.5x");
    Same(40, static_cast<int>(std::lround(SpeedMultiplier(40) * 10.0f)), "speed 4x");
    Check(std::fabs(JumpVelocityScale(20) - 1.41421356f) < 0.0001f, "jump velocity sqrt(2)");
    Check(std::fabs(JumpVelocityScale(40) - 2.0f) < 0.0001f, "jump velocity sqrt(4)");
    Check(std::fabs(JumpVelocityScale(60) - std::sqrt(6.0f)) < 0.0001f, "jump velocity sqrt(6)");
    Check(std::fabs(JumpVelocityScale(100) - std::sqrt(10.0f)) < 0.0001f, "jump velocity sqrt(10)");
    Same(60, ScaleSpeed(10.0f, 60), "scale jump 6x");
    Same(100, ScaleSpeed(10.0f, 100), "scale jump 10x");
    Same(20, ScaleSpeed(10.0f, 20), "scale speed 2x");
    Same(15, ScaleSpeed(10.0f, 15), "scale speed 1.5x");
    Same(10, ScaleSpeed(10.0f, 0), "scale speed Off restores");
}

void TestCoins() {
    Check(IsCoinPickup(46, 0, 46, 1), "a pickup raises temp");
    Check(IsCoinPickup(46, 3, 46, 8), "several coins in one poll");
    Check(!IsCoinPickup(46, 5, 51, 0), "banking moves temp into total");
    Check(!IsCoinPickup(46, 5, 46, 5), "nothing changed");
    Check(!IsCoinPickup(46, 5, 46, 4), "temp lost on death");
    Check(!IsCoinPickup(46, 0, 2046, 0), "a save load changes the balance");
    Check(!IsCoinPickup(46, 0, 46, 500), "a large temp jump is a restore");
    Check(!IsCoinPickup(46, 0, 47, 1), "total and temp both rising is not a pickup");
    Same(9, ExtraPendingCoins(100, 0, 1, 10), "10x adds nine");
    Same(1, ExtraPendingCoins(100, 0, 1, 2), "2x adds one");
    Same(495, ExtraPendingCoins(0, 5, 5, 100), "100x of a five-coin pickup");
    Same(0, ExtraPendingCoins(100, 0, 1, 1), "Off adds nothing");
    Same(0, ExtraPendingCoins(100, 0, 0, 10), "no pickup adds nothing");
    Same(0, ExtraPendingCoins(100, 0, -3, 10), "negative delta adds nothing");
    Same(4, ExtraPendingCoins(99990, 5, 5, 10), "the game's cap bounds total plus temp");
    Same(0, ExtraPendingCoins(99999, 0, 1, 10), "a full balance adds nothing");
    Same(0, ExtraPendingCoins(99990, 9, 1, 10), "no room left");
}

void TestBuilds() {
    Same((uint32_t{1} << kCheatCount) - 1u, SupportedForBuild("PPSA21567", "01.019.000"), "01.019 supported");
    Same(0u, SupportedForBuild("PPSA21564", "01.007.000"), "01.007 unavailable");
    Same(0u, SupportedForBuild("UNKNOWN", "01.019.000"), "unknown title");
    Same(0u, SupportedForBuild("PPSA21567", "01.007.000"), "wrong version");
    Same(0u, SupportedForBuild("PPSA21567", "01.01"), "short version");
}

void TestHashes() {
    Same(0x9b67a879u, ParamHash("Hero"), "hash Hero");
    Same(0x7f2c2a34u, ParamHash("Move"), "hash Move");
    Same(0x190485cdu, ParamHash("Hover"), "hash Hover");
    Same(0x7d73d539u, ParamHash("MaxDuration"), "hash MaxDuration");
    Same(0xdec1224cu, ParamHash("Invincible"), "hash Invincible");
    Same(0x2c55eb42u, ParamHash("Continuous"), "hash Continuous");
    Same(kSpeedHash, ParamHash("Speed"), "constant Speed");
    Same(kBaseSpeedHash, ParamHash("BaseSpeed"), "constant BaseSpeed");
    Same(kMaxSpeedHash, ParamHash("MaxSpeed"), "constant MaxSpeed");
    Same(kJumpHash, ParamHash("Jump"), "constant Jump");
    Same(kHeightMinHash, ParamHash("HeightMin"), "constant HeightMin");
    Same(kHeightMaxHash, ParamHash("HeightMax"), "constant HeightMax");
    Same(kMaxSpeedYHash, ParamHash("MaxSpeedY"), "constant MaxSpeedY");
    Same(kHoverHash, ParamHash("Hover"), "constant Hover");
    Same(kHeroHash, ParamHash("Hero"), "constant Hero");
    Same(0x811c9dc5u, ParamHash(""), "FNV-1a offset basis");
    Same(0xe40c292cu, ParamHash("a"), "FNV-1a reference value");
}

// A readable region that ends exactly where the last node ends, like a heap block.
struct FakeMemory {
    std::vector<unsigned char> bytes;
    uintptr_t base = 0x100000;

    explicit FakeMemory(size_t size = 0x20000) : bytes(size) {}

    unsigned char* At(uintptr_t address) { return bytes.data() + (address - base); }
    uintptr_t End() const { return base + bytes.size(); }

    bool Contains(uintptr_t address, size_t size) const {
        return address >= base && address - base <= bytes.size() && size <= bytes.size() - (address - base);
    }
};

bool FakeReadable(void* user, uintptr_t address, size_t size) {
    return static_cast<FakeMemory*>(user)->Contains(address, size);
}

bool FakeRead(void* user, uintptr_t address, void* destination, size_t size) {
    auto* fake = static_cast<FakeMemory*>(user);
    if (!fake->Contains(address, size)) return false;
    std::memcpy(destination, fake->At(address), size);
    return true;
}

bool FakeWrite(void* user, uintptr_t address, const void* source, size_t size) {
    auto* fake = static_cast<FakeMemory*>(user);
    if (!fake->Contains(address, size)) return false;
    std::memcpy(fake->At(address), source, size);
    return true;
}

ParamMemory FakeView(FakeMemory& fake) {
    return ParamMemory{&fake, FakeReadable, FakeReadable, FakeRead, FakeWrite};
}

using fake_game::BuildGameTree;
using fake_game::MakeBool;
using fake_game::MakeFloat;
using fake_game::MakeGroup;
using fake_game::NodeSpec;
using fake_game::Put;
using fake_game::TreeAddresses;

constexpr uintptr_t kBoolSlot = fake_game::kBoolNodeSize;

struct GameTree : TreeAddresses {
    FakeMemory fake{0x4000};

    GameTree() { static_cast<TreeAddresses&>(*this) = BuildGameTree(fake, fake.base, fake.End()); }
};
void TestParamTree() {
    GameTree tree;
    const ParamMemory memory = FakeView(tree.fake);
    ParamWalk walk{memory};
    uintptr_t found = 0;

    ParamHeader header;
    Check(ReadParamHeader(memory, tree.speed, &header), "read a group header");
    Check(IsGroup(header), "a group is a group");
    Same(tree.speed_base, header.first, "group first child");
    Same(tree.speed_max, header.last, "group last child");
    Check(ReadParamHeader(memory, tree.speed_base, &header), "a float node header reads although +0x30 is not a pointer");
    Check(!IsGroup(header), "a float node is not a group");
    Check(ReadParamHeader(memory, tree.continuous, &header), "a bool node at the edge of readable memory reads");
    Same(static_cast<uint8_t>(ParamKind::Bool), header.kind, "bool node kind");

    Check(walk.Find(tree.speed, kBaseSpeedHash, &found), "find BaseSpeed past no leaf data");
    Same(tree.speed_base, found, "BaseSpeed node");
    walk.visits = 0;
    Check(walk.Find(tree.speed, kMaxSpeedHash, &found), "find MaxSpeed behind a float leaf");
    Same(tree.speed_max, found, "MaxSpeed node");
    walk.visits = 0;
    Check(walk.Find(tree.jump, kHeightMinHash, &found), "find HeightMin");
    Same(tree.jump_min, found, "HeightMin node");
    walk.visits = 0;
    Check(walk.Find(tree.jump, kHeightMaxHash, &found), "find HeightMax behind a float leaf");
    Same(tree.jump_max, found, "HeightMax node");
    walk.visits = 0;
    Check(walk.Find(tree.jump, kMaxSpeedYHash, &found), "find MaxSpeedY, the third child");
    Same(tree.jump_max_speed_y, found, "MaxSpeedY node");
    walk.visits = 0;
    Check(walk.Find(tree.hover, kContinuousHash, &found), "find Continuous, the 0x28-byte bool node");
    Same(tree.continuous, found, "Continuous node");
    walk.visits = 0;
    Check(walk.Find(tree.hover, kMaxDurationHash, &found), "find MaxDuration behind the bool node");
    Same(tree.duration, found, "MaxDuration node");
    walk.visits = 0;
    Check(walk.FindChild(tree.hero, kDebugHash, kInvincibleHash, &found), "find Hero.Debug.Invincible");
    Same(tree.invincible, found, "Invincible node");
    walk.visits = 0;
    Check(!walk.Find(tree.speed, kInvincibleHash, &found), "a missing name is not found");
    walk.visits = 0;
    Check(!walk.FindChild(tree.hero, kHoverHash, kMaxDurationHash, &found), "Hover is not under Hero");

    float value = 0.0f;
    Check(ReadParamFloat(memory, tree.duration, &value) && std::fabs(value - 1.5f) < 0.0001f, "read a float");
    Check(WriteParamFloat(memory, tree.duration, 3600.0f), "write a float");
    Check(ReadParamFloat(memory, tree.duration, &value) && value == 3600.0f, "the float reads back");
    int32_t flag = 7;
    Check(ReadParamBool(memory, tree.continuous, &flag) && flag == 0, "read a bool");
    Check(WriteParamBool(memory, tree.continuous, 1), "write a bool");
    Check(ReadParamBool(memory, tree.continuous, &flag) && flag == 1, "the bool reads back");
    Check(!WriteParamBool(memory, tree.continuous, 2), "a bool never takes another value");
    Put<uint8_t>(tree.fake, tree.continuous + kParamBoolValue, 9);
    Check(!ReadParamBool(memory, tree.continuous, &flag), "a bool byte other than 0 or 1 is rejected");

    GameTree broken;
    const ParamMemory broken_memory = FakeView(broken.fake);
    Put<uint64_t>(broken.fake, broken.speed + kParamFirstChild, broken.fake.base + 0x3fff0);
    ParamWalk broken_walk{broken_memory};
    Check(!broken_walk.Find(broken.speed, kBaseSpeedHash, &found), "an unreadable first child is rejected");
    Put<uint64_t>(broken.fake, broken.speed + kParamFirstChild, broken.speed_base + 1);
    broken_walk.visits = 0;
    Check(!broken_walk.Find(broken.speed, kBaseSpeedHash, &found), "a misaligned child is rejected");
    Put<uint64_t>(broken.fake, broken.speed + kParamFirstChild, broken.speed_base);
    Put<uint64_t>(broken.fake, broken.speed_base + kParamParent, broken.hover);
    broken_walk.visits = 0;
    Check(!broken_walk.Find(broken.speed, kMaxSpeedHash, &found), "a child that names another parent is rejected");
    Put<uint64_t>(broken.fake, broken.speed_base + kParamParent, broken.speed);
    Put<uint64_t>(broken.fake, broken.speed_base + kParamNext, broken.speed_base);
    broken_walk.visits = 0;
    Check(!broken_walk.Find(broken.speed, kInvincibleHash, &found), "a sibling cycle ends");
    Put<uint64_t>(broken.fake, broken.speed_base + kParamNext, broken.speed_max);
    Put<uint64_t>(broken.fake, broken.speed_max + kParamNext, broken.speed_base);
    broken_walk.visits = 0;
    Check(!broken_walk.Find(broken.speed, kInvincibleHash, &found), "a longer sibling cycle ends at the visit cap");
    Check(!ReadParamHeader(broken_memory, broken.speed + 4, &header), "a misaligned node is rejected");
    Check(!ReadParamHeader(broken_memory, 0, &header), "a null node is rejected");
}

void PutU8(FakeMemory& fake, uintptr_t address, uint8_t value) {
    Put<uint8_t>(fake, address, value);
}

void MakeOverrideNode(FakeMemory& fake, uintptr_t address, uintptr_t parent, uint32_t id, uint8_t kind, uint8_t flags,
                      uintptr_t next = 0) {
    Put<uint64_t>(fake, address + kParamParent, parent);
    Put<uint64_t>(fake, address + kParamNext, next);
    Put<uint32_t>(fake, address + kParamId, id);
    PutU8(fake, address + kParamKind, kind);
    PutU8(fake, address + kParamFlags, flags);
}

void TestEffectiveNode() {
    FakeMemory fake;
    const ParamMemory memory = FakeView(fake);
    const uintptr_t parent = fake.base + 0x1000;
    const uintptr_t node = fake.base + 0x1100;
    const uintptr_t group = fake.base + 0x2000;
    const uintptr_t other = fake.base + 0x2100;
    const uintptr_t override_node = fake.base + 0x2200;

    MakeOverrideNode(fake, node, parent, 7, 2, 0);
    MakeOverrideNode(fake, parent, 0, 1, 1, 0);
    Put<uint64_t>(fake, parent + kParamOverrideGroup, group);
    Put<uint64_t>(fake, group + kParamFirstChild, other);
    MakeOverrideNode(fake, other, group, 9, 2, 0, override_node);
    MakeOverrideNode(fake, override_node, group, 7, 2, 0);
    Same(override_node, EffectiveParamNode(memory, node), "override child with the same id and kind");

    PutU8(fake, node + kParamFlags, kParamPinned);
    Same(node, EffectiveParamNode(memory, node), "pinned node reads itself");
    PutU8(fake, node + kParamFlags, 0);

    PutU8(fake, override_node + kParamKind, 3);
    Same(node, EffectiveParamNode(memory, node), "kind mismatch keeps the node");
    PutU8(fake, override_node + kParamKind, 2);

    Put<uint32_t>(fake, override_node + kParamId, 8);
    Same(node, EffectiveParamNode(memory, node), "no matching id keeps the node");
    Put<uint32_t>(fake, override_node + kParamId, 7);

    PutU8(fake, parent + kParamKind, 0);
    Same(node, EffectiveParamNode(memory, node), "plain parent keeps the node");
    PutU8(fake, parent + kParamKind, 1);

    Put<uint64_t>(fake, parent + kParamOverrideGroup, 0);
    Same(node, EffectiveParamNode(memory, node), "no override group keeps the node");
    Put<uint64_t>(fake, parent + kParamOverrideGroup, group);

    Put<uint64_t>(fake, other + kParamNext, fake.base + 0x1fff8);
    Same(uintptr_t{0}, EffectiveParamNode(memory, node), "unreadable sibling rejected");
    Put<uint64_t>(fake, other + kParamNext, other);
    Put<uint32_t>(fake, other + kParamId, 9);
    Same(node, EffectiveParamNode(memory, node), "sibling cycle terminates");

    Same(uintptr_t{0}, EffectiveParamNode(memory, node + 1), "misaligned node rejected");
    Same(uintptr_t{0}, EffectiveParamNode(memory, fake.base + 0x40000), "unreadable node rejected");
}

// The slot lifecycle the runtime relies on, on the fake game tree: capture, scale, restore, and a
// value the game changed in the meantime.
void TestApplyAndRestore() {
    GameTree tree;
    const ParamMemory memory = FakeView(tree.fake);
    float original = 0.0f;
    Check(ReadParamFloat(memory, tree.jump_min, &original), "capture the original");
    const float scaled = original * SpeedMultiplier(40);
    Check(WriteParamFloat(memory, tree.jump_min, scaled), "apply 4x jump height");
    float readback = 0.0f;
    Check(ReadParamFloat(memory, tree.jump_min, &readback) && std::fabs(readback - original * 4.0f) < 0.0001f,
          "readback is four times the height");
    Check(WriteParamFloat(memory, tree.jump_min, original), "restore");
    Check(ReadParamFloat(memory, tree.jump_min, &readback) && readback == original, "restored value");

    int32_t flag = -1;
    Check(WriteParamBool(memory, tree.invincible, 1) && ReadParamBool(memory, tree.invincible, &flag) && flag == 1,
          "Invincible on");
    Check(WriteParamBool(memory, tree.invincible, 0) && ReadParamBool(memory, tree.invincible, &flag) && flag == 0,
          "Invincible restored");
    Check(WriteParamBool(memory, tree.continuous, 1) && ReadParamBool(memory, tree.continuous, &flag) && flag == 1,
          "Continuous on at the edge of memory");
}

// Availability is decided from what the tree resolves to; the five cheats each need their own
// nodes, and a half-built tree enables only what it can prove.
uint32_t Resolve(const ParamMemory& memory, uintptr_t speed, uintptr_t jump, uintptr_t hover, uintptr_t hero) {
    uint32_t mask = 0;
    uintptr_t a_node = 0, b_node = 0;
    ParamWalk a{memory}, b{memory}, c{memory}, d{memory}, e{memory}, f{memory};
    if (speed != 0 && a.Find(speed, kBaseSpeedHash, &a_node) && b.Find(speed, kMaxSpeedHash, &b_node)) {
        mask |= Bit(Cheat::MovementSpeed);
    }
    if (jump != 0 && c.Find(jump, kHeightMinHash, &a_node) && d.Find(jump, kHeightMaxHash, &b_node)) {
        mask |= Bit(Cheat::JumpHeight);
    }
    if (hover != 0 && e.Find(hover, kMaxDurationHash, &a_node)) mask |= Bit(Cheat::InfiniteGlide);
    if (hero != 0 && f.FindChild(hero, kDebugHash, kInvincibleHash, &a_node)) mask |= Bit(Cheat::InfiniteHealth);
    return mask;
}

void TestAvailability() {
    GameTree tree;
    const ParamMemory memory = FakeView(tree.fake);
    Same(Bit(Cheat::JumpHeight) | Bit(Cheat::MovementSpeed) | Bit(Cheat::InfiniteGlide) | Bit(Cheat::InfiniteHealth),
         Resolve(memory, tree.speed, tree.jump, tree.hover, tree.hero), "the four tree cheats resolve on the full tree");
    Same(Bit(Cheat::InfiniteGlide) | Bit(Cheat::InfiniteHealth), Resolve(memory, 0, 0, tree.hover, tree.hero),
         "before Speed and Jump exist only the others are available");
    Same(Bit(Cheat::JumpHeight) | Bit(Cheat::MovementSpeed), Resolve(memory, tree.speed, tree.jump, 0, 0),
         "Hover and Hero not built yet");
    Same(uint32_t{0}, Resolve(memory, 0, 0, 0, 0), "nothing built");
    Put<uint32_t>(tree.fake, tree.hover + kParamHash, 0x12345678u);
    ParamHeader header;
    Check(ReadParamHeader(memory, tree.hover, &header) && header.hash != kHoverHash,
          "a root whose hash is not Hover's is told apart");
}

void TestAtomicParam() {
    alignas(8) unsigned char storage[0x80] = {};
    ParamMemory memory{nullptr,
                       [](void*, uintptr_t, size_t) { return true; },
                       [](void*, uintptr_t, size_t) { return true; },
                       [](void*, uintptr_t address, void* destination, size_t size) {
                           std::memcpy(destination, reinterpret_cast<const void*>(address), size);
                           return true;
                       },
                       [](void*, uintptr_t address, const void* source, size_t size) {
                           std::memcpy(reinterpret_cast<void*>(address), source, size);
                           return true;
                       }};
    const uintptr_t address = reinterpret_cast<uintptr_t>(storage);
    Check(WriteParamFloat(memory, address, 1.25f), "aligned float write");
    float value = 0.0f;
    Check(ReadParamFloat(memory, address, &value) && std::fabs(value - 1.25f) < 0.0001f, "aligned float read");
    Check(!WriteParamFloat(memory, address + 1, 2.0f), "unaligned float write rejected");
    Check(WriteParamBool(memory, address, 1), "bool write");
    int32_t flag = 0;
    Check(ReadParamBool(memory, address, &flag) && flag == 1, "bool read");
    Check(storage[kParamBoolValue] == 1, "the bool lives at +0x26");
}

void TestImageBytes() {
    const ImageBytes& store = kImageChecks[0];
    uint8_t code[7] = {store.bytes[0], store.bytes[1], store.bytes[2]};
    const int32_t displacement = static_cast<int32_t>(store.global_rva - (store.rva + 7));
    std::memcpy(code + 3, &displacement, sizeof(displacement));
    Check(ImageBytesMatch(store, code, sizeof(code)), "global store matches its target");
    code[3] ^= 1;
    Check(!ImageBytesMatch(store, code, sizeof(code)), "global store with another target rejected");
    code[3] ^= 1;
    code[0] ^= 1;
    Check(!ImageBytesMatch(store, code, sizeof(code)), "other opcode rejected");
    Check(!ImageBytesMatch(store, code, 6), "short read rejected");
    Check(!ImageBytesMatch(store, nullptr, 7), "null code rejected");
    for (const ImageBytes& check : kImageChecks) {
        Check(check.global_rva == 0 || check.bytes.size() == 3, "global checks are 7-byte RIP forms");
        Check(check.global_rva == 0 || check.global_rva < kImageSize, "global inside the image");
        Check(check.rva < kImageSize, "check inside the image");
        Check(check.bytes.size() <= 96, "check fits the runtime read buffer");
    }
}

void TestMenuList() {
    Same(kCheatCount, menu::kRowCount, "F10 menu has only the five cheats (no Reset All Cheats row)");
    const uint32_t all = (uint32_t{1} << kCheatCount) - 1u;
    menu::MenuList list;
    list.Open(all);
    Same(0, list.selected, "opens on the first row (Invincibility)");
    list.Step(1, all);
    Same(1, list.selected, "down moves to Infinite Glide");
    list.Step(-1, all);
    Same(0, list.selected, "up returns to first row");
    list.Step(-1, all);
    Same(static_cast<int>(kCheatCount - 1), list.selected, "up wraps to last row (Coin Multiplier)");
    list.Step(1, all);
    Same(0, list.selected, "down wraps back to first row (Invincibility)");

    const uint32_t only_coin = Bit(Cheat::CoinMultiplier);
    list.Open(only_coin);
    Same(4, list.selected, "unavailable rows are skipped on open");
    list.Step(-1, only_coin);
    Same(4, list.selected, "single usable row wraps to itself going up");
    list.Step(1, only_coin);
    Same(4, list.selected, "single usable row wraps to itself going down");

    const uint32_t pair = Bit(Cheat::InfiniteHealth) | Bit(Cheat::MovementSpeed);
    list.Open(pair);
    Same(0, list.selected, "pair opens on Invincibility (row 0)");
    list.Step(1, pair);
    Same(3, list.selected, "skips unavailable rows to Movement Speed (row 3)");
    list.Step(1, pair);
    Same(0, list.selected, "wraps from row 3 back to row 0");

    list.Open(0);
    Same(-1, list.selected, "with nothing available no row is selected");
    list.Hover(0, 0);
    Same(-1, list.selected, "the mouse does not select an unavailable row");
    list.selected = 2;
    list.Clamp(Bit(Cheat::InfiniteGlide));
    Same(1, list.selected, "a row that turned unavailable clamps to the first usable row (Infinite Glide at row 1)");
    list.Hover(1, Bit(Cheat::InfiniteGlide));
    Same(1, list.selected, "the mouse selects a usable row");
}

void TestControllerPrompts() {
    using menu::ParsePreferredStyle;
    using menu::PromptActionLine;
    using menu::PromptStyle;
    using menu::ResolvePromptStyle;

    Same(PromptStyle::PlayStation, ParsePreferredStyle("ps"), "prefer ps");
    Same(PromptStyle::PlayStation, ParsePreferredStyle("ps5"), "prefer ps5");
    Same(PromptStyle::Xbox, ParsePreferredStyle("xbox"), "prefer xbox");
    Same(PromptStyle::Switch, ParsePreferredStyle("switch"), "prefer switch");
    Same(PromptStyle::Generic, ParsePreferredStyle("generic"), "prefer generic");
    Same(PromptStyle::Auto, ParsePreferredStyle("auto"), "prefer auto");
    Same(PromptStyle::Auto, ParsePreferredStyle(""), "prefer empty is auto");

    Same(PromptStyle::Xbox, ResolvePromptStyle(PromptStyle::Xbox, PromptStyle::Auto), "auto follows active Xbox");
    Same(PromptStyle::PlayStation, ResolvePromptStyle(PromptStyle::PlayStation, PromptStyle::Auto),
         "auto follows active PlayStation");
    Same(PromptStyle::Switch, ResolvePromptStyle(PromptStyle::Switch, PromptStyle::Auto),
         "auto follows active Switch");
    Same(PromptStyle::PlayStation, ResolvePromptStyle(PromptStyle::Keyboard, PromptStyle::PlayStation),
         "explicit PS preference applies when no pad active");
    Same(PromptStyle::Xbox, ResolvePromptStyle(PromptStyle::Keyboard, PromptStyle::Xbox),
         "explicit Xbox preference applies when no pad active");
    Same(PromptStyle::Keyboard, ResolvePromptStyle(PromptStyle::Keyboard, PromptStyle::Auto),
         "keyboard fallback when auto and no pad active");
    Same(PromptStyle::PlayStation, ResolvePromptStyle(PromptStyle::PlayStation, PromptStyle::Xbox),
         "switching active pad updates prompt immediately");

    using menu::FaceLabel;
    using menu::PromptButtons;
    using menu::ResolvePromptButtons;
    const auto footer = [](PromptStyle active, PromptButtons device, PromptStyle preferred, bool symbols) {
        return std::string(PromptActionLine(ResolvePromptButtons(active, device, preferred), symbols).data());
    };
    const PromptButtons unknown{};
    const PromptButtons xbox{FaceLabel::A, FaceLabel::B};
    const PromptButtons sony{FaceLabel::Cross, FaceLabel::Circle};
    const PromptButtons nintendo{FaceLabel::B, FaceLabel::A};

    Same(std::string("A confirm   B / F10 close"), footer(PromptStyle::Xbox, xbox, PromptStyle::Auto, true), "Xbox footer");
    Same(std::string("\xC3\x97 confirm   \xE2\x97\x8B / F10 close"),
         footer(PromptStyle::PlayStation, sony, PromptStyle::Auto, true), "PlayStation symbols footer");
    Same(std::string("Cross confirm   Circle / F10 close"),
         footer(PromptStyle::PlayStation, sony, PromptStyle::Auto, false), "PlayStation text footer without the glyphs");
    Same(std::string("B confirm   A / F10 close"), footer(PromptStyle::Switch, nintendo, PromptStyle::Auto, true),
         "Switch Pro: SOUTH is printed B, EAST is printed A");
    Same(std::string("A confirm   B / F10 close"), footer(PromptStyle::Generic, xbox, PromptStyle::Auto, true),
         "Generic footer");
    Same(std::string("B confirm   A / F10 close"), footer(PromptStyle::Generic, nintendo, PromptStyle::Auto, true),
         "a generic pad mapped with the Nintendo face style shows its own labels");
    Same(std::string("A confirm   X / F10 close"),
         footer(PromptStyle::Generic, {FaceLabel::A, FaceLabel::X}, PromptStyle::Auto, true),
         "a GameCube-style pad shows its own labels");
    Same(std::string("\xC3\x97 confirm   \xE2\x97\x8B / F10 close"),
         footer(PromptStyle::PlayStation, unknown, PromptStyle::Auto, true),
         "a pad SDL cannot label falls back to its family");
    Same(std::string("B confirm   A / F10 close"), footer(PromptStyle::Switch, unknown, PromptStyle::Auto, true),
         "Switch family fallback keeps the physical labels");
    Same(std::string("Enter confirm   Esc / F10 close"), footer(PromptStyle::Keyboard, unknown, PromptStyle::Auto, true),
         "Keyboard footer");
    Same(std::string("Enter confirm   Esc / F10 close"), footer(PromptStyle::Auto, unknown, PromptStyle::Auto, true),
         "no player yet: keyboard footer");
    Same(std::string("\xC3\x97 confirm   \xE2\x97\x8B / F10 close"),
         footer(PromptStyle::Keyboard, unknown, PromptStyle::PlayStation, true),
         "explicit PlayStation preference covers the keyboard player");
    Same(std::string("A confirm   B / F10 close"), footer(PromptStyle::PlayStation, xbox, PromptStyle::PlayStation, true),
         "the active pad's own labels win over the preference");

    // Auto: the pad last pressed becomes the active one; the footer follows each switch.
    std::string previous = footer(PromptStyle::Xbox, xbox, PromptStyle::Auto, true);
    for (const auto& [active, device, expected] :
         {std::tuple{PromptStyle::PlayStation, sony, "\xC3\x97 confirm   \xE2\x97\x8B / F10 close"},
          std::tuple{PromptStyle::Xbox, xbox, "A confirm   B / F10 close"},
          std::tuple{PromptStyle::Switch, nintendo, "B confirm   A / F10 close"},
          std::tuple{PromptStyle::Keyboard, unknown, "Enter confirm   Esc / F10 close"}}) {
        const std::string line = footer(active, device, PromptStyle::Auto, true);
        Same(std::string(expected), line, "device switch updates the footer");
        Check(line != previous, "each switch changes the footer");
        previous = line;
    }

    for (PromptStyle style : {PromptStyle::PlayStation, PromptStyle::Xbox, PromptStyle::Switch, PromptStyle::Generic}) {
        const PromptButtons buttons = menu::FamilyButtons(style);
        Check(buttons.Known() && buttons.confirm != buttons.close, "confirm and close are different buttons");
    }
    Same(FaceLabel::Cross, menu::FamilyButtons(PromptStyle::PlayStation).confirm, "PlayStation confirm is Cross (SOUTH)");
    Same(FaceLabel::Circle, menu::FamilyButtons(PromptStyle::PlayStation).close, "PlayStation close is Circle (EAST)");
    Same(FaceLabel::A, menu::FamilyButtons(PromptStyle::Xbox).confirm, "Xbox confirm is A (SOUTH)");
    Same(FaceLabel::B, menu::FamilyButtons(PromptStyle::Xbox).close, "Xbox close is B (EAST)");
}

std::vector<menu::Command> Collect(menu::NavInput& nav, double now) {
    std::array<menu::Command, 8> out{};
    const size_t count = nav.Poll(now, &out);
    return std::vector<menu::Command>(out.begin(), out.begin() + static_cast<std::ptrdiff_t>(count));
}

void TestNavigation() {
    using menu::Command;
    using menu::Input;
    menu::NavInput nav;
    nav.Press(Input::Down, false, 0.0);
    auto commands = Collect(nav, 0.0);
    Check(commands.size() == 1 && commands[0] == Command::Down, "a D-pad press is one command");
    Check(Collect(nav, 0.10).empty(), "no repeat before the delay");
    Check(Collect(nav, 0.30).empty(), "still held, still no repeat");
    commands = Collect(nav, 0.46);
    Check(commands.size() == 1 && commands[0] == Command::Down, "the first repeat follows the delay");
    Check(Collect(nav, 0.50).empty(), "repeats are spaced");
    commands = Collect(nav, 0.61);
    Check(commands.size() == 1, "the next repeat");
    nav.Release(Input::Down, false);
    Check(Collect(nav, 5.0).empty(), "released: nothing more");
    Check(!nav.AnyHeld(), "nothing held after release");

    nav.Press(Input::Right, false, 10.0);
    Check(Collect(nav, 10.0).size() == 1, "Right changes once");
    Check(Collect(nav, 10.5).empty(), "a held Right does not change again within half a second");
    nav.Release(Input::Right, false);

    nav.Press(Input::Confirm, false, 20.0);
    Check(Collect(nav, 20.0).size() == 1, "Confirm once");
    Check(Collect(nav, 30.0).empty(), "Confirm never repeats");
    nav.Press(Input::Confirm, false, 31.0);
    Check(Collect(nav, 31.0).empty(), "a repeated key-down of a held Confirm is not another press");
    nav.Release(Input::Confirm, false);
    nav.Press(Input::Close, false, 40.0);
    commands = Collect(nav, 40.0);
    Check(commands.size() == 1 && commands[0] == Command::Close, "Close");
    nav.Release(Input::Close, false);

    nav.Clear();
    nav.Stick(0.2f, 0.0f, 50.0);
    Check(Collect(nav, 50.0).empty(), "the left stick inside the deadzone does nothing");
    nav.Stick(0.0f, 0.6f, 50.1);
    commands = Collect(nav, 50.1);
    Check(commands.size() == 1 && commands[0] == Command::Down, "the left stick pushed down selects the next row");
    nav.Stick(0.0f, 0.45f, 50.2);
    Check(Collect(nav, 50.2).empty(), "a stick easing off between the thresholds does not chatter");
    nav.Stick(0.0f, 0.3f, 50.3);
    nav.Stick(0.0f, 0.6f, 50.4);
    Check(Collect(nav, 50.4).size() == 1, "releasing below the threshold and pushing again is a new press");
    nav.Stick(0.0f, 0.0f, 50.5);
    Check(!nav.AnyHeld(), "the stick at rest holds nothing");
    nav.Stick(-0.9f, 0.0f, 51.0);
    commands = Collect(nav, 51.0);
    Check(commands.size() == 1 && commands[0] == Command::Left, "the left stick pushed left lowers the value");
    nav.Stick(0.0f, 0.0f, 51.1);

    nav.Press(Input::Down, false, 60.0);
    nav.Stick(0.0f, 0.9f, 60.0);
    Check(Collect(nav, 60.0).size() == 1, "the D-pad and the stick together are one press");
    nav.Release(Input::Down, false);
    Check(nav.AnyHeld(), "the stick still holds the direction");
    nav.Stick(0.0f, 0.0f, 60.5);
    Check(!nav.AnyHeld(), "both released");
}

void TestLifecycle() {
    menu::Lifecycle life;
    Check(!life.Captures() && !life.Visible(), "closed at the start");
    Check(life.Open() && life.Visible() && life.Captures(), "F10 opens");
    Check(!life.Open(), "opening twice does nothing");
    Check(life.RequestClose(), "B starts closing");
    Check(!life.Visible() && life.Captures(), "closing: hidden but still capturing input");
    Check(!life.Step(true, 1.0), "a held button keeps the game out");
    Check(!life.Step(true, 1.5), "still held");
    Check(life.Step(false, 1.6) && !life.Captures(), "released: the game gets its input back");
    Check(!life.Step(false, 2.0), "stepping while closed does nothing");

    life.Open();
    life.RequestClose();
    Check(!life.Step(true, 10.0), "closing waits");
    Check(life.Step(true, 11.1), "a button that is never reported released times out");
    Check(life.Open() && life.Toggle() && life.state() == menu::MenuState::Closing, "F10 closes an open menu");
    Check(!life.Toggle(), "F10 while closing does nothing");
    life.Step(false, 20.0);
    Check(life.Toggle() && life.Visible(), "F10 reopens after the close completed");
    Check(life.ForceClose() && !life.Captures(), "a lost window focus closes at once");
    Check(!life.ForceClose(), "force close of a closed menu does nothing");
}

void TestHeldInputs() {
    menu::HeldInputs held;
    Check(!held.Any(), "nothing held");
    held.PadButton(3, 1, true);
    held.KeyboardKey(41, true);
    held.MouseButton(1, true);
    held.PadAxis(3, 0, 0.9f);
    Check(held.Any(), "buttons, keys, mouse and stick are tracked");
    held.PadButton(3, 1, false);
    held.KeyboardKey(41, false);
    held.MouseButton(1, false);
    Check(held.Any(), "the stick is still out");
    held.PadAxis(3, 0, 0.1f);
    Check(!held.Any(), "everything released");
    held.PadButton(4, 0, true);
    held.PadAxis(4, 1, -0.8f);
    held.PadButton(5, 0, true);
    held.ForgetPad(4);
    Check(held.Any(), "another pad is still held");
    held.PadButton(5, 0, false);
    Check(!held.Any(), "an unplugged pad cannot block the game");
    held.PadButton(1, 1, true);
    held.Clear();
    Check(!held.Any(), "clear");
    Check(!menu::InputReleased(true, 0.5) && menu::InputReleased(true, menu::kReleaseTimeoutSeconds) &&
              menu::InputReleased(false, 0.0),
          "release rule");
}

void TestLayout() {
    using menu::ComputeLayout;
    const float h1080 = 1080.0f;
    const auto hidden = ComputeLayout(1920.0f, h1080, 0.0f);
    Same(12.0f, hidden.top, "FPS hidden: the same top margin as the overlay");
    Same(1920.0f - 12.0f, hidden.x + hidden.width, "FPS hidden: the right edges align at the overlay margin");

    const float compact_bottom = 12.0f + 118.0f;
    const auto compact = ComputeLayout(1920.0f, h1080, compact_bottom);
    Check(compact.top >= compact_bottom + compact.gap - 0.001f, "below the compact overlay");
    Check(compact.top < compact_bottom + 2.0f * compact.gap, "and immediately below it");
    Same(hidden.x, compact.x, "same right edge with and without the overlay");

    const float detailed_bottom = 12.0f + 560.0f;
    const auto detailed = ComputeLayout(1920.0f, h1080, detailed_bottom);
    Check(detailed.top >= detailed_bottom + detailed.gap - 0.001f, "below the detailed overlay");
    Check(detailed.top + 120.0f <= h1080, "the detailed overlay still leaves room");
    Check(detailed.max_height <= h1080 - detailed.top - detailed.margin + 0.001f, "the menu never leaves the screen");

    const auto low = ComputeLayout(1920.0f, 720.0f, 700.0f);
    Check(low.top + low.max_height <= 720.0f - low.margin + 0.001f || low.max_height == menu::kMenuMinHeight * low.scale,
          "when the overlay leaves no room the menu keeps a minimum and stays on screen");
    Check(low.top <= 720.0f - low.margin - menu::kMenuMinHeight * low.scale + 0.001f, "the top is pulled up to fit the minimum");

    const auto resized = ComputeLayout(1280.0f, 720.0f, 0.0f);
    Check(resized.scale < hidden.scale, "the scale follows the resolution");
    Same(1280.0f - resized.margin, resized.x + resized.width, "a new resolution realigns the right edge");
    const auto big = ComputeLayout(3840.0f, 2160.0f, 0.0f);
    Same(1.5f, big.scale, "the scale is capped like the overlay's");
    const auto tiny = ComputeLayout(200.0f, 300.0f, 0.0f);
    Check(tiny.width <= 200.0f - 2.0f * tiny.margin + 0.001f, "a narrow window shrinks the menu");
    Check(tiny.x >= 0.0f, "and keeps it on screen");

    Same(0.0f, menu::ScrollToShowRow(10.0f, 30.0f, 0.0f, 100.0f), "a visible row does not scroll");
    Same(-5.0f, menu::ScrollToShowRow(-5.0f, 15.0f, 0.0f, 100.0f), "a row above scrolls up");
    Same(20.0f, menu::ScrollToShowRow(90.0f, 120.0f, 0.0f, 100.0f), "a row below scrolls down");
}

bool ReadFile(const std::string& path, std::vector<unsigned char>* data) {
    std::ifstream file(path, std::ios::binary);
    if (!file) return false;
    file.seekg(0, std::ios::end);
    const auto size = file.tellg();
    if (size <= 0) return false;
    data->resize(static_cast<size_t>(size));
    file.seekg(0, std::ios::beg);
    file.read(reinterpret_cast<char*>(data->data()), static_cast<std::streamsize>(size));
    return file.good() || file.eof();
}

uint16_t U16(const std::vector<unsigned char>& data, size_t offset) {
    return static_cast<uint16_t>(data[offset] | (data[offset + 1] << 8));
}

uint32_t U32(const std::vector<unsigned char>& data, size_t offset) {
    return static_cast<uint32_t>(data[offset]) | (static_cast<uint32_t>(data[offset + 1]) << 8) |
           (static_cast<uint32_t>(data[offset + 2]) << 16) | (static_cast<uint32_t>(data[offset + 3]) << 24);
}

uint64_t U64(const std::vector<unsigned char>& data, size_t offset) {
    uint64_t value = 0;
    std::memcpy(&value, data.data() + offset, sizeof(value));
    return value;
}

struct Section {
    uint32_t virtual_address = 0;
    uint32_t virtual_size = 0;
    uint32_t raw_size = 0;
    uint32_t raw_pointer = 0;
};

struct PeFile {
    std::vector<unsigned char> data;
    uint64_t image_base = 0;
    uint32_t size_of_image = 0;
    std::vector<Section> sections;

    bool Load(const std::string& path) {
        if (!ReadFile(path, &data) || data.size() < 0x200) return false;
        if (data[0] != 'M' || data[1] != 'Z') return false;
        const size_t pe = U32(data, 0x3c);
        if (pe + 24 > data.size() || std::memcmp(data.data() + pe, "PE\0\0", 4) != 0) return false;
        const size_t coff = pe + 4;
        const uint16_t section_count = U16(data, coff + 2);
        const uint16_t optional_size = U16(data, coff + 16);
        const size_t optional = coff + 20;
        if (optional + optional_size > data.size() || U16(data, optional) != 0x20b) return false;
        image_base = U64(data, optional + 24);
        size_of_image = U32(data, optional + 56);
        const size_t section_table = optional + optional_size;
        sections.clear();
        for (uint16_t i = 0; i < section_count; ++i) {
            const size_t entry = section_table + i * 40;
            if (entry + 40 > data.size()) return false;
            Section section;
            section.virtual_size = U32(data, entry + 8);
            section.virtual_address = U32(data, entry + 12);
            section.raw_size = U32(data, entry + 16);
            section.raw_pointer = U32(data, entry + 20);
            sections.push_back(section);
        }
        return true;
    }

    int64_t Offset(uint32_t rva) const {
        for (const Section& section : sections) {
            const uint32_t size = std::max(section.virtual_size, section.raw_size);
            if (rva < section.virtual_address || rva >= section.virtual_address + size) continue;
            const uint32_t delta = rva - section.virtual_address;
            if (delta >= section.raw_size) return -1;
            const uint64_t offset = static_cast<uint64_t>(section.raw_pointer) + delta;
            return offset < data.size() ? static_cast<int64_t>(offset) : -1;
        }
        return -1;
    }

    bool FindString(const std::string& needle) const {
        return std::search(data.begin(), data.end(), needle.begin(), needle.end()) != data.end();
    }
};

uint32_t ToRva(const PeFile& pe, uint32_t va) {
    return static_cast<uint32_t>(va - pe.image_base);
}

void CheckSignature(const PeFile& pe, uint32_t va, std::initializer_list<unsigned char> bytes, const char* name) {
    const std::vector<unsigned char> expected(bytes);
    const int64_t offset = pe.Offset(ToRva(pe, va));
    Check(offset >= 0 && static_cast<size_t>(offset) + expected.size() <= pe.data.size() &&
              std::memcmp(pe.data.data() + offset, expected.data(), expected.size()) == 0,
          name);
}

// A little-endian disp32 at `offset` of an instruction at `rva`, as the absolute VA it addresses.
uint64_t RipTarget(const PeFile& pe, uint32_t rva, size_t instruction_length, size_t disp_offset) {
    const int64_t offset = pe.Offset(rva);
    if (offset < 0) return 0;
    int32_t displacement = 0;
    std::memcpy(&displacement, pe.data.data() + offset + disp_offset, sizeof(displacement));
    return pe.image_base + rva + instruction_length + static_cast<int64_t>(displacement);
}

uint32_t CallTarget(const PeFile& pe, uint32_t rva) {
    const int64_t offset = pe.Offset(rva);
    if (offset < 0 || pe.data[static_cast<size_t>(offset)] != 0xe8) return 0;
    return static_cast<uint32_t>(RipTarget(pe, rva, 5, 1) - pe.image_base);
}

// The string a `lea rsi, [rip+disp32]` at `rva` points to.
std::string LeaString(const PeFile& pe, uint32_t rva) {
    const int64_t offset = pe.Offset(rva);
    if (offset < 0 || std::memcmp(pe.data.data() + offset, "\x48\x8d\x35", 3) != 0) return {};
    const int64_t text = pe.Offset(static_cast<uint32_t>(RipTarget(pe, rva, 7, 3) - pe.image_base));
    if (text < 0) return {};
    const char* begin = reinterpret_cast<const char*>(pe.data.data() + text);
    return std::string(begin, strnlen(begin, pe.data.size() - static_cast<size_t>(text)));
}

// Everything the runtime assumes about the game, read back from the real executable: the same
// table it checks in memory, the lazily built roots, and the layout facts the constructors encode.
void TestStaticImage(const std::string& path) {
    PeFile pe;
    if (!pe.Load(path)) {
        std::printf("SKIP static image: %s not found or not a PE\n", path.c_str());
        return;
    }
    Same(0x3f0000ull, pe.image_base, "PE image base");
    Same(kImageSize, pe.size_of_image, "runtime image size");

    for (const ImageBytes& check : kImageChecks) {
        const int64_t offset = pe.Offset(check.rva);
        const size_t length = std::max<size_t>(check.bytes.size(), check.global_rva != 0 ? 7 : 0);
        Check(offset >= 0 && static_cast<size_t>(offset) + length <= pe.data.size() &&
                  ImageBytesMatch(check, pe.data.data() + offset, length),
              check.name);
    }

    // Each root is a global pointer that the game's Hero constructors and lazy accessors fill.
    Same(pe.image_base + kHeroRva, RipTarget(pe, 0x01d14e26u, 7, 3), "Hero global");
    Same(pe.image_base + kHeroMoveRva, RipTarget(pe, 0x01d233b6u, 7, 3), "Hero Move global");
    Same(pe.image_base + kHeroSpeedRva, RipTarget(pe, 0x01d35230u, 7, 3), "Hero Speed global");
    Same(pe.image_base + kHeroJumpRva, RipTarget(pe, 0x01d233f7u, 7, 3), "Hero Jump global");
    Same(pe.image_base + kHoverRva, RipTarget(pe, 0x04629fe1u, 7, 3), "Hover global");
    Same(pe.image_base + kGameManagerRva, RipTarget(pe, 0x05d15facu, 7, 3), "GameManager global");

    // The float getters read the global, a member pointer, then the node: the same member offsets
    // the constructors store (Speed +0x50 / +0x60, Jump +0x60 / +0x70 / +0x80, Hover +0x70 / +0x50).
    Same(pe.image_base + kHeroSpeedRva, RipTarget(pe, 0x0438aa15u, 7, 3), "BaseSpeed getter reads the Hero Speed global");
    Same(pe.image_base + kHeroSpeedRva, RipTarget(pe, 0x060f39c5u, 7, 3), "MaxSpeed getter reads the Hero Speed global");
    Same(pe.image_base + kHeroJumpRva, RipTarget(pe, 0x044963f5u, 7, 3), "HeightMin getter reads the Hero Jump global");
    Same(pe.image_base + kHeroJumpRva, RipTarget(pe, 0x044964e5u, 7, 3), "HeightMax getter reads the Hero Jump global");
    Same(pe.image_base + kHeroJumpRva, RipTarget(pe, 0x06189685u, 7, 3), "MaxSpeedY getter reads the Hero Jump global");
    Same(pe.image_base + kHoverRva, RipTarget(pe, 0x061ab1c5u, 7, 3), "MaxDuration getter reads the Hover global");
    Same(pe.image_base + kHoverRva, RipTarget(pe, 0x061ab2b5u, 7, 3), "Continuous getter reads the Hover global");

    // Each Hero global is published right after its constructor returns, and each constructor names its
    // node. The old Player.Move block (RVA 0x0f35fce0) is built only by a function normal play never runs.
    Same(0x01d21480u, CallTarget(pe, 0x01d14e1au), "Hero global holds the Hero constructor's object");
    Same(0x01d34850u, CallTarget(pe, 0x01d233aau), "Hero Move global holds the Move constructor's object");
    Same(0x01d36b10u, CallTarget(pe, 0x01d35224u), "Hero Speed global holds the Speed constructor's object");
    Same(0x01d43c70u, CallTarget(pe, 0x01d233ebu), "Hero Jump global holds the Jump constructor's object");
    Same(std::string("Hero"), LeaString(pe, 0x01d21498u), "Hero constructor names its group");
    Same(std::string("Move"), LeaString(pe, 0x01d34868u), "Move constructor names its group");
    Same(std::string("Speed"), LeaString(pe, 0x01d36b28u), "Speed constructor names its group");
    Same(std::string("BaseSpeed"), LeaString(pe, 0x01d36b74u), "Speed+0x50 is BaseSpeed");
    Same(std::string("MaxSpeed"), LeaString(pe, 0x01d36bfeu), "Speed+0x60 is MaxSpeed");
    Same(std::string("Jump"), LeaString(pe, 0x01d43c88u), "Jump constructor names its group");
    Same(std::string("HeightMin"), LeaString(pe, 0x01d43d53u), "Jump+0x60 is HeightMin");
    Same(std::string("HeightMax"), LeaString(pe, 0x01d43dd9u), "Jump+0x70 is HeightMax");
    Same(std::string("MaxSpeedY"), LeaString(pe, 0x01d43e54u), "Jump+0x80 is MaxSpeedY");
    for (const ImageBytes& check : kImageChecks) {
        Check(check.global_rva != 0x0f35fce0u && check.global_rva != 0x0f360250u,
              "the runtime never reads the lazily built Player.Move block");
    }

    // Gameplay consumers: the jump launch turns the heights into a speed with a square root, and the
    // movement update copies MaxSpeed into the hero controller every step.
    Same(0x044963e0u, CallTarget(pe, 0x04493d7eu), "the jump launch reads HeightMin");
    CheckSignature(pe, 0x4883d94, {0xc5, 0xfa, 0x51, 0xc0}, "the jump launch takes sqrt of the height term");
    Same(0x044964d0u, CallTarget(pe, 0x04493da8u), "the jump launch reads HeightMax");
    Same(0x060f39b0u, CallTarget(pe, 0x060e8b48u), "the movement update reads MaxSpeed");
    CheckSignature(pe, 0x64d8b4d, {0xc5, 0xfa, 0x11, 0x83, 0x28, 0x0d, 0x00, 0x00},
                   "the movement update stores MaxSpeed into the controller");
    Same(0x06189670u, CallTarget(pe, 0x061a4c0cu), "the hero air update reads MaxSpeedY");

    // CoinCounter: StoreCoins moves temp into total; the clamps are the game's own 99999.
    CheckSignature(pe, 0x5d61c4c, {0xb8, 0x9f, 0x86, 0x01, 0x00}, "CoinCounter 99999 clamp");
    CheckSignature(pe, 0x5d61c58, {0x81, 0xfa, 0x9f, 0x86, 0x01, 0x00}, "CoinCounter total clamp");
    CheckSignature(pe, 0x5d61be0, {0x8b, 0x4f, 0x04, 0x85, 0xc9}, "CoinCounter flush reads temp at +4");

    for (const char* name : {"Hero", "Move", "Speed", "BaseSpeed", "MaxSpeed", "Jump", "HeightMin", "HeightMax",
                             "MaxSpeedY", "Hover", "Debug", "Invincible", "Continuous", "MaxDuration",
                             "CoinCounter::StoreCoins"}) {
        Check(pe.FindString(name), name);
    }
    std::printf("STATIC %s\n", path.c_str());
}

void PrintParity() {
    for (const CheatInfo& info : kCheats) {
        std::printf("PARITY|%d|%s|%s|%s|", static_cast<int>(info.cheat), info.key, info.label, info.environment);
        for (size_t i = 0; i < info.choices.size(); ++i) {
            if (i != 0) std::printf(";");
            std::printf("%d:%s:%s", info.choices[i].value, info.choices[i].saved, info.choices[i].label);
        }
        std::printf("\n");
    }
}

} // namespace

int main(int argc, char** argv) {
    TestRegistry();
    TestJumpChoices();
    TestSession();
    TestGating();
    TestMath();
    TestCoins();
    TestBuilds();
    TestHashes();
    TestParamTree();
    TestEffectiveNode();
    TestApplyAndRestore();
    TestAvailability();
    TestAtomicParam();
    TestImageBytes();
    TestMenuList();
    TestControllerPrompts();
    TestNavigation();
    TestLifecycle();
    TestHeldInputs();
    TestLayout();

    if (argc > 1) {
        for (int i = 1; i < argc; ++i) TestStaticImage(argv[i]);
    } else {
        TestStaticImage("work/dev/Build/RunHybrid/AstroBot.exe");
    }

    if (g_failures != 0) {
        std::fprintf(stderr, "%d cheat test(s) failed\n", g_failures);
        return 1;
    }
    PrintParity();
    std::printf("Cheat tests passed\n");
    return 0;
}
