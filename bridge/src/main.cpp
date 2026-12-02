// SYNC Bridge - a read-only Geode mod that shares Geometry Dash's timing state
// with the SYNC overlay through a named shared-memory block.
//
// It never presses buttons or changes gameplay. It only reports:
//   - the current physics tick (m_gameState.m_currentProgress) with a QPC timestamp
//   - level id/name, practice mode, paused, dead, completed
//   - the player's own button presses/releases, respawns, deaths and completion
//
// Layout must match ShmLayout in src/GameLink.cs (SYNC overlay).

#include <Geode/Geode.hpp>
#include <Geode/modify/PlayLayer.hpp>
#include <Geode/modify/GJBaseGameLayer.hpp>

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <Windows.h>

#include <cstdint>
#include <cstring>

using namespace geode::prelude;

namespace {

constexpr uint32_t kMagic = 0x434E5953; // 'SYNC'
constexpr uint32_t kVersion = 1;
constexpr uint32_t kMaxEvents = 512;
constexpr float kTps = 240.0f;

enum Flags : uint32_t {
    FlagInLevel = 1u << 0,
    FlagPractice = 1u << 1,
    FlagDead = 1u << 2,
    FlagPaused = 1u << 3,
    FlagPlatformer = 1u << 4,
    FlagCompleted = 1u << 5,
};

enum EventKind : uint8_t {
    EventInput = 0,
    EventReset = 1,
    EventDeath = 2,
    EventComplete = 3,
    EventLevelStart = 4,
};

#pragma pack(push, 1)
struct Event {
    uint32_t tick;
    uint8_t kind;
    uint8_t button;
    uint8_t down;
    uint8_t player2;
};

struct Shared {
    uint32_t magic;        // 0
    uint32_t version;      // 4
    volatile LONG seq;     // 8   odd while writing (seqlock)
    uint32_t flags;        // 12
    int64_t qpc;           // 16  QueryPerformanceCounter at last update
    int64_t qpcFreq;       // 24
    int32_t levelId;       // 32
    uint32_t tick;         // 36
    float tps;             // 40
    uint32_t resetCount;   // 44
    uint32_t resetTick;    // 48
    uint32_t eventCount;   // 52  total events ever written
    uint32_t attempt;      // 56
    uint32_t reserved;     // 60
    char levelName[64];    // 64  UTF-8, NUL terminated
    Event events[kMaxEvents]; // 128
};
#pragma pack(pop)

static_assert(sizeof(Event) == 8);
static_assert(offsetof(Shared, levelName) == 64);
static_assert(offsetof(Shared, events) == 128);

Shared* g_shm = nullptr;
HANDLE g_mapping = nullptr;

void openShared() {
    if (g_shm) return;
    g_mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
                                   sizeof(Shared), L"Local\\SYNC_GD_Bridge_v1");
    if (!g_mapping) {
        log::error("SYNC Bridge: CreateFileMapping failed ({})", GetLastError());
        return;
    }
    g_shm = static_cast<Shared*>(MapViewOfFile(g_mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Shared)));
    if (!g_shm) {
        log::error("SYNC Bridge: MapViewOfFile failed ({})", GetLastError());
        return;
    }
    std::memset(g_shm, 0, sizeof(Shared));
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    g_shm->qpcFreq = f.QuadPart;
    g_shm->tps = kTps;
    g_shm->version = kVersion;
    g_shm->magic = kMagic;
}

// Seqlock writer helpers.
struct WriteScope {
    WriteScope() { if (g_shm) InterlockedIncrement(&g_shm->seq); }
    ~WriteScope() {
        if (!g_shm) return;
        LARGE_INTEGER now;
        QueryPerformanceCounter(&now);
        g_shm->qpc = now.QuadPart;
        InterlockedIncrement(&g_shm->seq);
    }
};

void setFlag(uint32_t flag, bool on) {
    if (on) g_shm->flags |= flag; else g_shm->flags &= ~flag;
}

