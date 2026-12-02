using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Sync
{
    // Draws the single osu!mania-style lane: circles fall from the top and reach the
    // ring at the bottom exactly on the tick you need to click.
    internal sealed class LaneView : Control
    {
        public const int TopBar = 30;
        public const int StatusBar = 22;
        private const int Grip = 14;

        private readonly Session session;
        private readonly Settings settings;

        public Rectangle GearRect { get; private set; }
        public Rectangle CloseRect { get; private set; }

        private static readonly Color Bg = Color.FromArgb(10, 10, 14);
        private static readonly Color LaneBg = Color.FromArgb(16, 16, 22);
        private static readonly Color BarBg = Color.FromArgb(24, 24, 32);
        private static readonly Color NoteFill = Color.FromArgb(222, 230, 240);
        private static readonly Color Muted = Color.FromArgb(150, 150, 170);
        private static readonly Color Accent = Color.FromArgb(120, 200, 255);

        private readonly Font fontSmall = new Font("Segoe UI", 8.5f);
        private readonly Font fontSmallBold = new Font("Segoe UI Semibold", 9f);
        private readonly Font fontAcc = new Font("Segoe UI Semibold", 11f);
        private readonly Font fontJudge = new Font("Segoe UI Black", 20f, FontStyle.Italic);
        private readonly Font fontCombo = new Font("Segoe UI Semibold", 16f);
        private readonly Font fontIcon = new Font("Segoe UI Symbol", 11f);
        private readonly Font fontMsg = new Font("Segoe UI", 9.5f);

        public LaneView(Session session, Settings settings)
        {
            this.session = session;
            this.settings = settings;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Bg;
        }

        public bool InGrip(Point p) { return p.X >= Width - Grip && p.Y >= Height - Grip; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Bg);

            int w = Width, h = Height;
            var lane = new Rectangle(0, TopBar, w, h - TopBar - StatusBar);
            using (var b = new SolidBrush(LaneBg)) g.FillRectangle(b, lane);

            double tps = session.Tps;
            float r = Math.Min(w * 0.36f, 52f);
            float cx = w / 2f;
            float receptorY = lane.Bottom - r - 16;
            float spawnY = lane.Top - r;
            float pxPerMs = (receptorY - spawnY) / settings.ScrollMs;
            double cur = session.DisplayTick - settings.VisualOffsetMs / 1000.0 * tps;

            g.SetClip(lane);
            DrawNotes(g, lane, cx, r, receptorY, pxPerMs, cur, tps);
            DrawReceptor(g, cx, receptorY, r);
            DrawJudgement(g, lane, cx, receptorY);
            DrawCountdown(g, lane, cx, receptorY, r, cur, tps);
            DrawMessage(g, lane);
            DrawProgress(g, lane, cur);
            g.ResetClip();

            DrawTopBar(g, w);
            DrawStatus(g, w, h);
            DrawToast(g, lane);

            using (var pen = new Pen(Color.FromArgb(60, 60, 80))) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
            using (var pen = new Pen(Color.FromArgb(90, 90, 110)))
            {
                g.DrawLine(pen, w - 4, h - 10, w - 10, h - 4);
                g.DrawLine(pen, w - 4, h - 6, w - 6, h - 4);
            }
        }

        private void DrawNotes(Graphics g, Rectangle lane, float cx, float r, float receptorY, float pxPerMs, double cur, double tps)
        {
            var chart = session.Chart;
            if (chart == null || session.CuesHidden) return;

            double aheadTicks = (receptorY - lane.Top + r) / pxPerMs / 1000.0 * tps;
            double behindTicks = (lane.Bottom - receptorY + r) / pxPerMs / 1000.0 * tps;

            using (var noteBrush = new SolidBrush(NoteFill))
            using (var missBrush = new SolidBrush(Color.FromArgb(90, 255, 90, 90)))
            using (var holdBrush = new SolidBrush(Color.FromArgb(110, 200, 215, 235)))
            using (var holdMissBrush = new SolidBrush(Color.FromArgb(50, 255, 90, 90)))
            {
                foreach (var n in chart.Notes)
                {
                    if (n.EndTick < cur - behindTicks) continue;
                    if (n.Tick > cur + aheadTicks) break;

                    bool hit = n.Judge != Judgement.None && n.Judge != Judgement.Miss;
                    bool miss = n.Judge == Judgement.Miss;
                    float yHead = Y(n.Tick, cur, tps, receptorY, pxPerMs);

                    if (n.IsHold)
                    {
                        float yTail = Y(n.EndTick, cur, tps, receptorY, pxPerMs);
                        float bodyBottom = hit ? Math.Min(yHead, receptorY) : yHead;
                        if (bodyBottom > yTail)
                        {
                            float bw = r * 1.25f;
                            var body = new RectangleF(cx - bw / 2, yTail, bw, bodyBottom - yTail);
                            using (var path = Rounded(body, bw / 2)) g.FillPath(miss ? holdMissBrush : holdBrush, path);
                        }
                    }

                    if (hit) continue; // hit heads disappear like osu!
                    g.FillEllipse(miss ? missBrush : noteBrush, cx - r, yHead - r, r * 2, r * 2);
                }
            }
        }

        private static float Y(int tick, double cur, double tps, float receptorY, float pxPerMs)
        {
            return receptorY - (float)((tick - cur) / tps * 1000.0) * pxPerMs;
        }

        private void DrawReceptor(Graphics g, float cx, float y, float r)
        {
            bool held = session.JumpHeld;
            Color flash = Color.Empty;
            double since = SinceSeconds(session.LastJudgeAt);
            if (session.LastJudge != Judgement.None && session.LastJudge != Judgement.Miss && since < 0.15)
                flash = JudgeColor(session.LastJudge);

            using (var fill = new SolidBrush(held ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(14, 14, 18)))
                g.FillEllipse(fill, cx - r, y - r, r * 2, r * 2);
            if (flash != Color.Empty)
            {
                int a = (int)(160 * (1 - since / 0.15));
                using (var fb = new SolidBrush(Color.FromArgb(Math.Max(0, a), flash)))
                    g.FillEllipse(fb, cx - r, y - r, r * 2, r * 2);
            }
            using (var pen = new Pen(held ? Color.White : Color.FromArgb(225, 225, 235), held ? 4.5f : 3.5f))
                g.DrawEllipse(pen, cx - r + 2, y - r + 2, r * 2 - 4, r * 2 - 4);
        }

        private void DrawJudgement(Graphics g, Rectangle lane, float cx, float receptorY)
        {
            if (session.LastJudge == Judgement.None || session.CuesHidden) return;
            double t = SinceSeconds(session.LastJudgeAt);
            if (t > 0.6) return;

            string text = session.LastJudge == Judgement.Perfect ? "PERFECT!" : session.LastJudge.ToString().ToUpperInvariant();
            float scale = t < 0.08 ? (float)(1.25 - t / 0.08 * 0.25) : 1f;
            int alpha = t < 0.4 ? 255 : (int)(255 * (1 - (t - 0.4) / 0.2));
            float y = lane.Top + (receptorY - lane.Top) * 0.42f;

            var state = g.Save();
            g.TranslateTransform(cx, y);
            g.ScaleTransform(scale, scale);
            SizeF sz = g.MeasureString(text, fontJudge);
            var rect = new RectangleF(-sz.Width / 2, -sz.Height / 2, sz.Width, sz.Height);
            using (var shadow = new SolidBrush(Color.FromArgb(alpha / 2, 0, 0, 0)))
                g.DrawString(text, fontJudge, shadow, rect.X + 2, rect.Y + 2);
            if (session.LastJudge == Judgement.Perfect)
            {
                using (var grad = new LinearGradientBrush(rect, Color.FromArgb(alpha, 255, 250, 140), Color.FromArgb(alpha, 255, 180, 30), LinearGradientMode.Vertical))
                    g.DrawString(text, fontJudge, grad, rect.X, rect.Y);
            }
            else
            {
                using (var b = new SolidBrush(Color.FromArgb(alpha, JudgeColor(session.LastJudge))))
                    g.DrawString(text, fontJudge, b, rect.X, rect.Y);
            }
            g.Restore(state);

            if (settings.ShowEarlyLate && session.LastJudge != Judgement.Miss && session.LastJudge != Judgement.Perfect)
            {
                string el = (session.LastDeltaMs < 0 ? "EARLY " : "LATE ") + Math.Abs(session.LastDeltaMs).ToString("0") + "ms";
                using (var b = new SolidBrush(Color.FromArgb(alpha, session.LastDeltaMs < 0 ? Color.FromArgb(120, 190, 255) : Color.FromArgb(255, 150, 110))))
                {
                    SizeF s2 = g.MeasureString(el, fontSmallBold);
                    g.DrawString(el, fontSmallBold, b, cx - s2.Width / 2, y + sz.Height / 2);
                }
            }
        }

        private void DrawCountdown(Graphics g, Rectangle lane, float cx, float receptorY, float r, double cur, double tps)
        {
            var chart = session.Chart;
            if (chart == null || session.CuesHidden) return;

            if (session.Combo > 1)
            {
                string combo = session.Combo + "x";
                using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    g.DrawString(combo, fontCombo, b, 8, lane.Top + 6);
            }

            Note next = null;
            int remaining = 0;
            foreach (var n in chart.Notes)
            {
                if (n.Tick > cur) { if (next == null) next = n; remaining++; }
            }
            string text;
            if (next == null) text = "no clicks left";
            else
            {
                double ms = (next.Tick - cur) / tps * 1000.0;
                text = "next " + (ms / 1000.0).ToString("0.00") + "s  ·  " + remaining + " left";
            }
            using (var b = new SolidBrush(Muted))
            {
                SizeF s = g.MeasureString(text, fontSmall);
                g.DrawString(text, fontSmall, b, cx - s.Width / 2, receptorY + r + 1);
            }
        }

        private void DrawMessage(Graphics g, Rectangle lane)
        {
            string msg = null;
            var snap = session.Snap;
            if (session.Demo) msg = null;
            else if (!snap.Connected) msg = "Waiting for Geometry Dash…\n\nInstall the SYNC Bridge mod in Geode, then open a level.\n\nSettings ⚙ > Demo to try the lane.";
            else if (!snap.InLevel) msg = "Connected to Geometry Dash.\n\nOpen a level to start.";
            else if (session.CuesHidden) msg = "Cues are hidden outside practice mode.\n\n(Settings > Only show in practice)";
            else if (session.Chart == null) msg = "No chart for this level yet.\n\nFinish it once (practice mode works) and your clicks become the chart, or drop a .gdr macro here.";
            if (msg == null) return;

            var rect = new RectangleF(lane.Left + 14, lane.Top + 40, lane.Width - 28, lane.Height - 80);
            using (var b = new SolidBrush(Color.FromArgb(200, 200, 215)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(msg, fontMsg, b, rect, sf);
        }

        private void DrawProgress(Graphics g, Rectangle lane, double cur)
        {
            var chart = session.Chart;
            if (chart == null || chart.LastTick <= 0 || session.CuesHidden) return;
            float p = (float)Math.Max(0, Math.Min(1, cur / chart.LastTick));
            float x = lane.Right - 7, top = lane.Top + 8, bottom = lane.Bottom - 8;
            using (var bg = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(bg, x, top, 3, bottom - top);
            using (var fg = new SolidBrush(Color.FromArgb(200, 170, 230, 240)))
                g.FillRectangle(fg, x, bottom - (bottom - top) * p, 3, (bottom - top) * p);
        }

        private void DrawTopBar(Graphics g, int w)
        {
            using (var b = new SolidBrush(BarBg)) g.FillRectangle(b, 0, 0, w, TopBar);
            CloseRect = new Rectangle(w - 28, 0, 28, TopBar);
            GearRect = new Rectangle(w - 54, 0, 26, TopBar);
            using (var b = new SolidBrush(Muted))
            {
                g.DrawString("✕", fontIcon, b, CloseRect.X + 6, 6);
                g.DrawString("⚙", fontIcon, b, GearRect.X + 4, 5);
            }

            double acc; int judged; int[] counts;
            session.GetStats(out acc, out judged, out counts);
            string accText = acc.ToString("0.00") + "%";
            SizeF accSize = g.MeasureString(accText, fontAcc);
            float accX = GearRect.X - accSize.Width - 2;
            using (var b = new SolidBrush(Color.White)) g.DrawString(accText, fontAcc, b, accX, 5);

            string title = session.Title;
            if (string.IsNullOrEmpty(title)) title = "SYNC";
            var titleRect = new RectangleF(6, 8, Math.Max(10, accX - 10), 16);
            using (var b = new SolidBrush(Accent))
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(title, fontSmallBold, b, titleRect, sf);
        }

        private void DrawStatus(Graphics g, int w, int h)
        {
            int y = h - StatusBar;
            using (var b = new SolidBrush(BarBg)) g.FillRectangle(b, 0, y, w, StatusBar);
            var snap = session.Snap;
            Color dot;
            string text;
            if (session.Demo) { dot = Accent; text = "demo"; }
            else if (!snap.Connected) { dot = Color.FromArgb(255, 110, 110); text = "not connected"; }
            else if (!snap.InLevel) { dot = Color.FromArgb(240, 200, 90); text = "in menus"; }
            else
            {
                dot = Color.FromArgb(90, 220, 140);
                text = (snap.Practice ? "practice" : "normal") + (snap.Paused ? " · paused" : "") + (snap.Dead ? " · dead" : "");
            }
            if (!settings.HideFromCapture) text += " · VISIBLE";
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, 7, y + 7, 8, 8);
            using (var b = new SolidBrush(Muted)) g.DrawString(text, fontSmall, b, 19, y + 3);
        }

        private void DrawToast(Graphics g, Rectangle lane)
        {
            if (session.Toast == null) return;
            double t = SinceSeconds(session.ToastAt);
            if (t > 4) { session.Toast = null; return; }
            int alpha = t < 3.5 ? 235 : (int)(235 * (1 - (t - 3.5) / 0.5));
            var rect = new RectangleF(lane.Left + 8, lane.Bottom - 74, lane.Width - 16, 54);
            using (var path = Rounded(rect, 8))
            using (var b = new SolidBrush(Color.FromArgb(alpha, 34, 34, 46)))
                g.FillPath(b, path);
            using (var b = new SolidBrush(Color.FromArgb(alpha, 230, 230, 240)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(session.Toast, fontSmall, b, rect, sf);
        }

        public static Color JudgeColor(Judgement j)
        {
            switch (j)
            {
                case Judgement.Perfect: return Color.FromArgb(255, 225, 80);
                case Judgement.Great: return Color.FromArgb(110, 230, 120);
                case Judgement.Good: return Color.FromArgb(90, 170, 255);
                case Judgement.Meh: return Color.FromArgb(175, 175, 185);
                default: return Color.FromArgb(255, 80, 80);
            }
        }

        private static double SinceSeconds(long stamp)
        {
            return (Stopwatch.GetTimestamp() - stamp) / (double)Stopwatch.Frequency;
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fontSmall.Dispose(); fontSmallBold.Dispose(); fontAcc.Dispose(); fontJudge.Dispose();
                fontCombo.Dispose(); fontIcon.Dispose(); fontMsg.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
