using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Sync
{
    // Game logic for the lane: follows the game's physics tick, records the player's
    // clicks (zBot-style trimming on respawn), and judges clicks against the chart.
    // It never sends input to the game.
    internal sealed class Session
    {
        // Hit windows in milliseconds (osu!mania-like).
        public const double PerfectMs = 22, GreatMs = 45, GoodMs = 80, MehMs = 120;

        private readonly Settings settings;
        private readonly GameLink link = new GameLink();
        private readonly List<GameEvent> events = new List<GameEvent>();
        private readonly List<InputEv> recording = new List<InputEv>();

        public GameSnapshot Snap = new GameSnapshot();
        public Chart Chart;
        public string ChartKey;
        public string Title = "";
        public double DisplayTick;
        public bool JumpHeld;
        public Chart LastClear;
        public int Combo, MaxCombo;

        public Judgement LastJudge = Judgement.None;
        public double LastDeltaMs;
        public long LastJudgeAt;
        public string Toast;
        public long ToastAt;

        private uint lastResetCount;
        private bool haveLevel;

        // Demo mode: a generated chart and a simulated clock, no game needed.
        public bool Demo;
        private long demoStart;

        public Session(Settings s) { settings = s; }

        public float Tps { get { return Chart != null ? Chart.Tps : (Snap.Tps > 1 ? Snap.Tps : 240f); } }

        public bool CuesHidden
        {
            get { return settings.PracticeOnly && !Demo && Snap.InLevel && !Snap.Practice; }
        }

        public void ShowToast(string text)
        {
            Toast = text;
            ToastAt = Stopwatch.GetTimestamp();
        }

        public void Update()
        {
            if (Demo) { UpdateDemo(); return; }

            bool wasConnected = Snap.Connected;
            link.Read(Snap, events);
            if (!Snap.Connected)
            {
                if (wasConnected) { haveLevel = false; Chart = null; }
                return;
            }

            if (!Snap.InLevel)
            {
                haveLevel = false;
                JumpHeld = false;
                return;
            }

            string key = ChartStore.KeyFor(Snap.LevelId, Snap.LevelName);
            if (!haveLevel || key != ChartKey) EnterLevel(key);

            foreach (var e in events) HandleEvent(e);

            UpdateDisplayTick();
            MarkMisses();
        }

        private void EnterLevel(string key)
        {
            haveLevel = true;
            ChartKey = key;
            Title = string.IsNullOrEmpty(Snap.LevelName) ? key : Snap.LevelName;
            Chart = ChartStore.Load(key);
            recording.Clear();
            LastClear = null;
            Combo = MaxCombo = 0;
            LastJudge = Judgement.None;
            lastResetCount = Snap.ResetCount;
            DisplayTick = Snap.Tick;
            JumpHeld = false;
        }

        private void HandleEvent(GameEvent e)
        {
            switch (e.Kind)
            {
                case EventKind.LevelStart:
                    EnterLevel(ChartStore.KeyFor(Snap.LevelId, Snap.LevelName));
                    break;

                case EventKind.Input:
                    if (e.Button != 1 || e.Player2) break; // single lane: player 1 jump only
                    JumpHeld = e.Down;
                    recording.Add(new InputEv((int)e.Tick, e.Down));
                    if (e.Down) Judge((int)e.Tick);
                    break;

                case EventKind.Reset:
                    OnReset((int)e.Tick);
                    break;

                case EventKind.Death:
                    Combo = 0;
                    break;

                case EventKind.Complete:
                    OnComplete();
                    break;
            }
        }

        // zBot's rule: everything at or after the respawn tick is discarded, and a held
        // button is released at the respawn tick, so practice runs merge into one clean timeline.
        private void OnReset(int resetTick)
        {
            recording.RemoveAll(delegate(InputEv ev) { return ev.Tick >= resetTick; });
            if (recording.Count > 0 && recording[recording.Count - 1].Down)
                recording.Add(new InputEv(resetTick, false));
            JumpHeld = false;
            Combo = 0;
            LastJudge = Judgement.None;
            if (Chart != null)
            {
                foreach (var n in Chart.Notes)
                    if (n.Tick >= resetTick) n.Judge = Judgement.None;
            }
            DisplayTick = resetTick;
        }

        private void OnComplete()
        {
            if (recording.Count == 0) return;
            var clear = Chart.FromInputs(recording, Snap.Tps);
            clear.Title = Title;
            clear.Source = Snap.Practice ? "practice clear" : "clear";
            LastClear = clear;
            if (Chart == null)
            {
                ChartStore.Save(ChartKey, clear);
                Chart = ChartStore.Load(ChartKey) ?? clear;
                ShowToast("Chart saved from your clear (" + clear.Notes.Count + " clicks)");
            }
            else
            {
                ShowToast("Clear recorded. Settings > Use last clear to replace the chart.");
            }
        }

        public bool UseLastClear()
        {
            if (LastClear == null || ChartKey == null) return false;
            ChartStore.Save(ChartKey, LastClear);
            Chart = ChartStore.Load(ChartKey) ?? LastClear;
            ShowToast("Chart replaced with your last clear");
            return true;
        }

        public void DeleteChart()
        {
            if (ChartKey == null) return;
            ChartStore.Delete(ChartKey);
            Chart = null;
            ShowToast("Chart deleted for this level");
        }

        public void Import(string path)
        {
            string err;
            var m = GdrImport.Load(path, out err);
            if (m == null) { ShowToast(err); return; }
            var chart = Chart.FromInputs(m.Inputs, 240f);
            chart.Title = string.IsNullOrEmpty(m.LevelName) ? System.IO.Path.GetFileNameWithoutExtension(path) : m.LevelName;
            chart.Source = "gdr: " + System.IO.Path.GetFileName(path) + (m.Bot.Length > 0 ? " (" + m.Bot + ")" : "");

            string key;
            if (m.LevelId > 0) key = ChartStore.KeyFor(m.LevelId, m.LevelName);
            else if (haveLevel && ChartKey != null) key = ChartKey;
            else key = ChartStore.KeyFor(0, chart.Title);

            ChartStore.Save(key, chart);
            if (key == ChartKey) Chart = ChartStore.Load(key) ?? chart;
            ShowToast("Imported " + chart.Notes.Count + " clicks for " + chart.Title);
        }

        private void UpdateDisplayTick()
        {
            double est = Snap.Tick;
            bool running = !Snap.Paused && !Snap.Dead && !Snap.Completed;
            if (running && Snap.QpcFreq > 0)
            {
                double ahead = (Stopwatch.GetTimestamp() - Snap.Qpc) / (double)Snap.QpcFreq;
                if (ahead < 0) ahead = 0;
                if (ahead > 0.05) ahead = 0.05; // game stalled: don't run away
                est += ahead * Snap.Tps;
            }

            if (Snap.ResetCount != lastResetCount || est < DisplayTick - 3)
            {
                lastResetCount = Snap.ResetCount;
                DisplayTick = est;
            }
            else if (est > DisplayTick)
            {
                DisplayTick = est;
            }
        }

        private void Judge(int tick)
        {
            if (Chart == null || CuesHidden) return;
            double tps = Tps;
            int window = (int)Math.Ceiling(MehMs / 1000.0 * tps);
            Note best = null;
            int bestDist = int.MaxValue;
            foreach (var n in Chart.Notes)
            {
                if (n.Tick > tick + window) break;
                if (n.Judge != Judgement.None || n.Tick < tick - window) continue;
                int dist = Math.Abs(n.Tick - tick);
                if (dist < bestDist) { best = n; bestDist = dist; }
            }
            if (best == null) return;

            double deltaMs = (tick - best.Tick) / tps * 1000.0;
            double a = Math.Abs(deltaMs);
            best.Judge = a <= PerfectMs ? Judgement.Perfect
                : a <= GreatMs ? Judgement.Great
                : a <= GoodMs ? Judgement.Good
                : Judgement.Meh;
            Combo++;
            if (Combo > MaxCombo) MaxCombo = Combo;
            SetLast(best.Judge, deltaMs);
        }

        private void MarkMisses()
        {
            // After completion the whole chart is in the past; don't count it as missed.
            if (Chart == null || CuesHidden || Snap.Completed) return;
            double tps = Tps;
            double limit = DisplayTick - MehMs / 1000.0 * tps;
            foreach (var n in Chart.Notes)
            {
                if (n.Tick >= limit) break;
                if (n.Judge == Judgement.None)
                {
                    n.Judge = Judgement.Miss;
                    Combo = 0;
                    SetLast(Judgement.Miss, 0);
                }
            }
        }

        private void SetLast(Judgement j, double deltaMs)
        {
            LastJudge = j;
            LastDeltaMs = deltaMs;
            LastJudgeAt = Stopwatch.GetTimestamp();
        }

        public void GetStats(out double accuracy, out int judged, out int[] counts)
        {
            counts = new int[6];
            judged = 0;
            double sum = 0;
            if (Chart != null)
            {
                foreach (var n in Chart.Notes)
                {
                    if (n.Judge == Judgement.None) continue;
                    counts[(int)n.Judge]++;
                    judged++;
                    sum += Weight(n.Judge);
                }
            }
            accuracy = judged == 0 ? 100.0 : sum / judged * 100.0;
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
            double beat = 60.0 / 150.0 * 240.0; // 150 BPM in ticks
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
            Chart.Title = "Demo";
            ChartKey = null;
            Title = "Demo (Space / Z / X to click)";
            Combo = MaxCombo = 0;
            LastJudge = Judgement.None;
            JumpHeld = false;
            Snap = new GameSnapshot { Connected = true, Flags = ShmLayout.FlagInLevel, Tps = 240f };
            demoStart = Stopwatch.GetTimestamp();
            DisplayTick = 0;
        }

        public void StopDemo()
        {
            Demo = false;
            Chart = null;
            haveLevel = false;
            Snap = new GameSnapshot();
        }

        public void DemoInput(bool down)
        {
            if (!Demo) return;
            JumpHeld = down;
            if (down) Judge((int)DisplayTick);
        }

        private void UpdateDemo()
        {
            DisplayTick = (Stopwatch.GetTimestamp() - demoStart) / (double)Stopwatch.Frequency * 240.0;
            Snap.Tick = (uint)DisplayTick;
            MarkMisses();
            if (Chart != null && DisplayTick > Chart.LastTick + 480)
            {
                double acc; int judged; int[] counts;
                GetStats(out acc, out judged, out counts);
                StopDemo();
                ShowToast("Demo finished: " + acc.ToString("0.00") + "%");
            }
        }

        public void Dispose() { link.Dispose(); }
    }
}
