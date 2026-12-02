namespace Sync
{
    // "Local\CircleGuide-v1" layout. Must match bridge/src/main.cpp.
    internal static class Protocol
    {
        public const string MappingName = "Local\\CircleGuide-v1";
        public const uint Magic = 0x31474343;
        public const uint Version = 1;

        public const int HeaderSize = 64;
        public const int SlotCount = 4096;
        public const int SlotSize = 128;
        public const long MappingSize = HeaderSize + (long)SlotCount * SlotSize;

        // Header offsets
        public const int HMagic = 0, HVersion = 4, HPid = 8, HBuild = 12, HPublishedSeq = 16;

        // Event offsets
        public const int ESeq = 0, EType = 8, EFrame = 12, ELevelId = 16, EFlags = 20, EButton = 24,
            EDown = 28, ETps = 32, ELevelName = 40, LevelNameSize = 88;

        public const uint FlagPractice = 1, FlagPaused = 2, FlagDead = 4, FlagPlatformer = 8,
            FlagActive = 16, FlagPlayerTwo = 64;

        public const uint JumpButton = 1;

        public static long SlotOffset(ulong seq)
        {
            return HeaderSize + (long)((seq - 1) % SlotCount) * SlotSize;
        }
    }

    internal enum BridgeEventType : uint
    {
        LevelInit = 1,
        State = 2,
        Reset = 3,
        Input = 4,
        Quit = 5,
        Complete = 6,
        PracticeChanged = 7
    }

    internal struct BridgeEvent
    {
        public ulong Seq;
        public BridgeEventType Type;
        public uint Frame;
        public int LevelId;
        public uint Flags;
        public uint Button;
        public bool Down;
        public double Tps;
        public string LevelName;   // cached string from the reader (no per-event allocation)

        public bool Practice { get { return (Flags & Protocol.FlagPractice) != 0; } }
        public bool Paused { get { return (Flags & Protocol.FlagPaused) != 0; } }
        public bool Dead { get { return (Flags & Protocol.FlagDead) != 0; } }
        public bool Active { get { return (Flags & Protocol.FlagActive) != 0; } }
        public bool PlayerTwo { get { return (Flags & Protocol.FlagPlayerTwo) != 0; } }
    }
}
