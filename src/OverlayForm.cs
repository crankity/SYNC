using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Sync
{
    // The capture-excluded window that hosts the lane and the settings panel.
    internal sealed class OverlayForm : Form
    {
        private const int HOTKEY_TOGGLE_VISIBLE = 1;
        private const int HOTKEY_TOGGLE_HIDDEN = 2;

        private static readonly Color Bg = Color.FromArgb(18, 18, 24);
        private static readonly Color Muted = Color.FromArgb(150, 150, 170);

        private readonly Settings settings;
        private readonly Session session;
        private readonly LaneView lane;
        private readonly Panel settingsPanel;
        private const int HOTKEY_RECORD = 3;
        private CheckBox hideCheck;
        private Label protectionLabel;
        private Button recordButton, timingButton;
        private Label timingLabel;
        private RecorderState shownRecState = (RecorderState)(-1);

        private bool resizing;
        private Point resizeStart;
        private Size resizeStartSize;
        private bool demoKeyHeld;

        public OverlayForm(Settings settings, bool startDemo, string startupMessage)
        {
            this.settings = settings;
            session = new Session(settings);

            Text = "SYNC";
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9f);
            TopMost = settings.AlwaysOnTop;
            ShowInTaskbar = false;   // tool window: not on the taskbar or in Alt+Tab
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            KeyPreview = true;
            AllowDrop = true;
            MinimumSize = new Size(140, 280);
            Size = new Size(settings.WindowW, settings.WindowH);
            if (settings.WindowX != int.MinValue && OnSomeScreen(settings.WindowX, settings.WindowY))
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(settings.WindowX, settings.WindowY);
            }
            else StartPosition = FormStartPosition.CenterScreen;
            Opacity = settings.OpacityPercent / 100.0;

            lane = new LaneView(session, settings) { Dock = DockStyle.Fill, AllowDrop = true };
            lane.MouseDown += LaneMouseDown;
            lane.MouseMove += LaneMouseMove;
            lane.MouseUp += delegate { resizing = false; };
            lane.DragEnter += OnDragEnter;
            lane.DragDrop += OnDragDrop;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            settingsPanel = BuildSettingsPanel();
            settingsPanel.Visible = false;

            Controls.Add(settingsPanel);
            Controls.Add(lane);

            KeyDown += OnKeyDownDemo;
            KeyUp += OnKeyUpDemo;

            if (startDemo) session.StartDemo();
            if (startupMessage != null) session.ShowToast(startupMessage, 8);
            Application.Idle += OnIdle;
        }

        private static bool OnSomeScreen(int x, int y)
        {
            foreach (var s in Screen.AllScreens)
                if (s.WorkingArea.Contains(x + 20, y + 20)) return true;
            return false;
        }

        // ---------------- Render loop ----------------

        // What we draw now is composed at the next refresh and then scanned out over the one after,
        // so it is seen about 1.5 refreshes later. The lane is drawn that far ahead.
        private long lastFlush;
        private double refresh = 1 / 60.0;

        private void MeasureRefresh()
        {
            long t = Stopwatch.GetTimestamp();
            double dt = (t - lastFlush) / (double)Stopwatch.Frequency;
            lastFlush = t;
            if (dt < 0.002 || dt > 0.025) return; // hiccup, not a refresh interval
            refresh += (dt - refresh) * 0.05;
            session.DisplayLead = 1.5 * refresh;
        }

        // WS_EX_TOOLWINDOW keeps the overlay off the taskbar and out of Alt+Tab.
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                cp.ExStyle &= ~Native.WS_EX_APPWINDOW;
                return cp;
            }
        }

        // Fullscreen games (and other topmost windows) can push themselves above us,
        // so re-assert HWND_TOPMOST a few times a second without stealing focus.
        private long nextTopmost;

        private void KeepOnTop()
        {
            if (!settings.AlwaysOnTop || !Visible || !IsHandleCreated) return;
            long now = Stopwatch.GetTimestamp();
            if (now < nextTopmost) return;
            nextTopmost = now + Stopwatch.Frequency / 4;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        private void OnIdle(object sender, EventArgs e)
        {
            Native.MSG msg;
            while (!IsDisposed && !Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, 0))
            {
                session.Update();
                KeepOnTop();
                if (recordButton != null && session.Recorder.State != shownRecState)
                {
                    shownRecState = session.Recorder.State;
                    recordButton.Text = shownRecState == RecorderState.Recording ? "■ Stop and save"
                        : shownRecState == RecorderState.Armed ? "Disarm recording" : "● Record";
                }
                if (settingsPanel.Visible) ShowTiming();
                if (Visible && WindowState != FormWindowState.Minimized)
                {
                    lane.Invalidate();
                    lane.Update();
                    if (Native.DwmFlush() != 0) Thread.Sleep(1); // sync to the display refresh
                    MeasureRefresh();
                }
                else Thread.Sleep(30);
            }
        }

        // ---------------- Mouse: drag, resize, buttons ----------------

        private void LaneMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (lane.CloseRect.Contains(e.Location)) { Close(); return; }
            if (lane.GearRect.Contains(e.Location)) { ToggleSettings(); return; }
            if (lane.InGrip(e.Location))
            {
                resizing = true;
                resizeStart = Cursor.Position;
                resizeStartSize = Size;
                return;
            }
            Native.ReleaseCapture();
            Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
        }

        private void LaneMouseMove(object sender, MouseEventArgs e)
        {
            if (resizing)
            {
                Point p = Cursor.Position;
                Size = new Size(resizeStartSize.Width + p.X - resizeStart.X, resizeStartSize.Height + p.Y - resizeStart.Y);
                return;
            }
            lane.Cursor = lane.InGrip(e.Location) ? Cursors.SizeNWSE : Cursors.Default;
        }

        private void ToggleSettings()
        {
            settingsPanel.Visible = !settingsPanel.Visible;
            if (settingsPanel.Visible) settingsPanel.BringToFront();
        }

        // ---------------- Demo keys ----------------

        private void OnKeyDownDemo(object sender, KeyEventArgs e)
        {
            if (!session.Demo) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Z || e.KeyCode == Keys.X || e.KeyCode == Keys.Up)
            {
                if (!demoKeyHeld) session.DemoInput(true);
                demoKeyHeld = true;
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape) session.StopDemo();
        }

        private void OnKeyUpDemo(object sender, KeyEventArgs e)
        {
            if (!session.Demo) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Z || e.KeyCode == Keys.X || e.KeyCode == Keys.Up)
            {
                demoKeyHeld = false;
                session.DemoInput(false);
                e.Handled = true;
            }
        }

        // ---------------- Drag & drop .gdr import ----------------

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            foreach (var f in files) session.Import(f);
        }

        // ---------------- Settings panel ----------------

        private Panel BuildSettingsPanel()
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Bg, AutoScroll = true, Padding = new Padding(10, 8, 10, 8) };
            var flow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                BackColor = Bg
            };
            panel.Controls.Add(flow);

            var back = MakeButton("← Back to lane");
            back.Click += delegate { ToggleSettings(); };
            flow.Controls.Add(back);

            protectionLabel = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 9.5f), Margin = new Padding(0, 8, 0, 2) };
            flow.Controls.Add(protectionLabel);

            hideCheck = MakeCheck("Hide from screen capture", settings.HideFromCapture);
            hideCheck.CheckedChanged += delegate { settings.HideFromCapture = hideCheck.Checked; ApplyAffinity(); };
            flow.Controls.Add(hideCheck);

            var top = MakeCheck("Always on top", settings.AlwaysOnTop);
            top.CheckedChanged += delegate { settings.AlwaysOnTop = top.Checked; TopMost = top.Checked; };
            flow.Controls.Add(top);

            var practice = MakeCheck("Only show in practice mode", settings.PracticeOnly);
            practice.CheckedChanged += delegate { settings.PracticeOnly = practice.Checked; };
            flow.Controls.Add(practice);

            var el = MakeCheck("Show early / late", settings.ShowEarlyLate);
            el.CheckedChanged += delegate { settings.ShowEarlyLate = el.Checked; };
            flow.Controls.Add(el);

            var shape = MakeButton(ShapeLabel());
            shape.Click += delegate
            {
                settings.Shape = (NoteShape)(((int)settings.Shape + 1) % 3); // Circle -> Arrow -> Line
                shape.Text = ShapeLabel();
            };
            flow.Controls.Add(shape);

            AddSlider(flow, "Scroll time", 125, 2000, settings.ScrollMs, "ms", delegate(int v) { settings.ScrollMs = v; });
            var offset = AddSlider(flow, "Visual offset", -200, 200, settings.VisualOffsetMs, "ms", delegate(int v) { settings.VisualOffsetMs = v; });

            // Measured on every level you play, applied to all of them.
            timingLabel = new Label { AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 4, 0, 0) };
            flow.Controls.Add(timingLabel);
            timingButton = MakeButton("Set offset from my clicks");
            timingButton.Click += delegate
            {
                offset.Value = settings.VisualOffsetMs - session.Timing.MedianMs; // late clicks: show cues earlier
                session.Timing.Clear();
            };
            flow.Controls.Add(timingButton);
            AddSlider(flow, "Opacity", 20, 100, settings.OpacityPercent, "%", delegate(int v) { settings.OpacityPercent = v; Opacity = v / 100.0; });

            var demo = MakeButton("Demo (start / stop)");
            demo.Click += delegate
            {
                if (session.Demo) session.StopDemo(); else session.StartDemo();
                ToggleSettings();
                Activate();
            };
            flow.Controls.Add(demo);

            recordButton = MakeButton("● Record");
            recordButton.Click += delegate { session.ToggleRecord(); ToggleSettings(); };
            flow.Controls.Add(recordButton);

            var retry = MakeButton("Retry save");
            retry.Click += delegate { session.RetrySave(); ToggleSettings(); };
            flow.Controls.Add(retry);

            var reload = MakeButton("Reload replay for level");
            reload.Click += delegate
            {
                if (session.InLevel) { session.LoadChartForLevel(); session.ShowToast(session.Chart != null ? "Replay loaded" : "No replay for this level"); }
                ToggleSettings();
            };
            flow.Controls.Add(reload);

            var folder = MakeButton("Open replays folder");
            folder.Click += delegate
            {
                Directory.CreateDirectory(ReplayStore.Dir);
                Process.Start("explorer.exe", "\"" + ReplayStore.Dir + "\"");
            };
            flow.Controls.Add(folder);

            var help = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(180, 0),
                ForeColor = Muted,
                Margin = new Padding(0, 10, 0, 0),
                Text = "Record: arm, then start or restart the level in practice mode. Checkpoint deaths trim the failed part; " +
                       "it saves on Stop, completion, quitting or leaving practice.\n\n" +
                       "Drop a .gdr macro (zBot, xdBot…) on the lane to import it.\n\n" +
                       "Ctrl+Shift+R  record / stop\nCtrl+Shift+H  show / hide\nCtrl+Shift+P  capture protection\n\n" +
                       "Run GD windowed or borderless so the overlay can sit on top."
            };
            flow.Controls.Add(help);
            return panel;
        }

        private string ShapeLabel()
        {
            switch (settings.Shape)
            {
                case NoteShape.Arrow: return "Shape: ▲ Arrow";
                case NoteShape.Line: return "Shape: ━ Line";
                default: return "Shape: ● Circle";
            }
        }

        private delegate void IntSetter(int v);

        private NumberField AddSlider(FlowLayoutPanel flow, string name, int min, int max, int value, string unit, IntSetter set)
        {
            var f = new NumberField(name, min, max, value, unit, v => set(v));
            flow.Controls.Add(f);
            return f;
        }

        private int shownTiming = -1;

        private void ShowTiming()
        {
            var s = session.Timing;
            int key = s.Total * 2 + (s.Ready ? 1 : 0);
            if (key == shownTiming) return;
            shownTiming = key;
            int ms = s.MedianMs;
            timingLabel.Text = !s.Ready ? "Your clicks: need " + (TimingStats.Needed - s.Count) + " more to measure"
                : ms == 0 ? "Your clicks: right on time" : "Your clicks: " + Math.Abs(ms) + " ms " + (ms > 0 ? "late" : "early");
            timingButton.Enabled = s.Ready && ms != 0;
        }

        private static Button MakeButton(string text)
        {
            var b = new Button
            {
                Text = text,
                Width = 180,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Color.FromArgb(34, 34, 46),
                Margin = new Padding(0, 6, 0, 0)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 80);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(50, 50, 66);
            return b;
        }

        private static CheckBox MakeCheck(string text, bool isChecked)
        {
            return new CheckBox { Text = text, Checked = isChecked, AutoSize = true, ForeColor = Color.White, Margin = new Padding(0, 4, 0, 2) };
        }

        // ---------------- Capture protection & hotkeys ----------------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyAffinity(); // as early as possible: never captured, not even for one frame
            Native.RegisterHotKey(Handle, HOTKEY_TOGGLE_VISIBLE, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.H);
            Native.RegisterHotKey(Handle, HOTKEY_TOGGLE_HIDDEN, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.P);
            Native.RegisterHotKey(Handle, HOTKEY_RECORD, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, (uint)Keys.R);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE_VISIBLE);
            Native.UnregisterHotKey(Handle, HOTKEY_TOGGLE_HIDDEN);
            Native.UnregisterHotKey(Handle, HOTKEY_RECORD);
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
                else if (id == HOTKEY_TOGGLE_HIDDEN && hideCheck != null)
                {
                    hideCheck.Checked = !hideCheck.Checked;
                }
                else if (id == HOTKEY_RECORD)
                {
                    session.ToggleRecord();
                }
            }
            base.WndProc(ref m);
        }

        private void ApplyAffinity()
        {
            if (!IsHandleCreated) return;
            bool ok;
            if (settings.HideFromCapture)
            {
                ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
                if (!ok) ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_MONITOR); // pre-2004 Windows: black box
            }
            else ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_NONE);

            uint current;
            Native.GetWindowDisplayAffinity(Handle, out current);
            if (protectionLabel == null) return;
            if (!ok)
            {
                protectionLabel.Text = "● Protection failed (" + Marshal.GetLastWin32Error() + ")";
                protectionLabel.ForeColor = Color.FromArgb(255, 110, 110);
            }
            else if (current == Native.WDA_EXCLUDEFROMCAPTURE)
            {
                protectionLabel.Text = "● Hidden from recordings";
                protectionLabel.ForeColor = Color.FromArgb(90, 220, 140);
            }
            else if (current == Native.WDA_MONITOR)
            {
                protectionLabel.Text = "● Blacked out in recordings";
                protectionLabel.ForeColor = Color.FromArgb(120, 200, 255);
            }
            else
            {
                protectionLabel.Text = "● Visible to recordings";
                protectionLabel.ForeColor = Color.FromArgb(255, 110, 110);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyAffinity();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Application.Idle -= OnIdle;
            if (WindowState == FormWindowState.Normal)
            {
                settings.WindowX = Left; settings.WindowY = Top;
                settings.WindowW = Width; settings.WindowH = Height;
            }
            settings.Save();
            session.Shutdown();   // closing the guide saves an active take
            if (session.Recorder.PendingReplay != null || session.Recorder.LastError != null && session.Recorder.LastError.StartsWith("Saving failed"))
            {
                var answer = MessageBox.Show(this, session.Recorder.LastError + "\n\nClose anyway and lose this recording?",
                    "SYNC", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.No)
                {
                    e.Cancel = true;
                    Application.Idle += OnIdle;
                    return;
                }
            }
            session.Dispose();
            base.OnFormClosing(e);
        }
    }
}
