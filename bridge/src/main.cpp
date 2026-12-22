// SYNC Bridge - read-only Geode mod that publishes Geometry Dash timing state to the
// SYNC overlay through the "Local\CircleGuide-v1" memory-mapped file.
//
// It never presses buttons or changes gameplay. It reports:
//   - the simulation frame (PlayLayer::m_gameState.m_currentProgress)
//   - level id/name, practice/paused/dead/platformer/active flags
//   - player-one jump presses and releases (player two only in real 2P dual mode)
//   - level init, resets/checkpoint respawns, practice changes, completion, quit
//
// Protocol (little-endian), must match src/Protocol.cs:
//   Header 64 bytes, then a ring of 4096 events x 128 bytes.
//   Single writer (game main thread), 64-bit sequence numbers, per-slot sequence
//   so the reader can reject torn or overwritten events.

#include <Geode/Geode.hpp>
#include <Geode/modify/PlayLayer.hpp>
#include <Geode/modify/GJBaseGameLayer.hpp>

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <Windows.h>

#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>

using namespace geode::prelude;

namespace {

constexpr uint32_t kMagic = 0x31474343;   // "CCG1"
constexpr uint32_t kProtocolVersion = 1;
constexpr uint32_t kBuildId = 0x00020400; // bridge v2.4.0
constexpr uint32_t kSlotCount = 4096;
// GD 2.208+ advances m_currentProgress by 2 per 240 Hz physics step (1 per half step),
// so the frame counter runs at 480 per second.
constexpr double kTps = 480.0;
constexpr float kReportInterval = 1.0f / 60.0f;

// Input frames are stamped at max(0, m_currentProgress - 1), the same convention
// zBot uses inside handleButton. The overlay uses the same stamp for recording and
// for live judging, so the convention cancels out; it only matters (by one tick)
// when comparing against macros from other bots. Verify on each new GD version.
constexpr uint32_t kInputFrameOffset = 1;

enum EventType : uint32_t {
    EvLevelInit = 1,
    EvState = 2,
    EvReset = 3,
    EvInput = 4,
    EvQuit = 5,
    EvComplete = 6,
    EvPracticeChanged = 7,
};

enum Flags : uint32_t {
    FlagPractice = 1,
    FlagPaused = 2,
    FlagDead = 4,
    FlagPlatformer = 8,
    FlagActive = 16,
    FlagAttemptStart = 32,   // a reset that began a new attempt (level start or start pos), not a checkpoint
    FlagPlayerTwo = 64,
};

struct Header {
    uint32_t magic;          // 0
    uint32_t version;        // 4
    uint32_t pid;            // 8
    uint32_t build;          // 12
    uint64_t publishedSeq;   // 16
    uint8_t reserved[40];    // 24
};

struct Event {
    uint64_t seq;            // 0
    uint32_t type;           // 8
    uint32_t frame;          // 12
    int32_t levelId;         // 16
    uint32_t flags;          // 20
    uint32_t button;         // 24
    uint32_t down;           // 28
    double tps;              // 32
    char levelName[80];      // 40
    float x;                 // 120  player one's position along the level
    uint32_t stamp;          // 124  low 32 bits of QueryPerformanceCounter when published
};

struct Shared {
    Header header;
    Event slots[kSlotCount];
};

static_assert(sizeof(Header) == 64);
static_assert(offsetof(Header, pid) == 8);
static_assert(offsetof(Header, build) == 12);
static_assert(offsetof(Header, publishedSeq) == 16);
static_assert(sizeof(Event) == 128);
static_assert(offsetof(Event, type) == 8);
static_assert(offsetof(Event, frame) == 12);
static_assert(offsetof(Event, levelId) == 16);
static_assert(offsetof(Event, flags) == 20);
static_assert(offsetof(Event, button) == 24);
static_assert(offsetof(Event, down) == 28);
static_assert(offsetof(Event, tps) == 32);
static_assert(offsetof(Event, levelName) == 40);
static_assert(offsetof(Event, x) == 120);
static_assert(offsetof(Event, stamp) == 124);
static_assert(offsetof(Shared, slots) == 64);
static_assert(sizeof(Shared) == 64 + 4096 * 128);
static_assert(std::atomic_ref<uint64_t>::required_alignment <= 8);

Shared* g_shm = nullptr;
HANDLE g_mapping = nullptr;
uint64_t g_seq = 0;

// Per-level state (main thread only).
PlayLayer* g_activeLayer = nullptr;
int32_t g_levelId = 0;
char g_levelName[80] = {};
uint32_t g_startFrame = 0;         // absolute frame where this attempt began (start position), else 0
bool g_suppressInputs = false;     // true while resetLevel runs (game-generated releases)
bool g_lastDown[2] = {false, false};

bool processAlive(DWORD pid) {
    HANDLE h = OpenProcess(SYNCHRONIZE, FALSE, pid);
    if (!h) return false;
    bool alive = WaitForSingleObject(h, 0) == WAIT_TIMEOUT;
    CloseHandle(h);
    return alive;
}

void openShared() {
    if (g_shm) return;
    g_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
                                   sizeof(Shared), L"Local\\CircleGuide-v1");
    if (!g_mapping) {
        log::error("SYNC Bridge: CreateFileMappingW failed ({})", GetLastError());
        return;
    }
    bool existed = GetLastError() == ERROR_ALREADY_EXISTS;
    auto* shm = static_cast<Shared*>(MapViewOfFile(g_mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Shared)));
    if (!shm) {
        log::error("SYNC Bridge: MapViewOfFile failed ({})", GetLastError());
        CloseHandle(g_mapping);
        g_mapping = nullptr;
        return;
    }

    // One game instance per mapping: refuse to share it with another live GD process.
    DWORD self = GetCurrentProcessId();
    if (existed && shm->header.magic == kMagic && shm->header.pid != 0 &&
        shm->header.pid != self && processAlive(shm->header.pid)) {
        log::error("SYNC Bridge: another Geometry Dash instance (pid {}) owns the bridge; disabled here",
                   shm->header.pid);
        UnmapViewOfFile(shm);
        CloseHandle(g_mapping);
        g_mapping = nullptr;
        return;
    }

    // Take ownership. Magic goes last so the reader never sees a half-initialised header.
    std::atomic_ref<uint32_t>(shm->header.magic).store(0, std::memory_order_relaxed);
    std::atomic_thread_fence(std::memory_order_release);
    std::memset(reinterpret_cast<char*>(shm) + sizeof(uint32_t), 0, sizeof(Shared) - sizeof(uint32_t));
    shm->header.version = kProtocolVersion;
    shm->header.pid = self;
    shm->header.build = kBuildId;
    std::atomic_thread_fence(std::memory_order_release);
    std::atomic_ref<uint32_t>(shm->header.magic).store(kMagic, std::memory_order_release);

    g_shm = shm;
    g_seq = 0;
}

