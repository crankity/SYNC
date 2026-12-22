using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Sync
{
    // Glue between the bridge, the recorder and the lane. Follows the game's simulation
    // frame, judges the player's own clicks against the loaded replay, and never sends
    // input to the game.
    internal sealed class Session : IDisposable
    {
        // Hard jumps in GD survive only a few ms either side, far tighter than osu!mania's windows,
        // so PERFECT means within two physics steps of the recorded click.
        public const double PerfectMs = 8.4, GreatMs = 22, GoodMs = 45, MehMs = 120;
        private const double StaleAfter = 0.5;      // seconds without telemetry => game idle (paused/minimized)
        private const double MaxExtrapolate = 0.04; // never run the lane more than 40 ms past the last packet

        private readonly Settings settings;
        private readonly BridgeReader reader;
        private readonly Func<double> now;
        private readonly List<BridgeEvent> events = new List<BridgeEvent>();
        public readonly Recorder Recorder;

        // Connection / level state
        public LinkStatus Status { get; private set; }
        public bool InLevel { get; private set; }
        public int LevelId { get; private set; }
        public string LevelName { get; private set; }
        public uint Flags { get; private set; }
        public bool Completed { get; private set; }
        public bool GameIdle { get; private set; }
        public string Title = "";

        // Timeline
        public double DisplayTick;
        public double Tps = Protocol.NativeTps;
        public double DisplayLead;      // seconds until a frame drawn now is actually seen (set by the window)

        // Where to draw: the moment the picture reaches the screen, not the moment it is drawn.
        public double RenderTick { get { return DisplayTick + (Demo || (active && !Completed && !GameIdle) ? DisplayLead * Tps : 0); } }
        public int StartFrame { get; private set; }   // where the current attempt began (start position)
        private double lastFrame, lastFrameAt, lastEventAt;
        private bool active, snapNext;

        // Start position alignment
        private Track replayTrack;               // positions of the run behind the loaded replay
        private Track live = new Track();        // positions of the current run
        private bool liveFromStart;              // 'live' began at the level start, so its frames are true
        private int rawStart, frameOffset;       // bridge's start frame, and what to add to its frames
        private bool aligned;                    // the start position was found in replayTrack
        private bool calibrate;                  // attached mid-attempt: align on the next position
        private Track unsavedTrack;              // belongs to a take whose saving failed

        // Cues & judging
        public Chart Chart;
        public string ChartPath;
        public bool JumpHeld;
        public int Combo, MaxCombo;
        private readonly int[] counts = new int[6];
        private int judgedCount;
        private double weightSum;
        private int missCursor;

        public Judgement LastJudge = Judgement.None;
        public double LastDeltaMs;
        public double LastJudgeAt;
        public string Toast;
        public double ToastAt;
        public double ToastSeconds = 4;

        // Demo mode
        public bool Demo;
        private double demoStart;

        public Session(Settings settings) : this(settings, new BridgeReader(), null) { }

        public Session(Settings settings, BridgeReader reader, Func<double> clock)
        {
            this.settings = settings;
            this.reader = reader;
            now = clock ?? DefaultClock;
            Recorder = new Recorder();
            LevelName = "";
        }

        private static double DefaultClock() { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; }
        public double Now { get { return now(); } }

        public bool Connected { get { return Status == LinkStatus.Connected; } }
        // The running game still has an older mod loaded: it was updated on disk but GD wasn't restarted.
        public bool NeedsGameRestart { get { return Connected && !Demo && reader.BridgeBuild < Protocol.CurrentBuild; } }
        public bool Practice { get { return (Flags & Protocol.FlagPractice) != 0; } }
        public bool Paused { get { return (Flags & Protocol.FlagPaused) != 0; } }
        public bool Dead { get { return (Flags & Protocol.FlagDead) != 0; } }
        public bool CuesHidden { get { return settings.PracticeOnly && !Demo && InLevel && !Practice; } }

        public double Accuracy { get { return judgedCount == 0 ? 100.0 : weightSum / judgedCount * 100.0; } }
        public int Count(Judgement j) { return counts[(int)j]; }

        public void ShowToast(string text, double seconds = 4)
        {
            Toast = text;
            ToastAt = now();
            ToastSeconds = seconds;
        }

        // Called once per rendered frame. Reads only new bridge events.
        public void Update()
        {
            if (Demo) { UpdateDemo(); return; }

            Status = reader.Poll(events);
            double t = now();

            if (reader.LostEvents > 0)
            {
                bool wasRec = Recorder.State == RecorderState.Recording;
                Recorder.StopOnDataLoss(reader.LostEvents);
                if (wasRec) { ShowToast(Recorder.LastError, 8); AfterSave(); }
                snapNext = true;
            }

            if (reader.GameExited || reader.GameRestarted)
            {
                if (Recorder.State == RecorderState.Recording)
                {
                    Recorder.Stop(reader.GameExited ? "game exited" : "game restarted");
                    ReportStop();
                }
                KeepLiveTrack();
                LeaveLevel();
            }

            if (events.Count > 0) lastEventAt = t;
            for (int i = 0; i < events.Count; i++) Handle(events[i]);

            // Paused or minimized game: process alive, telemetry quiet. Not an exit.
            GameIdle = Connected && InLevel && t - lastEventAt > StaleAfter;
            if (!Connected) { InLevel = false; JumpHeld = false; }

            UpdateDisplayTick(t);
            MarkMisses();
        }

        private void Handle(BridgeEvent e)
        {
            AlignFrame(ref e);
            bool wasRecording = Recorder.State == RecorderState.Recording;
            Recorder.OnEvent(e);
            if (wasRecording && Recorder.State != RecorderState.Recording) ReportStop();

            switch (e.Type)
            {
                case BridgeEventType.LevelInit:
                    Observe(e, true);
                    break;

                case BridgeEventType.State:
                    Observe(e, false);
                    break;

                case BridgeEventType.Reset:
                    Completed = false;
                    Observe(e, true);
                    OnReset((int)e.Frame, e.AttemptStart);
                    break;

                case BridgeEventType.PracticeChanged:
                    Observe(e, false);
                    break;

                case BridgeEventType.Input:
                    if (e.Button != Protocol.JumpButton || e.PlayerTwo || e.Down == JumpHeld) break;
                    JumpHeld = e.Down;
                    if (e.Down) Judge((int)e.Frame);
                    break;

                case BridgeEventType.Complete:
                    Completed = true;
                    KeepLiveTrack();
                    Observe(e, false);
                    break;

                case BridgeEventType.Quit:
                    KeepLiveTrack();
                    LeaveLevel();
                    break;
            }
        }

        // Level and attempt bookkeeping, then puts the event on the replay's own timeline.
        private void AlignFrame(ref BridgeEvent e)
        {
            if (e.Type == BridgeEventType.LevelInit) { KeepLiveTrack(); EnterLevel(e); }
            else if (e.Type == BridgeEventType.State && (!InLevel || e.LevelId != LevelId || e.LevelName != LevelName))
            {
                EnterLevel(e); // attached mid-level
                calibrate = true;
            }

            bool newAttempt = e.Type == BridgeEventType.Reset && e.AttemptStart;
            if (newAttempt) { KeepLiveTrack(); BeginAttempt(e); }
            else if (calibrate && e.HasX && e.Active)
            {
                calibrate = false;
                frameOffset = OffsetFor(e);
            }
            e.Frame = (uint)Math.Max(0, (int)e.Frame + frameOffset);

            if (!e.HasX || !liveFromStart) return;
            if (e.Type == BridgeEventType.Reset)
            {
                if (!newAttempt) live.TrimAt((int)e.Frame); // checkpoint: drop the failed part
                live.Add((int)e.Frame, e.X);
            }
            else if (e.Type == BridgeEventType.State && e.Active) live.Add((int)e.Frame, e.X);
        }

        private int OffsetFor(BridgeEvent e)
        {
            int f = 0;
            aligned = replayTrack != null && e.HasX && replayTrack.TryFind(e.X, (int)e.Frame, out f);
            return aligned ? f - (int)e.Frame : 0;
        }

        // A run from the level start teaches positions to a replay that has none, or only part.
        private void KeepLiveTrack()
        {
            if (!liveFromStart || live.Count < 30 || Chart == null || ChartPath == null) return;
            if (replayTrack != null && replayTrack.LastFrame >= live.LastFrame) return;
            replayTrack = live.Clone();
            try { replayTrack.Save(ChartPath); } catch (Exception) { }
        }

        private void Observe(BridgeEvent e, bool snap)
        {
            Flags = e.Flags;
            if (e.Tps > 1) Tps = e.Tps;
            lastFrame = e.Frame;
            lastFrameAt = now() - e.Age;
            active = e.Active;
            if (snap) snapNext = true;
        }

        private void EnterLevel(BridgeEvent e)
        {
            InLevel = true;
            Completed = false;
            LevelId = e.LevelId;
            LevelName = e.LevelName ?? "";
            Title = LevelName.Length > 0 ? LevelName : ("Level " + LevelId);
            JumpHeld = false;
            Combo = MaxCombo = 0;
            LastJudge = Judgement.None;
            StartFrame = rawStart = frameOffset = 0;
            live = new Track();
            liveFromStart = calibrate = false;
            LoadChartForLevel();
            if (Chart != null) missCursor = Chart.LowerBound(e.Frame); // attached mid-level: earlier notes aren't misses
        }

        // A new attempt from the level start or from a start position. The same replay normally
        // serves both; look again only when the start moved or nothing usable is loaded.
        private void BeginAttempt(BridgeEvent e)
        {
            int raw = e.Frame <= 1 ? 0 : (int)e.Frame;
            bool moved = raw != rawStart;
            rawStart = StartFrame = raw;
            calibrate = false;
            frameOffset = 0;
            live = new Track();
            liveFromStart = raw == 0;
            if (moved) LoadChartForLevel();
            if (raw == 0) return;
            frameOffset = OffsetFor(e);
            int frame = StartFrame = Math.Max(0, raw + frameOffset);
            if (!moved || CuesHidden) return;
            double sec = frame / Tps;
            string at = "Start pos at " + (int)(sec / 60) + ":" + (sec % 60).ToString("00.0");
            int left = Chart == null ? 0 : Chart.Notes.Count - Chart.LowerBound(frame);
            ShowToast(left > 0 ? at + " \u00B7 " + left + " clicks from here"
                    + (!aligned ? "\nTiming is approximate until you play once from the level start" : "")
                : Chart != null ? at + " is past the end of this replay" : at + " \u00B7 no replay for this level", 4);
        }

        private void LeaveLevel()
        {
            InLevel = false;
            JumpHeld = false;
            Completed = false;
            Chart = null;
            ChartPath = null;
            Title = "";
            ResetJudging();
        }

        // Cues only for a replay whose level ID and name both match, or, on start positions,
        // a replay of the same level under its plain name.
        public void LoadChartForLevel()
        {
            string path;
            var r = ReplayStore.FindFor(LevelId, LevelName, StartFrame, out path);
            Recorder.BaseReplay = r;
            Chart = r != null ? Chart.FromReplay(r) : null;
            ChartPath = path;
            replayTrack = r != null ? Track.Load(path) : null;
            ResetJudging();
        }

        private void UpdateDisplayTick(double t)
        {
            double est = lastFrame;
            if (active && !Completed) est += Math.Min(Math.Max(0, t - lastFrameAt), MaxExtrapolate) * Tps;
            if (snapNext || est < DisplayTick - Tps * 0.0125) { DisplayTick = est; snapNext = false; }
            else if (est > DisplayTick) DisplayTick = est;
        }

        // ---------------- Recording ----------------

        public void ToggleRecord()
        {
            switch (Recorder.State)
            {
                case RecorderState.Idle:
                    if (Recorder.Arm(Connected))
                        ShowToast(Practice && InLevel
                            ? "Armed. Restart the level (practice) to start recording."
                            : "Armed. Enter practice mode at the start of the level to record.", 6);
                    else ShowToast(Recorder.LastError, 6);
                    break;
                case RecorderState.Armed:
                    Recorder.Disarm();
                    ShowToast("Recording disarmed");
                    break;
                case RecorderState.Recording:
                    Recorder.Stop("stopped");
                    ReportStop();
                    break;
            }
        }

        public void RetrySave()
        {
            if (Recorder.PendingReplay == null) { ShowToast("Nothing waiting to be saved"); return; }
            if (Recorder.RetryPendingSave()) { ShowToast("Saved " + System.IO.Path.GetFileName(Recorder.LastSavedPath)); AfterSave(); }
            else ShowToast(Recorder.LastError, 8);
        }

        private string lastReportedPath;

        private void ReportStop()
        {
            SaveTakeTrack();
            if (Recorder.PendingReplay == null && Recorder.LastSavedPath != null && Recorder.LastSavedPath != lastReportedPath)
            {
                lastReportedPath = Recorder.LastSavedPath;
                ShowToast(Recorder.LastError ?? ("Saved " + Recorder.Count + " inputs: " + System.IO.Path.GetFileName(Recorder.LastSavedPath)), 6);
                AfterSave();
            }
            else if (Recorder.LastError != null) ShowToast(Recorder.LastError, 8);
        }

        private string lastTrackedPath;

        // Saves the positions behind a new recording next to it.
        private void SaveTakeTrack()
        {
            // A take from a start position was patched into the loaded replay, on that replay's timeline.
            Track take = unsavedTrack ?? (liveFromStart ? live : replayTrack);
            if (take != null) take = take.Clone();
            if (Recorder.PendingReplay != null) { unsavedTrack = take; return; }
            if (Recorder.LastSavedPath == null || Recorder.LastSavedPath == lastTrackedPath) return;
            lastTrackedPath = Recorder.LastSavedPath;
            unsavedTrack = null;
            if (take == null || take.Count == 0) return;
            try { take.Save(Recorder.LastSavedPath); } catch (Exception) { }
        }

        private void AfterSave()
        {
            SaveTakeTrack();
            if (!InLevel) return;
            LoadChartForLevel();
            if (Chart != null) missCursor = Chart.LowerBound(DisplayTick);
        }

        public void Import(string path)
        {
            string err;
            var m = GdrImport.Load(path, out err);
            if (m == null) { ShowToast(err, 6); return; }

            var replay = new Replay();
            if (InLevel && (m.LevelId == 0 || m.LevelId == LevelId))
            {
                replay.LevelId = LevelId;
                replay.LevelName = LevelName;
            }
            else
            {
                replay.LevelId = m.LevelId;
                replay.LevelName = m.LevelName.Length > 0 ? m.LevelName : System.IO.Path.GetFileNameWithoutExtension(path);
            }
            m.Inputs.Sort(delegate(InputEv a, InputEv b) { return a.Frame.CompareTo(b.Frame); });
            replay.Inputs = m.Inputs;
            try
            {
                string saved = ReplayStore.Save(replay, DateTime.Now);
                ShowToast("Imported " + replay.Inputs.Count + " inputs for " + replay.LevelName, 6);
                if (InLevel && replay.LevelId == LevelId && replay.LevelName == LevelName) LoadChartForLevel();
                else ChartPathHint = saved;
            }
            catch (Exception ex) { ShowToast("Import failed: " + ex.Message, 6); }
        }

        public string ChartPathHint;

        // ---------------- Judging ----------------

        private int WindowTicks { get { return (int)Math.Ceiling(MehMs / 1000.0 * Tps); } }

        private void Judge(int frame)
        {
            if (Chart == null || CuesHidden) return;
            int window = WindowTicks;
            Note best = null;
            int bestDist = int.MaxValue;
            for (int i = Chart.LowerBound(frame - window); i < Chart.Notes.Count; i++)
            {
                var n = Chart.Notes[i];
                if (n.Tick > frame + window) break;
                if (n.Judge != Judgement.None) continue;
                int dist = Math.Abs(n.Tick - frame);
                if (dist < bestDist) { best = n; bestDist = dist; }
            }
            if (best == null) return;

            double deltaMs = (frame - best.Tick) / Tps * 1000.0;
            double a = Math.Abs(deltaMs);
            SetJudge(best, a <= PerfectMs ? Judgement.Perfect : a <= GreatMs ? Judgement.Great : a <= GoodMs ? Judgement.Good : Judgement.Meh);
            if (IsIsolated(best)) Timing.Add(deltaMs);
            Combo++;
            if (Combo > MaxCombo) MaxCombo = Combo;
            LastJudge = best.Judge;
            LastDeltaMs = deltaMs;
            LastJudgeAt = now();
        }

        // In fast click patterns it is unclear which note a click was meant for, so timing is
        // measured only on notes with nothing else inside the hit window.
        private bool IsIsolated(Note n)
        {
            int i = Chart.LowerBound(n.Tick), gap = WindowTicks * 2;
            return (i == 0 || n.Tick - Chart.Notes[i - 1].Tick > gap)
                && (i + 1 >= Chart.Notes.Count || Chart.Notes[i + 1].Tick - n.Tick > gap);
        }

        public readonly TimingStats Timing = new TimingStats();

        // Advances a cursor; amortised O(1) per frame instead of scanning the chart.
        private void MarkMisses()
        {
            if (Chart == null || CuesHidden || Completed || !InLevel && !Demo) return;
            double limit = DisplayTick - WindowTicks;
            var notes = Chart.Notes;
            while (missCursor < notes.Count && notes[missCursor].Tick < limit)
            {
                var n = notes[missCursor];
                if (n.Judge == Judgement.None)
                {
                    SetJudge(n, Judgement.Miss);
                    Combo = 0;
                    LastJudge = Judgement.Miss;
                    LastDeltaMs = 0;
                    LastJudgeAt = now();
                }
                missCursor++;
            }
        }

        private void SetJudge(Note n, Judgement j)
        {
            if (n.Judge != Judgement.None) Uncount(n.Judge);
            n.Judge = j;
            if (j != Judgement.None)
            {
                counts[(int)j]++;
                judgedCount++;
                weightSum += Weight(j);
            }
        }

        private void Uncount(Judgement j)
        {
            counts[(int)j]--;
            judgedCount--;
            weightSum -= Weight(j);
        }

        // Respawn at frame F: notes from F onward become playable again (event-driven, not per frame).
        // A new attempt also clears the score, and starts counting misses at its own start frame.
        private void OnReset(int f, bool newAttempt)
        {
            JumpHeld = false;
            Combo = 0;
            LastJudge = Judgement.None;
            if (Chart == null) return;
            if (newAttempt) { ResetJudging(); missCursor = Chart.LowerBound(f); return; }
            int idx = Chart.LowerBound(f);
            for (int i = idx; i < Chart.Notes.Count; i++)
            {
                var n = Chart.Notes[i];
                if (n.Judge != Judgement.None) { Uncount(n.Judge); n.Judge = Judgement.None; }
            }
            missCursor = idx;
        }

        private void ResetJudging()
        {
            Array.Clear(counts, 0, counts.Length);
            judgedCount = 0;
            weightSum = 0;
            missCursor = 0;
            Combo = 0;
            if (Chart != null) foreach (var n in Chart.Notes) n.Judge = Judgement.None;
        }

        private static double Weight(Judgement j)
        {
            switch (j)
            {
                case Judgement.Perfect: return 1.0;
                case Judgement.Great: return 0.9;
                case Judgement.Good: return 0.66;
                case Judgement.Meh: return 0.33;
                default: return 0;
            }
        }

        // ---------------- Demo mode ----------------

        public void StartDemo()
        {
            Demo = true;
            var rnd = new Random(7);
            var inputs = new List<InputEv>();
            double beat = 60.0 / 150.0 * 240.0;
            double t = 240 * 2;
            while (t < 240 * 60)
            {
                int r = rnd.Next(10);
                int tick = (int)t;
                if (r < 6) { inputs.Add(new InputEv(tick, true)); inputs.Add(new InputEv(tick + 12, false)); t += beat * (r < 3 ? 0.5 : 1); }
                else if (r < 8) { inputs.Add(new InputEv(tick, true)); inputs.Add(new InputEv(tick + (int)(beat * 1.5), false)); t += beat * 2; }
                else t += beat;
            }
            Chart = Chart.FromInputs(inputs, 240f);
            Title = "Demo (Space / Z / X to click)";
            Tps = 240;
            ResetJudging();
            LastJudge = Judgement.None;
            JumpHeld = false;
            demoStart = now();
            DisplayTick = 0;
        }

        public void StopDemo()
        {
            Demo = false;
            LeaveLevel();
        }

        public void DemoInput(bool down)
        {
            if (!Demo || down == JumpHeld) return;
            JumpHeld = down;
            if (down) Judge((int)DisplayTick);
        }

        private void UpdateDemo()
        {
            DisplayTick = (now() - demoStart) * 240.0;
            MarkMisses();
            if (Chart != null && DisplayTick > Chart.LastTick + 480)
            {
                double acc = Accuracy;
                StopDemo();
                ShowToast("Demo finished: " + acc.ToString("0.00") + "%");
            }
        }

        // Closing the guide saves an active take.
        public void Shutdown()
        {
            if (Recorder.State == RecorderState.Recording) { Recorder.Stop("guide closed"); SaveTakeTrack(); }
            KeepLiveTrack();
        }

        public void Dispose()
        {
            reader.Dispose();
        }
    }
}
