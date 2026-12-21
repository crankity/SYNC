using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Sync
{
    // Where the player was at each frame of a run from the level start. A start position's
    // calculated time can be tens of milliseconds off from the frame a real run reaches that
    // spot, so SYNC looks the spot up here instead. Stored beside the replay it belongs to.
    internal sealed class Track
    {
        private const int MaxGap = 60;          // interpolate only between samples this close (frames)
        private const float PointRadius = 3;    // otherwise the position must be on a sample
        private const int SearchFrames = 960;   // positions can repeat; stay within 2 s of the estimate

        private readonly List<int> frames = new List<int>();
        private readonly List<float> xs = new List<float>();

        public bool Estimated;   // not measured from a real run
        public int Count { get { return frames.Count; } }
        public int LastFrame { get { return Count == 0 ? 0 : frames[Count - 1]; } }

        public void Add(int frame, float x)
        {
            if (Count > 0 && frame <= LastFrame) return;
            frames.Add(frame);
            xs.Add(x);
        }

        public void TrimAt(int frame)
        {
            int n = Count;
            while (n > 0 && frames[n - 1] >= frame) n--;
            frames.RemoveRange(n, frames.Count - n);
            xs.RemoveRange(n, xs.Count - n);
        }

        // The frame at which the run was at x, nearest to the estimate.
        public bool TryFind(float x, int near, out int frame)
        {
            double best = double.MaxValue, found = 0;
            for (int i = 0; i < Count; i++)
            {
                if (frames[i] < near - SearchFrames - MaxGap) continue;
                if (frames[i] > near + SearchFrames + MaxGap) break;
                if (Math.Abs(xs[i] - x) <= PointRadius && !HasNeighbour(i)) Consider(frames[i], near, ref best, ref found);
                if (i + 1 >= Count || frames[i + 1] - frames[i] > MaxGap) continue;
                float a = xs[i], b = xs[i + 1];
                if (x < Math.Min(a, b) || x > Math.Max(a, b)) continue;
                double t = a == b ? 0 : (x - a) / (b - a);
                Consider(frames[i] + t * (frames[i + 1] - frames[i]), near, ref best, ref found);
            }
            frame = (int)Math.Round(found);
            return best <= SearchFrames;
        }

        private bool HasNeighbour(int i)
        {
            return (i > 0 && frames[i] - frames[i - 1] <= MaxGap) || (i + 1 < Count && frames[i + 1] - frames[i] <= MaxGap);
        }

        private static void Consider(double f, int near, ref double best, ref double found)
        {
            double d = Math.Abs(f - near);
            if (d < best) { best = d; found = f; }
        }

        public Track Clone()
        {
            var t = new Track { Estimated = Estimated };
            t.frames.AddRange(frames);
            t.xs.AddRange(xs);
            return t;
        }

        // ---------------- <replay>.track ----------------

        public static string PathFor(string replayPath) { return replayPath + ".track"; }

        public void Save(string replayPath)
        {
            var sb = new StringBuilder("SYNC-TRACK 1 ").Append(Estimated ? "estimated" : "measured").Append('\n');
            for (int i = 0; i < Count; i++)
                sb.Append(frames[i].ToString(CultureInfo.InvariantCulture)).Append(' ')
                  .Append(xs[i].ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
            string path = PathFor(replayPath), tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }

        public static Track Load(string replayPath)
        {
            try
            {
                string path = PathFor(replayPath);
                if (!File.Exists(path) || new FileInfo(path).Length > ReplayStore.MaxFileBytes) return null;
                var lines = File.ReadAllLines(path);
                if (lines.Length < 2 || !lines[0].StartsWith("SYNC-TRACK 1 ", StringComparison.Ordinal)) return null;
                var t = new Track { Estimated = lines[0].EndsWith("estimated", StringComparison.Ordinal) };
                for (int i = 1; i < lines.Length; i++)
                {
                    var p = lines[i].Split(' ');
                    int f; float x;
                    if (p.Length == 2 && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out f)
                        && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) t.Add(f, x);
                }
                return t.Count == 0 ? null : t;
            }
            catch (Exception) { return null; }
        }
    }
}
