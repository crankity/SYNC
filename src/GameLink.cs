using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

namespace Sync
{
    internal enum LinkStatus
    {
        NoBridge,          // mapping not found (game or bridge not running)
        Connected,
        IncompatibleVersion
    }

    // Reads the bridge's event ring. Single reader, never writes to the mapping.
    internal sealed class BridgeReader : IDisposable
    {
        private readonly string mappingName;
        private readonly Func<int, bool> isProcessAlive;
        private readonly Func<double> now;

        private MemoryMappedFile mmf;
        private MemoryMappedViewAccessor view;
        private readonly byte[] slotBuf = new byte[Protocol.SlotSize];   // reused for every event
        private readonly byte[] nameBytes = new byte[Protocol.LevelNameSize];
        private ulong cursor;            // last consumed sequence
        private int pid;
        private double nextRetry;
        private double nextPidCheck;

        // The clock behind the bridge's timestamps (replaceable in tests).
        public Func<uint> StampNow = () => unchecked((uint)Stopwatch.GetTimestamp());
        public double StampFrequency = Stopwatch.Frequency;

        public LinkStatus Status { get; private set; }
        public int GamePid { get { return pid; } }
        public uint BridgeBuild { get; private set; }
        public string LevelName { get; private set; }   // cached; decoded only when bytes change

        // Set by Poll; the caller handles them and they reset on the next Poll.
        public bool GameExited { get; private set; }     // the bridge's process is gone
        public bool GameRestarted { get; private set; }  // a new game process took over the mapping
        public ulong LostEvents { get; private set; }    // > 0: ring overflowed, events were lost

        public BridgeReader() : this(Protocol.MappingName, null, null) { }

        public BridgeReader(string mappingName, Func<int, bool> isProcessAlive, Func<double> clock)
        {
            this.mappingName = mappingName;
            this.isProcessAlive = isProcessAlive ?? DefaultAlive;
            now = clock ?? DefaultClock;
            LevelName = "";
        }

        private static double DefaultClock() { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; }

        private static bool DefaultAlive(int p)
        {
            try
            {
                using (var proc = Process.GetProcessById(p)) return !proc.HasExited;
            }
            catch (Exception) { return false; }
        }

        // Appends new events to 'output' (cleared first). Cheap when nothing changed:
        // one header read per call.
        public LinkStatus Poll(List<BridgeEvent> output)
        {
            output.Clear();
            GameExited = false;
            GameRestarted = false;
            LostEvents = 0;
            double t = now();

            if (view == null)
            {
                if (t < nextRetry) return Status = LinkStatus.NoBridge;
                nextRetry = t + 1.0;
                if (!TryOpen()) return Status = LinkStatus.NoBridge;
            }

            uint magic = view.ReadUInt32(Protocol.HMagic);
            Thread.MemoryBarrier();
            if (magic != Protocol.Magic) return Status = LinkStatus.NoBridge; // being (re)initialised
            if (view.ReadUInt32(Protocol.HVersion) != Protocol.Version) return Status = LinkStatus.IncompatibleVersion;

            int headerPid = view.ReadInt32(Protocol.HPid);
            if (headerPid != pid)
            {
                // First attach or a new game process: start at the newest event, never replay history.
                if (pid != 0) GameRestarted = true;
                pid = headerPid;
                BridgeBuild = view.ReadUInt32(Protocol.HBuild);
                cursor = ReadPublished();
                nextPidCheck = t + 1.0;
                return Status = LinkStatus.Connected;
            }

            if (t >= nextPidCheck)
            {
                nextPidCheck = t + 1.0;
                if (!isProcessAlive(pid))
                {
                    GameExited = true;
                    Close();
                    pid = 0;
                    return Status = LinkStatus.NoBridge;
                }
            }

            ulong published = ReadPublished();
            if (published < cursor) cursor = published; // writer reset under the same pid
            if (published - cursor > Protocol.SlotCount)
            {
                LostEvents = published - cursor - Protocol.SlotCount;
                cursor = published;
                return Status = LinkStatus.Connected;
            }

            for (ulong s = cursor + 1; s <= published; s++)
            {
                long off = Protocol.SlotOffset(s);
                ulong s1 = view.ReadUInt64(off + Protocol.ESeq);
                Thread.MemoryBarrier();
                if (s1 != s)
                {
                    // 0 = being written (cannot happen before the header publish) or overwritten by a newer lap.
                    LostEvents = Math.Max(1UL, published - s + 1);
                    cursor = published;
                    break;
                }
                view.ReadArray(off, slotBuf, 0, Protocol.SlotSize);
                Thread.MemoryBarrier();
                ulong s2 = view.ReadUInt64(off + Protocol.ESeq);
                if (s2 != s || BitConverter.ToUInt64(slotBuf, Protocol.ESeq) != s)
                {
                    LostEvents = Math.Max(1UL, published - s + 1);
                    cursor = published;
                    break;
                }
                output.Add(Parse(s));
                cursor = s;
            }
            return Status = LinkStatus.Connected;
        }

