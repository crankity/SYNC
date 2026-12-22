using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace Sync
{
    // A setting with a slider and a box to type the number in.
    internal sealed class NumberField : Panel
    {
        public readonly TextBox Box;
        public readonly TrackBar Bar;
        private readonly Action<int> set;
        private readonly string unit;
        private bool syncing;

        public NumberField(string name, int min, int max, int value, string unit, Action<int> set)
        {
            this.set = set;
            this.unit = unit;
            var bg = Color.FromArgb(18, 18, 24);
            var muted = Color.FromArgb(150, 150, 170);
            Size = new Size(180, 62);
            Margin = new Padding(0, 6, 0, 0);
            BackColor = bg;
            value = Math.Max(min, Math.Min(max, value));

            var label = new Label { Text = name, ForeColor = muted, AutoSize = false, Bounds = new Rectangle(0, 0, 100, 22), TextAlign = ContentAlignment.MiddleLeft };
            Box = new TextBox
            {
                Text = value.ToString(CultureInfo.InvariantCulture),
                Bounds = new Rectangle(102, 0, 50, 22),
                BackColor = Color.FromArgb(34, 34, 46),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Right
            };
            var unitLabel = new Label { Text = unit, ForeColor = muted, AutoSize = false, Bounds = new Rectangle(154, 0, 26, 22), TextAlign = ContentAlignment.MiddleLeft };
            Bar = new TrackBar
            {
                AutoSize = false,
                Minimum = min,
                Maximum = max,
                Value = value,
                TickStyle = TickStyle.None,
                Bounds = new Rectangle(0, 26, 180, 32),
                BackColor = bg,
                SmallChange = 1,
                LargeChange = Math.Max(1, (max - min) / 20)
            };
            Controls.AddRange(new Control[] { label, Box, unitLabel, Bar });

            Bar.ValueChanged += delegate
            {
                if (!syncing) Show(Bar.Value);
                this.set(Bar.Value);
            };
            Box.TextChanged += delegate
            {
                int v;
                if (syncing || !Parse(out v) || v < Bar.Minimum || v > Bar.Maximum) return;
                syncing = true;           // apply without rewriting what is being typed
                Bar.Value = v;
                syncing = false;
            };
            Box.Leave += delegate { Commit(); };
            Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                Commit();
                Box.SelectAll();
                e.Handled = e.SuppressKeyPress = true;
            };
        }

        public int Value
        {
            get { return Bar.Value; }
            set { Bar.Value = Math.Max(Bar.Minimum, Math.Min(Bar.Maximum, value)); }
        }

        // Enter or leaving the box: limit to the allowed range, or go back to the last good value.
        public void Commit()
        {
            int v;
            if (Parse(out v)) Value = v;
            Show(Bar.Value);
        }

        private void Show(int v)
        {
            syncing = true;
            Box.Text = v.ToString(CultureInfo.InvariantCulture);
            syncing = false;
        }

        private bool Parse(out int v)
        {
            string s = Box.Text.Trim();
            if (s.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - unit.Length).Trim();
            return int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v);
        }
    }
}