uint32_t flagsFor(PlayLayer* pl) {
    uint32_t f = 0;
    if (!pl) return f;
    bool dead = pl->m_player1 && pl->m_player1->m_isDead;
    if (pl->m_isPracticeMode) f |= FlagPractice;
    if (pl->m_isPaused) f |= FlagPaused;
    if (dead) f |= FlagDead;
    if (pl->m_isPlatformer) f |= FlagPlatformer;
    if (pl->m_started && !pl->m_isPaused && !dead && !pl->m_hasCompletedLevel) f |= FlagActive;
    return f;
}

// Physics position while playing; right after a reset only the node position is up to date.
float playerX() {
    if (!g_activeLayer || !g_activeLayer->m_player1) return 0.f;
    auto* p = g_activeLayer->m_player1;
    return g_activeLayer->m_gameState.m_currentProgress <= 1 ? p->getPositionX() : static_cast<float>(p->m_position.x);
}

// Publish order: slot seq = 0, payload, release fence, slot seq = S, header seq = S.
void publish(uint32_t type, uint32_t frame, uint32_t flags, uint32_t button = 0, bool down = false) {
    if (!g_shm) return;
    uint64_t s = ++g_seq;
    Event& slot = g_shm->slots[(s - 1) % kSlotCount];

    std::atomic_ref<uint64_t>(slot.seq).store(0, std::memory_order_relaxed);
    std::atomic_thread_fence(std::memory_order_release);

    slot.type = type;
    slot.frame = frame;
    slot.levelId = g_levelId;
    slot.flags = flags;
    slot.button = button;
    slot.down = down ? 1u : 0u;
    slot.tps = kTps;
    std::memcpy(slot.levelName, g_levelName, sizeof(slot.levelName));
    slot.x = playerX();
    LARGE_INTEGER qpc;
    QueryPerformanceCounter(&qpc);
    slot.stamp = static_cast<uint32_t>(qpc.QuadPart);

    std::atomic_thread_fence(std::memory_order_release);
    std::atomic_ref<uint64_t>(slot.seq).store(s, std::memory_order_release);
    std::atomic_ref<uint64_t>(g_shm->header.publishedSeq).store(s, std::memory_order_release);
}

// Frames are absolute: m_currentProgress restarts at 0 on a start position, so the start
// position's own time is added back. Checkpoints restore the counter, not this offset.
uint32_t frameOf(PlayLayer* pl) { return pl ? pl->m_gameState.m_currentProgress + g_startFrame : 0; }

