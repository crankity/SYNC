using System;
using System.Collections.Generic;

namespace Sync
{
    internal enum Judgement { None = 0, Perfect, Great, Good, Meh, Miss }

    internal sealed class Note
    {
        public int Tick;      // press frame (simulation tick)
        public int EndTick;   // paired release frame for hold tails; == Tick for taps
        public Judgement Judge;
        public bool IsHold { get { return EndTick > Tick; } }
    }

    // Display form of a replay: presses paired with releases, sorted by frame.
    internal sealed class Chart
    {
        public string Title = "";
        public int LevelId;
        public string LevelName = "";
        public float Tps = (float)Protocol.NativeTps;
        public List<Note> Notes = new List<Note>();
        public int MaxHoldTicks;   // longest hold, lets the renderer binary-search visible notes

        public int LastTick { get { return Notes.Count == 0 ? 0 : Notes[Notes.Count - 1].EndTick; } }

        // Presses held for at least 0.15 s get a hold tail; shorter presses draw as plain circles.
        public static Chart FromInputs(IList<InputEv> inputs, float tps)
        {
            int holdMin = (int)Math.Round(0.15 * tps);
            var chart = new Chart { Tps = tps };
            int pressTick = -1;
            for (int i = 0; i < inputs.Count; i++)
            {
                InputEv e = inputs[i];
                if (e.Down)
                {
                    if (pressTick >= 0) chart.Add(pressTick, pressTick);
                    pressTick = e.Frame;
                }
                else if (pressTick >= 0)
                {
                    chart.Add(pressTick, e.Frame - pressTick >= holdMin ? e.Frame : pressTick);
                    pressTick = -1;
                }
            }
            if (pressTick >= 0) chart.Add(pressTick, pressTick);
            chart.Notes.Sort(delegate(Note a, Note b) { return a.Tick.CompareTo(b.Tick); });
            return chart;
        }

        public static Chart FromReplay(Replay r)
        {
            var c = FromInputs(r.Inputs, (float)r.Tps);
            c.LevelId = r.LevelId;
            c.LevelName = r.LevelName;
            c.Title = r.LevelName;
            return c;
        }

        private void Add(int tick, int end)
        {
            Notes.Add(new Note { Tick = tick, EndTick = end });
            if (end - tick > MaxHoldTicks) MaxHoldTicks = end - tick;
        }

        // Index of the first note with Tick >= tick (Notes.Count if none).
        public int LowerBound(double tick)
        {
            int lo = 0, hi = Notes.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Notes[mid].Tick < tick) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        // Index of the first note with Tick > tick.
        public int UpperBound(double tick)
        {
            int lo = 0, hi = Notes.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (Notes[mid].Tick <= tick) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }

    // Where a note sits on screen. Pure function so it can be tested.
    internal static class LaneMath
    {
        // y of a note: at the receptor when frame == current, scrollMs earlier it is at spawnY.
        public static float NoteY(int noteTick, double currentTick, double tps, float receptorY, float spawnY, int scrollMs)
        {
            float pxPerMs = (receptorY - spawnY) / scrollMs;
            return receptorY - (float)((noteTick - currentTick) / tps * 1000.0) * pxPerMs;
        }
    }
}
