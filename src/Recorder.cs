using System;
using System.Collections.Generic;

namespace Sync
{
    internal enum RecorderState { Idle, Armed, Recording }

    // Practice recorder. Record arms it; the take starts when practice mode starts or resets
    // at frame 0/1. Checkpoint respawns trim the failed tail (zBot's rule). Only the input
    // timeline is stored: GD itself restores checkpoint physics.
    internal sealed class Recorder
    {
        private readonly List<InputEv> timeline = new List<InputEv>();
        private readonly Func<DateTime> clock;
        private bool held;
        private int levelId;
        private string levelName = "";

        public RecorderState State { get; private set; }
        public string LastError { get; private set; }
        public string LastSavedPath { get; private set; }
        public Replay PendingReplay { get; private set; }   // kept in memory when saving failed

        public int Count { get { return timeline.Count; } }
        public IList<InputEv> Timeline { get { return timeline; } }

        public Recorder() : this(null) { }
        public Recorder(Func<DateTime> clock) { this.clock = clock ?? (() => DateTime.Now); }

        // Refuses to arm without a working bridge connection.
        public bool Arm(bool bridgeConnected)
        {
            LastError = null;
            if (!bridgeConnected)
            {
                LastError = "Can't record: no bridge connection. Start Geometry Dash with SYNC Bridge installed.";
                return false;
            }
            if (State == RecorderState.Idle) State = RecorderState.Armed;
            return true;
        }

        public void Disarm()
        {
            if (State == RecorderState.Armed) State = RecorderState.Idle;
        }

        public void SetLevel(int id, string name)
        {
            levelId = id;
            levelName = name ?? "";
        }

        // Feed every bridge event, in order. Returns true when this event ended a take.
        public bool OnEvent(BridgeEvent e)
        {
            switch (e.Type)
            {
                case BridgeEventType.LevelInit:
                    if (State == RecorderState.Recording) Stop("level changed");
                    SetLevel(e.LevelId, e.LevelName);
                    return false;

                case BridgeEventType.Reset:
                    if (State == RecorderState.Armed && e.Practice && e.Frame <= 1) { StartTake(e, e.LevelName); return false; }
                    if (State == RecorderState.Recording)
                    {
                        if (e.Frame <= 1) { timeline.Clear(); held = false; }  // full restart clears the take
                        else TrimAt((int)e.Frame);
                    }
                    return false;

                case BridgeEventType.PracticeChanged:
                    if (e.Practice)
                    {
                        if (State == RecorderState.Armed && e.Frame <= 1) StartTake(e, e.LevelName);
                    }
                    else if (State == RecorderState.Recording)
                    {
                        Stop("left practice mode");
                        return true;
                    }
                    return false;

                case BridgeEventType.Input:
                    if (State != RecorderState.Recording || e.Button != Protocol.JumpButton || e.PlayerTwo) return false;
                    if (e.Down == held) return false; // duplicate consecutive state
                    held = e.Down;
                    Append((int)e.Frame, e.Down);
                    return false;

                case BridgeEventType.Complete:
                    if (State == RecorderState.Recording) { Stop("level completed"); return true; }
                    return false;

                case BridgeEventType.Quit:
                    if (State == RecorderState.Recording) { Stop("quit the level"); return true; }
                    return false;

                default:
                    // State telemetry, pause and death never stop recording.
                    return false;
            }
        }

        private void StartTake(BridgeEvent e, string name)
        {
            SetLevel(e.LevelId, name);
            timeline.Clear();
            held = false;
            LastError = null;
            State = RecorderState.Recording;
        }

        private void Append(int frame, bool down)
        {
            if (timeline.Count == 0 || timeline[timeline.Count - 1].Frame <= frame) timeline.Add(new InputEv(frame, down));
            else timeline.Insert(UpperBound(frame), new InputEv(frame, down)); // keep chronological
        }

        // Checkpoint respawn at frame F: keep Frame < F, drop Frame >= F, release a held button at F.
        public void TrimAt(int f)
        {
            int cut = LowerBound(f);
            if (cut < timeline.Count) timeline.RemoveRange(cut, timeline.Count - cut);
            if (timeline.Count > 0 && timeline[timeline.Count - 1].Down) timeline.Add(new InputEv(f, false));
            held = false;
        }

        private int LowerBound(int frame)
        {
            int lo = 0, hi = timeline.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (timeline[mid].Frame < frame) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        private int UpperBound(int frame)
        {
            int lo = 0, hi = timeline.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (timeline[mid].Frame <= frame) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        // Ends the take (if any) and saves it. Returns true when a file was written.
        public bool Stop(string reason)
        {
            if (State == RecorderState.Armed) { State = RecorderState.Idle; return false; }
            if (State != RecorderState.Recording) return false;
            State = RecorderState.Idle;
            LastError = null;

            if (timeline.Count == 0)
            {
                LastError = "Recording was empty (" + reason + "); nothing saved.";
                return false;
            }
            var replay = new Replay
            {
                LevelId = levelId,
                LevelName = levelName,
                Tps = Replay.SupportedTps,
                Inputs = new List<InputEv>(timeline)
            };
            return TrySave(replay, reason);
        }

        // Events were lost: stop with a clear error but keep what was captured.
        public bool StopOnDataLoss(ulong lost)
        {
            if (State != RecorderState.Recording) return false;
            bool saved = Stop("bridge events lost");
            string err = "Recording stopped: " + lost + " bridge event(s) were lost (buffer overflow). " +
                         (saved ? "The partial timeline was saved." : "The partial timeline could not be saved.");
            LastError = err;
            return saved;
        }

        public bool RetryPendingSave()
        {
            if (PendingReplay == null) return false;
            return TrySave(PendingReplay, "retry");
        }

        private bool TrySave(Replay replay, string reason)
        {
            try
            {
                LastSavedPath = ReplayStore.Save(replay, clock());
                PendingReplay = null;
                return true;
            }
            catch (Exception ex)
            {
                PendingReplay = replay;
                LastError = "Saving failed (" + reason + "): " + ex.Message + ". The recording is kept in memory; use Retry save.";
                return false;
            }
        }
    }
}