// Where the attempt that just began sits in the full level. GD sets m_levelTime to the start
// position's time (speed portals included) while resetting; timeForPos is the same calculation.
uint32_t startFrameFor(PlayLayer* pl) {
    if (!pl->m_startPosObject || pl->m_isPlatformer) return 0;
    double seconds = pl->m_gameState.m_levelTime;
    if (!(seconds > 0.0) && pl->m_player1) {
        auto* s = pl->m_startPosObject->m_startSettings;
        seconds = pl->timeForPos(CCPoint{pl->m_player1->getPositionX(), 0.f},
                                 s ? s->m_targetOrder : 0, s ? s->m_targetChannel : 0, false, 0);
    }
    if (!std::isfinite(seconds) || seconds <= 0.0 || seconds > 86400.0) return 0;
    return static_cast<uint32_t>(std::lround(seconds * kTps));
}

} // namespace

$on_mod(Loaded) {
    openShared();
}

class $modify(SyncPlayLayer, PlayLayer) {
    // PlayLayer::init lost its useReplay parameter in GD 2.209.
#if GEODE_COMP_GD_VERSION >= 22090
    bool init(GJGameLevel* level, bool dontCreateObjects) {
        g_startFrame = 0;
        if (!PlayLayer::init(level, dontCreateObjects)) return false;
        onLevelInit(level);
        return true;
    }
#else
    bool init(GJGameLevel* level, bool useReplay, bool dontCreateObjects) {
        g_startFrame = 0;
        if (!PlayLayer::init(level, useReplay, dontCreateObjects)) return false;
        onLevelInit(level);
        return true;
    }
#endif

    void onLevelInit(GJGameLevel* level) {

        g_activeLayer = this;
        g_levelId = level ? level->m_levelID.value() : 0;
        std::memset(g_levelName, 0, sizeof(g_levelName));
        if (level) std::strncpy(g_levelName, level->m_levelName.c_str(), sizeof(g_levelName) - 1);
        g_lastDown[0] = g_lastDown[1] = false;
        g_suppressInputs = false;

        publish(EvLevelInit, frameOf(this), flagsFor(this));
        // Periodic telemetry at ~60 Hz instead of work on every rendered frame.
        this->schedule(schedule_selector(SyncPlayLayer::syncReportState), kReportInterval);
    }

    void syncReportState(float) {
        if (g_activeLayer != this) return;
        publish(EvState, frameOf(this), flagsFor(this));
    }

    void resetLevel() {
        // Inputs the game generates while resetting (e.g. forced releases) are not the player's.
        g_suppressInputs = true;
        PlayLayer::resetLevel();
        g_suppressInputs = false;
        g_lastDown[0] = g_lastDown[1] = false;
        bool attemptStart = m_gameState.m_currentProgress <= 1;
        if (attemptStart) g_startFrame = startFrameFor(this);
        if (g_activeLayer != this) return;
        // Report the restored frame: 0 for a full restart, the start position's frame, or the checkpoint's.
        publish(EvReset, frameOf(this), flagsFor(this) | (attemptStart ? FlagAttemptStart : 0));
    }

    void togglePracticeMode(bool practiceMode) {
        PlayLayer::togglePracticeMode(practiceMode);
        if (g_activeLayer != this) return;
        publish(EvPracticeChanged, frameOf(this),
                flagsFor(this) | (m_gameState.m_currentProgress <= 1 ? FlagAttemptStart : 0));
    }

    void levelComplete() {
        PlayLayer::levelComplete();
        if (g_activeLayer != this) return;
        publish(EvComplete, frameOf(this), flagsFor(this));
    }

    void pauseGame(bool unfocused) {
        PlayLayer::pauseGame(unfocused);
        if (g_activeLayer == this) publish(EvState, frameOf(this), flagsFor(this));
    }

    void resume() {
        PlayLayer::resume();
        if (g_activeLayer == this) publish(EvState, frameOf(this), flagsFor(this));
    }

    void onQuit() {
        if (g_activeLayer == this) {
            publish(EvQuit, frameOf(this), flagsFor(this));
            g_activeLayer = nullptr;
        }
        PlayLayer::onQuit();
    }
};

class $modify(SyncGameLayer, GJBaseGameLayer) {
    void handleButton(bool down, int button, bool isPlayer1) {
        // Observe first, then let the game handle the input.
        if (!g_suppressInputs && button == 1 && g_activeLayer &&
            static_cast<GJBaseGameLayer*>(g_activeLayer) == this) {
            // In single-player levels either input channel controls player one.
            bool p2 = !isPlayer1 && m_levelSettings && m_levelSettings->m_twoPlayerMode && m_gameState.m_isDualMode;
            int ch = p2 ? 1 : 0;
            if (g_lastDown[ch] != down) { // drop duplicate consecutive states
                g_lastDown[ch] = down;
                uint32_t progress = m_gameState.m_currentProgress;
                uint32_t frame = (progress >= kInputFrameOffset ? progress - kInputFrameOffset : 0) + g_startFrame;
                uint32_t flags = flagsFor(g_activeLayer) | (p2 ? FlagPlayerTwo : 0);
                publish(EvInput, frame, flags, static_cast<uint32_t>(button), down);
            }
        }
        GJBaseGameLayer::handleButton(down, button, isPlayer1);
    }
};
