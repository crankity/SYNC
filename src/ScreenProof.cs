// SYNC - Screen-proof overlay window
// The window is excluded from screen capture using the Windows
// SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) API (Windows 10 2004+).
// Capture tools that go through the Windows compositor (OBS display/window
// capture, Discord screen share, TikTok LIVE Studio, Xbox Game Bar, Snipping
// Tool, PrintScreen, Teams/Zoom share, etc.) see nothing where it sits.
//
// Compiles with the C# 5 compiler that ships with .NET Framework 4.x
// (see build.cmd), so no extra installs are needed.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("SYNC")]
[assembly: AssemblyProduct("SYNC")]
[assembly: AssemblyDescription("Screen-proof overlay window hidden from screen capture")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace Sync
{
    internal static class Native
    {
        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_MONITOR = 0x00000001;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 0x2;
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowDisplayAffinity(IntPtr hWnd, out uint pdwAffinity);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }

    internal sealed class ScreenProofForm : Form
    {
        private const int HOTKEY_TOGGLE_VISIBLE = 1;
        private const int HOTKEY_TOGGLE_HIDDEN = 2;

        private static readonly Color Bg = Color.FromArgb(18, 18, 24);
        private static readonly Color Panel = Color.FromArgb(28, 28, 38);
        private static readonly Color Accent = Color.FromArgb(120, 200, 255);
        private static readonly Color Good = Color.FromArgb(90, 220, 140);
        private static readonly Color Bad = Color.FromArgb(255, 110, 110);
        private static readonly Color Muted = Color.FromArgb(150, 150, 170);

        private readonly Label statusLabel;
        private readonly CheckBox hideCheck;
        private readonly CheckBox topCheck;
        private readonly TrackBar opacityBar;
        private readonly Label opacityLabel;
        private bool hiddenFromCapture = true;

        public ScreenProofForm()
        {
            Text = "SYNC";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(340, 300);
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            TopMost = true;
            ShowInTaskbar = true;
            DoubleBuffered = true;

            // ---- Title bar ----
            var titleBar = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Panel };
            var title = new Label
            {
                Text = "SYNC  •  screen-proof",
                ForeColor = Accent,
                Font = new Font("Segoe UI Semibold", 10f),
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };
            var closeBtn = MakeTitleButton("✕");
            closeBtn.Click += delegate { Close(); };
            var minBtn = MakeTitleButton("–");
            minBtn.Click += delegate { WindowState = FormWindowState.Minimized; };
            titleBar.Controls.Add(title);
            titleBar.Controls.Add(minBtn);
            titleBar.Controls.Add(closeBtn);
            MouseEventHandler drag = delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) DragWindow(); };
            titleBar.MouseDown += drag;
            title.MouseDown += drag;

            // ---- Body ----
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 12, 14, 12),
                ColumnCount = 1,
                RowCount = 6,
                BackColor = Bg
            };

            statusLabel = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(0, 0, 0, 8) };

            hideCheck = MakeCheck("Hide from screen capture / recording", true);
            hideCheck.CheckedChanged += delegate { hiddenFromCapture = hideCheck.Checked; ApplyAffinity(); };

            topCheck = MakeCheck("Always on top", true);
            topCheck.CheckedChanged += delegate { TopMost = topCheck.Checked; };

            opacityLabel = new Label { AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 10, 0, 0) };
            opacityBar = new TrackBar
            {
                Minimum = 20,
                Maximum = 100,
                Value = 100,
                TickStyle = TickStyle.None,
                Dock = DockStyle.Top,
                BackColor = Bg
            };
            opacityBar.ValueChanged += delegate { UpdateOpacity(); };

            var help = new Label
            {
                AutoSize = true,
                ForeColor = Muted,
                Margin = new Padding(0, 10, 0, 0),
                Text = "Ctrl+Shift+H  show / hide window\nCtrl+Shift+P  toggle capture protection\nDrag the title bar to move."
            };

            body.Controls.Add(statusLabel);
            body.Controls.Add(hideCheck);
            body.Controls.Add(topCheck);
            body.Controls.Add(opacityLabel);
            body.Controls.Add(opacityBar);
            body.Controls.Add(help);

            Controls.Add(body);
            Controls.Add(titleBar);

            UpdateOpacity();
        }

        private Button MakeTitleButton(string text)
        {
            var b = new Button
            {
                Text = text,
                Dock = DockStyle.Right,
                Width = 38,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Muted,
                BackColor = Panel,
                TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(50, 50, 66);
            return b;
        }

        private CheckBox MakeCheck(string text, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = Color.White,
                Margin = new Padding(0, 4, 0, 4)
            };
        }

        private void DragWindow()
        {
            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
        }

        private void UpdateOpacity()
        {
            Opacity = opacityBar.Value / 100.0;
            opacityLabel.Text = "Opacity: " + opacityBar.Value + "%";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Apply as early as possible so the window is never captured, even for one frame.
            ApplyAffinity();
            Native.RegisterHotKey(Handle, HOTKEY_TOGGLE_VISIBLE, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.H);
            Native.RegisterHotKey(Handle, HOTKEY_TOGGLE_HIDDEN, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.P);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE_VISIBLE);
            Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE_HIDDEN);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE_VISIBLE)
                {
                    if (Visible) Hide(); else { Show(); Activate(); }
                }
                else if (id == HOTKEY_TOGGLE_HIDDEN)
                {
                    hideCheck.Checked = !hideCheck.Checked;
                }
            }
            base.WndProc(ref m);
        }

        private void ApplyAffinity()
        {
            if (!IsHandleCreated) return;

            bool ok;
            if (hiddenFromCapture)
            {
                // Preferred: window is fully invisible to capture (Win10 2004+).
                ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
                if (!ok)
                {
                    // Fallback for older Windows: shows as a black box instead of content.
                    ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_MONITOR);
                }
            }
            else
            {
                ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_NONE);
            }

            uint current;
            Native.GetWindowDisplayAffinity(Handle, out current);
            UpdateStatus(ok, current);
        }

        private void UpdateStatus(bool ok, uint affinity)
        {
            if (statusLabel == null) return;
            if (!ok)
            {
                statusLabel.Text = "● Protection failed (error " + Marshal.GetLastWin32Error() + ")";
                statusLabel.ForeColor = Bad;
            }
            else if (affinity == Native.WDA_EXCLUDEFROMCAPTURE)
            {
                statusLabel.Text = "● Hidden from recordings";
                statusLabel.ForeColor = Good;
            }
            else if (affinity == Native.WDA_MONITOR)
            {
                statusLabel.Text = "● Blacked out in recordings";
                statusLabel.ForeColor = Accent;
            }
            else
            {
                statusLabel.Text = "● Visible to recordings";
                statusLabel.ForeColor = Bad;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyAffinity(); // refresh status label now that controls exist
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Color.FromArgb(60, 60, 80)))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ScreenProofForm());
        }
    }
}