        private ulong ReadPublished()
        {
            ulong v = view.ReadUInt64(Protocol.HPublishedSeq);
            Thread.MemoryBarrier();
            return v;
        }

        private BridgeEvent Parse(ulong seq)
        {
            var e = new BridgeEvent
            {
                Seq = seq,
                Type = (BridgeEventType)BitConverter.ToUInt32(slotBuf, Protocol.EType),
                Frame = BitConverter.ToUInt32(slotBuf, Protocol.EFrame),
                LevelId = BitConverter.ToInt32(slotBuf, Protocol.ELevelId),
                Flags = BitConverter.ToUInt32(slotBuf, Protocol.EFlags),
                Button = BitConverter.ToUInt32(slotBuf, Protocol.EButton),
                Down = BitConverter.ToUInt32(slotBuf, Protocol.EDown) != 0,
                Tps = BridgeBuild < Protocol.FirstBuildWithRealTps ? Protocol.NativeTps : BitConverter.ToDouble(slotBuf, Protocol.ETps)
            };
            e.HasX = BridgeBuild >= Protocol.FirstBuildWithX;
            if (e.HasX) e.X = BitConverter.ToSingle(slotBuf, Protocol.EX);
            if (BridgeBuild >= Protocol.CurrentBuild)
            {
                double age = unchecked(StampNow() - BitConverter.ToUInt32(slotBuf, Protocol.EStamp)) / StampFrequency;
                if (age < 0.25) e.Age = age;
            }
            UpdateName();
            e.LevelName = LevelName;
            return e;
        }

        private void UpdateName()
        {
            bool same = true;
            for (int i = 0; i < Protocol.LevelNameSize; i++)
            {
                byte b = slotBuf[Protocol.ELevelName + i];
                if (b != nameBytes[i]) { same = false; nameBytes[i] = b; }
            }
            if (same && LevelName != null) return;
            int len = 0;
            while (len < Protocol.LevelNameSize && nameBytes[len] != 0) len++;
            LevelName = Encoding.UTF8.GetString(nameBytes, 0, len);
        }

        private bool TryOpen()
        {
            try
            {
                mmf = MemoryMappedFile.OpenExisting(mappingName, MemoryMappedFileRights.Read);
                view = mmf.CreateViewAccessor(0, Protocol.MappingSize, MemoryMappedFileAccess.Read);
                pid = 0; // forces a cursor reset on the first read
                return true;
            }
            catch (FileNotFoundException) { Close(); return false; }
            catch (IOException) { Close(); return false; }
            catch (UnauthorizedAccessException) { Close(); return false; }
        }

        private void Close()
        {
            if (view != null) { view.Dispose(); view = null; }
            if (mmf != null) { mmf.Dispose(); mmf = null; }
        }

        public void Dispose() { Close(); }
    }
}