void pushEvent(uint32_t tick, EventKind kind, int button = 0, bool down = false, bool p2 = false) {
    Event& e = g_shm->events[g_shm->eventCount % kMaxEvents];
    e.tick = tick;
    e.kind = kind;
    e.button = static_cast<uint8_t>(button);
    e.down = down ? 1 : 0;
    e.player2 = p2 ? 1 : 0;
    g_shm->eventCount++;
}

} // namespace

$on_mod(Loaded) {
    openShared();
}

class $modify(SyncPlayLayer, PlayLayer) {
    bool init(GJGameLevel* level, bool dontCreateObjects) {
        if (!PlayLayer::init(level, dontCreateObjects)) return false;
        if (!g_shm) return true;
        WriteScope w;
        g_shm->levelId = level ? level->m_levelID.value() : 0;
        std::memset(g_shm->levelName, 0, sizeof(g_shm->levelName));
        if (level) {
            std::strncpy(g_shm->levelName, level->m_levelName.c_str(), sizeof(g_shm->levelName) - 1);
        }
        g_shm->flags = FlagInLevel;
        setFlag(FlagPractice, m_isPracticeMode);
        setFlag(FlagPlatformer, m_isPlatformer);
        g_shm->tick = m_gameState.m_currentProgress;
        g_shm->attempt = 0;
        pushEvent(g_shm->tick, EventLevelStart);
        return true;
    }

    void resetLevel() {
        PlayLayer::resetLevel();
        if (!g_shm) return;
        WriteScope w;
        g_shm->tick = m_gameState.m_currentProgress;
        g_shm->resetTick = g_shm->tick;
        g_shm->resetCount++;
        g_shm->attempt++;
        setFlag(FlagDead, false);
        setFlag(FlagCompleted, false);
        setFlag(FlagPractice, m_isPracticeMode);
        pushEvent(g_shm->tick, EventReset);
    }

    void destroyPlayer(PlayerObject* player, GameObject* object) {
        PlayLayer::destroyPlayer(player, object);
        if (!g_shm || !player || !player->m_isDead) return;
        if (g_shm->flags & FlagDead) return;
        WriteScope w;
        setFlag(FlagDead, true);
        pushEvent(m_gameState.m_currentProgress, EventDeath);
    }

    void levelComplete() {
        PlayLayer::levelComplete();
        if (!g_shm) return;
        WriteScope w;
        setFlag(FlagCompleted, true);
        pushEvent(m_gameState.m_currentProgress, EventComplete);
    }

    void togglePracticeMode(bool practiceMode) {
        PlayLayer::togglePracticeMode(practiceMode);
        if (!g_shm) return;
        WriteScope w;
        setFlag(FlagPractice, practiceMode);
    }

    void pauseGame(bool unfocused) {
        PlayLayer::pauseGame(unfocused);
        if (!g_shm) return;
        WriteScope w;
        setFlag(FlagPaused, true);
    }

    void resume() {
        PlayLayer::resume();
        if (!g_shm) return;
        WriteScope w;
        setFlag(FlagPaused, false);
    }

    void onQuit() {
        if (g_shm) {
            WriteScope w;
            g_shm->flags = 0;
        }
        PlayLayer::onQuit();
    }
};

class $modify(SyncGameLayer, GJBaseGameLayer) {
    void processCommands(float dt, bool isHalfTick, bool isLastTick) {
        GJBaseGameLayer::processCommands(dt, isHalfTick, isLastTick);
        if (!g_shm || !typeinfo_cast<PlayLayer*>(this)) return;
        WriteScope w;
        g_shm->tick = m_gameState.m_currentProgress;
        setFlag(FlagPractice, m_isPracticeMode);
        setFlag(FlagPaused, false);
    }

    void handleButton(bool down, int button, bool isPlayer1) {
        GJBaseGameLayer::handleButton(down, button, isPlayer1);
        if (!g_shm || !typeinfo_cast<PlayLayer*>(this)) return;
        bool p2 = !isPlayer1 && m_levelSettings && m_levelSettings->m_twoPlayerMode && m_gameState.m_isDualMode;
        uint32_t progress = m_gameState.m_currentProgress;
        WriteScope w;
        // Same convention as zBot: an input belongs to the tick just processed.
        pushEvent(progress > 0 ? progress - 1 : 0, EventInput, button, down, p2);
    }
};
