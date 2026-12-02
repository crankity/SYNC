using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Sync
{
    // Must match the Shared struct in bridge/src/main.cpp.
    internal static class ShmLayout
    {
        public const string Name = "Local\\SYNC_GD_Bridge_v1";
        public const uint Magic = 0x434E5953;
        public const int MaxEvents = 512;
        public const int HeaderSize = 128;
        public const int Size = HeaderSize + MaxEvents * 8;

        public const int OffMagic = 0, OffVersion = 4, OffSeq = 8, OffFlags = 12, OffQpc = 16, OffQpcFreq = 24,
            OffLevelId = 32, OffTick = 36, OffTps = 40, OffResetCount = 44, OffResetTick = 48,
            OffEventCount = 52, OffAttempt = 56, OffLevelName = 64, OffEvents = 128;

        public const uint FlagInLevel = 1, FlagPractice = 2, FlagDead = 4, FlagPaused = 8, FlagPlatformer = 16, FlagCompleted = 32;
    }

    internal enum EventKind : byte { Input = 0, Reset = 1, Death = 2, Complete = 3, LevelStart = 4 }

    internal struct GameEvent
    {
        public uint Tick;
        public EventKind Kind;
        public byte Button;
        public bool Down;
        public bool Player2;
    }

    internal sealed class GameSnapshot
    {
        public bool Connected;
        public uint Flags;
        public long Qpc;
        public long QpcFreq;
        public int LevelId;
        public uint Tick;
        public float Tps = 240f;
        public uint ResetCount;
        public uint ResetTick;
        public uint Attempt;
        public string LevelName = "";

        public bool InLevel { get { return Connected && (Flags & ShmLayout.FlagInLevel) != 0; } }
        public bool Practice { get { return (Flags & ShmLayout.FlagPractice) != 0; } }
        public bool Dead { get { return (Flags & ShmLayout.FlagDead) != 0; } }
        public bool Paused { get { return (Flags & ShmLayout.FlagPaused) != 0; } }
        public bool Completed { get { return (Flags & ShmLayout.FlagCompleted) != 0; } }
        public bool Platformer { get { return (Flags & ShmLayout.FlagPlatformer) != 0; } }

        public GameSnapshot Clone() { return (GameSnapshot)MemberwiseClone(); }
    }

    // Reads the SYNC Bridge mod's shared memory without blocking the game (seqlock reader).
    internal sealed class GameLink : IDisposable
    {
        private IntPtr mapping = IntPtr.Zero;
        private IntPtr view = IntPtr.Zero;
        private readonly byte[] buf = new byte[ShmLayout.Size];
        private uint lastEventCount;
        private bool primed;
        private long nextOpenAttempt;
        private long nextProcessCheck;

        public bool Read(GameSnapshot snap, List<GameEvent> newEvents)
        {
            newEvents.Clear();
            long now = Stopwatch.GetTimestamp();

            if (view == IntPtr.Zero)
            {
                if (now < nextOpenAttempt) { snap.Connected = false; return false; }
                nextOpenAttempt = now + Stopwatch.Frequency; // retry once a second
                if (!TryOpen()) { snap.Connected = false; return false; }
            }

            // Our own handle keeps the mapping alive after GD exits, so check the process too.
            if (now >= nextProcessCheck)
            {
                nextProcessCheck = now + Stopwatch.Frequency * 2;
                if (!GameRunning()) { Close(); snap.Connected = false; return false; }
            }

            bool ok = false;
            for (int attempt = 0; attempt < 8 && !ok; attempt++)
            {
                int s1 = Marshal.ReadInt32(view, ShmLayout.OffSeq);
                if ((s1 & 1) != 0) continue;
                Marshal.Copy(view, buf, 0, ShmLayout.Size);
                Thread_MemoryBarrier();
                int s2 = Marshal.ReadInt32(view, ShmLayout.OffSeq);
                ok = s1 == s2;
            }
            if (!ok) return snap.Connected; // keep previous snapshot this frame

            if (BitConverter.ToUInt32(buf, ShmLayout.OffMagic) != ShmLayout.Magic) { snap.Connected = false; return false; }

            snap.Connected = true;
            snap.Flags = BitConverter.ToUInt32(buf, ShmLayout.OffFlags);
            snap.Qpc = BitConverter.ToInt64(buf, ShmLayout.OffQpc);
            snap.QpcFreq = BitConverter.ToInt64(buf, ShmLayout.OffQpcFreq);
            snap.LevelId = BitConverter.ToInt32(buf, ShmLayout.OffLevelId);
            snap.Tick = BitConverter.ToUInt32(buf, ShmLayout.OffTick);
            float tps = BitConverter.ToSingle(buf, ShmLayout.OffTps);
            snap.Tps = tps > 1f ? tps : 240f;
            snap.ResetCount = BitConverter.ToUInt32(buf, ShmLayout.OffResetCount);
            snap.ResetTick = BitConverter.ToUInt32(buf, ShmLayout.OffResetTick);
            snap.Attempt = BitConverter.ToUInt32(buf, ShmLayout.OffAttempt);
            int nameLen = 0;
            while (nameLen < 64 && buf[ShmLayout.OffLevelName + nameLen] != 0) nameLen++;
            snap.LevelName = Encoding.UTF8.GetString(buf, ShmLayout.OffLevelName, nameLen);

            uint count = BitConverter.ToUInt32(buf, ShmLayout.OffEventCount);
            if (!primed || count < lastEventCount) { lastEventCount = count; primed = true; }
            if (count - lastEventCount > ShmLayout.MaxEvents) lastEventCount = count - ShmLayout.MaxEvents;
            for (uint i = lastEventCount; i != count; i++)
            {
                int off = ShmLayout.OffEvents + (int)(i % ShmLayout.MaxEvents) * 8;
                var e = new GameEvent
                {
                    Tick = BitConverter.ToUInt32(buf, off),
                    Kind = (EventKind)buf[off + 4],
                    Button = buf[off + 5],
                    Down = buf[off + 6] != 0,
                    Player2 = buf[off + 7] != 0
                };
                newEvents.Add(e);
            }
            lastEventCount = count;
            return true;
        }

        private static void Thread_MemoryBarrier() { System.Threading.Thread.MemoryBarrier(); }

        private static bool GameRunning()
        {
            Process[] ps = Process.GetProcessesByName("GeometryDash");
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        }

        private bool TryOpen()
        {
            mapping = Native.OpenFileMapping(Native.FILE_MAP_READ, false, ShmLayout.Name);
            if (mapping == IntPtr.Zero) return false;
            view = Native.MapViewOfFile(mapping, Native.FILE_MAP_READ, 0, 0, new UIntPtr((uint)ShmLayout.Size));
            if (view == IntPtr.Zero) { Native.CloseHandle(mapping); mapping = IntPtr.Zero; return false; }
            primed = false;
            return true;
        }

        private void Close()
        {
            if (view != IntPtr.Zero) Native.UnmapViewOfFile(view);
            if (mapping != IntPtr.Zero) Native.CloseHandle(mapping);
            view = IntPtr.Zero;
            mapping = IntPtr.Zero;
        }

        public void Dispose() { Close(); }
    }
}
