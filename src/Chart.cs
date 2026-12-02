using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Sync
{
    internal enum Judgement { None = 0, Perfect, Great, Good, Meh, Miss }

    internal sealed class Note
    {
        public int Tick;      // press tick (240 ticks per second by default)
        public int EndTick;   // release tick for holds; == Tick for taps
        public Judgement Judge;
        public bool IsHold { get { return EndTick > Tick; } }
    }

    internal struct InputEv
    {
        public int Tick;
        public bool Down;
        public InputEv(int tick, bool down) { Tick = tick; Down = down; }
    }

    internal sealed class Chart
    {
        public string Title = "";
        public string Source = "";
        public float Tps = 240f;
        public List<Note> Notes = new List<Note>();

        public int LastTick { get { return Notes.Count == 0 ? 0 : Notes[Notes.Count - 1].EndTick; } }

        // Turn a press/release stream into notes. Presses held at least 0.15 s become holds.
        public static Chart FromInputs(IList<InputEv> inputs, float tps)
        {
            var sorted = new List<InputEv>(inputs);
            // stable sort by tick
            var idx = new List<int>();
            for (int i = 0; i < sorted.Count; i++) idx.Add(i);
            idx.Sort(delegate(int a, int b)
            {
                int c = sorted[a].Tick.CompareTo(sorted[b].Tick);
                return c != 0 ? c : a.CompareTo(b);
            });

            int holdMin = (int)Math.Round(0.15 * tps);
            var chart = new Chart { Tps = tps };
            int pressTick = -1;
            foreach (int i in idx)
            {
                InputEv e = sorted[i];
                if (e.Down)
                {
                    if (pressTick >= 0) chart.Notes.Add(new Note { Tick = pressTick, EndTick = pressTick });
                    pressTick = e.Tick;
                }
                else if (pressTick >= 0)
                {
                    int end = e.Tick - pressTick >= holdMin ? e.Tick : pressTick;
                    chart.Notes.Add(new Note { Tick = pressTick, EndTick = end });
                    pressTick = -1;
                }
            }
            if (pressTick >= 0) chart.Notes.Add(new Note { Tick = pressTick, EndTick = pressTick });
            return chart;
        }

        public void ResetJudgements()
        {
            foreach (var n in Notes) n.Judge = Judgement.None;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("SYNC-CHART 1");
            sb.AppendLine("title=" + Title.Replace('\n', ' '));
            sb.AppendLine("source=" + Source.Replace('\n', ' '));
            sb.AppendLine("tps=" + Tps.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("notes");
            foreach (var n in Notes) sb.AppendLine(n.Tick + " " + n.EndTick);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString());
        }

        public static Chart Load(string path)
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !lines[0].StartsWith("SYNC-CHART")) return null;
            var c = new Chart();
            bool inNotes = false;
            for (int i = 1; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0) continue;
                if (inNotes)
                {
                    var parts = l.Split(' ');
                    int t, e;
                    if (parts.Length >= 2 && int.TryParse(parts[0], out t) && int.TryParse(parts[1], out e))
                        c.Notes.Add(new Note { Tick = t, EndTick = Math.Max(t, e) });
                }
                else if (l == "notes") inNotes = true;
                else if (l.StartsWith("title=")) c.Title = l.Substring(6);
                else if (l.StartsWith("source=")) c.Source = l.Substring(7);
                else if (l.StartsWith("tps="))
                {
                    float tps;
                    if (float.TryParse(l.Substring(4), NumberStyles.Float, CultureInfo.InvariantCulture, out tps) && tps > 1) c.Tps = tps;
                }
            }
            c.Notes.Sort(delegate(Note a, Note b) { return a.Tick.CompareTo(b.Tick); });
            return c;
        }
    }

    // Charts live in %APPDATA%\SYNC\charts, one file per level.
    internal static class ChartStore
    {
        public static string Dir { get { return Path.Combine(Settings.AppDir, "charts"); } }

        public static string KeyFor(int levelId, string levelName)
        {
            if (levelId > 0) return "id_" + levelId;
            var sb = new StringBuilder("local_");
            foreach (char ch in levelName ?? "")
                sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
            return sb.ToString();
        }

        public static string PathFor(string key) { return Path.Combine(Dir, key + ".sync"); }

        public static Chart Load(string key)
        {
            try
            {
                string p = PathFor(key);
                return File.Exists(p) ? Chart.Load(p) : null;
            }
            catch (Exception) { return null; }
        }

        public static void Save(string key, Chart chart) { chart.Save(PathFor(key)); }

        public static void Delete(string key)
        {
            try { File.Delete(PathFor(key)); } catch (Exception) { }
        }
    }
}
