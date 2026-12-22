using System.Collections.Generic;

namespace Sync
{
    // How early (-) or late (+) the player's recent clicks were, across all levels.
    internal sealed class TimingStats
    {
        public const int Needed = 10;
        private const int Keep = 40;
        private readonly List<double> recent = new List<double>();

        public int Total { get; private set; }   // grows on every change, for cheap display updates
        public int Count { get { return recent.Count; } }
        public bool Ready { get { return recent.Count >= Needed; } }

        public void Add(double ms)
        {
            if (recent.Count == Keep) recent.RemoveAt(0);
            recent.Add(ms);
            Total++;
        }

        public void Clear() { recent.Clear(); Total++; }

        // The median ignores the odd wild click.
        public int MedianMs
        {
            get
            {
                if (recent.Count == 0) return 0;
                var s = new List<double>(recent);
                s.Sort();
                int m = s.Count / 2;
                double v = s.Count % 2 == 1 ? s[m] : (s[m - 1] + s[m]) / 2;
                return (int)System.Math.Round(v, System.MidpointRounding.AwayFromZero);
            }
        }
    }
}
