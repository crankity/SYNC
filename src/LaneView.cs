using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Sync
{
    // Draws the single osu!mania-style lane: circles fall from the top and reach the
    // ring at the bottom exactly on the frame you need to click. Rendering only reads
    // session state; it never touches the bridge. GDI objects and text are cached.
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
        private static readonly Color Muted = Color.FromArgb(150, 150, 170);
        private static readonly Color Accent = Color.FromArgb(120, 200, 255);

        private readonly Font fontSmall = new Font("Segoe UI", 8.5f);
        private readonly Font fontSmallBold = new Font("Segoe UI Semibold", 9f);
        private readonly Font fontAcc = new Font("Segoe UI Semibold", 11f);
        private readonly Font fontJudge = new Font("Segoe UI Black", 20f, FontStyle.Italic);
        private readonly Font fontCombo = new Font("Segoe UI Semibold", 16f);
        private readonly Font fontIcon = new Font("Segoe UI Symbol", 11f);
        private readonly Font fontMsg = new Font("Segoe UI", 9.5f);

        private readonly SolidBrush laneBrush = new SolidBrush(Color.FromArgb(16, 16, 22));
        private readonly SolidBrush barBrush = new SolidBrush(Color.FromArgb(24, 24, 32));
        private readonly SolidBrush noteBrush = new SolidBrush(Color.FromArgb(222, 230, 240));
        private readonly SolidBrush missBrush = new SolidBrush(Color.FromArgb(90, 255, 90, 90));
        private readonly SolidBrush holdBrush = new SolidBrush(Color.FromArgb(110, 200, 215, 235));
        private readonly SolidBrush holdMissBrush = new SolidBrush(Color.FromArgb(50, 255, 90, 90));
        private readonly SolidBrush mutedBrush = new SolidBrush(Muted);
        private readonly SolidBrush whiteBrush = new SolidBrush(Color.White);
        private readonly SolidBrush accentBrush = new SolidBrush(Accent);
        private readonly SolidBrush scratch = new SolidBrush(Color.White); // color changed per use
        private readonly Pen borderPen = new Pen(Color.FromArgb(60, 60, 80));
        private readonly Pen gripPen = new Pen(Color.FromArgb(90, 90, 110));
        private readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center };
        private readonly StringFormat centeredBoth = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        private readonly StringFormat ellipsis = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        // Text caches: rebuilt only when the underlying value changes.
        private int accKey = -1; private string accText = "";
        private int comboKey = -1; private string comboText = "";
        private long countdownKey = -1; private string countdownText = "";
        private int statusKey = -1; private string statusText = "";
        private int elKey = int.MinValue; private string elText = "";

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
            g.FillRectangle(laneBrush, lane);

            double tps = session.Tps;
            float r = Math.Min(w * 0.36f, 52f);
            float cx = w / 2f;
            float receptorY = lane.Bottom - r - 16;
            float spawnY = lane.Top - r;
            double cur = session.DisplayTick - settings.VisualOffsetMs / 1000.0 * tps;

            g.SetClip(lane);
            DrawNotes(g, lane, cx, r, receptorY, spawnY, cur, tps);
            DrawReceptor(g, cx, receptorY, r);
            DrawJudgement(g, lane, cx, receptorY);
            DrawCountdown(g, lane, cx, receptorY, r, cur, tps);
            DrawMessage(g, lane);
            DrawProgress(g, lane, cur);
            g.ResetClip();

            DrawTopBar(g, w);
            DrawStatus(g, w, h);
            DrawRestartBanner(g, lane);
            DrawToast(g, lane);

            g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);
            g.DrawLine(gripPen, w - 4, h - 10, w - 10, h - 4);
            g.DrawLine(gripPen, w - 4, h - 6, w - 6, h - 4);
        }

        private void DrawNotes(Graphics g, Rectangle lane, float cx, float r, float receptorY, float spawnY, double cur, double tps)
        {
            var chart = session.Chart;
            if (chart == null || session.CuesHidden) return;

            float pxPerMs = (receptorY - spawnY) / settings.ScrollMs;
            double aheadTicks = (receptorY - lane.Top + r) / pxPerMs / 1000.0 * tps;
            double behindTicks = (lane.Bottom - receptorY + r) / pxPerMs / 1000.0 * tps;

            // Binary search to the first possibly visible note (holds can start earlier).
            int start = chart.LowerBound(cur - behindTicks - chart.MaxHoldTicks);
            var notes = chart.Notes;
            for (int i = start; i < notes.Count; i++)
            {
                var n = notes[i];
                if (n.Tick > cur + aheadTicks) break;
                if (n.EndTick < cur - behindTicks) continue;

                bool hit = n.Judge != Judgement.None && n.Judge != Judgement.Miss;
                bool miss = n.Judge == Judgement.Miss;
                float yHead = LaneMath.NoteY(n.Tick, cur, tps, receptorY, spawnY, settings.ScrollMs);

                if (n.IsHold)
                {
                    float yTail = LaneMath.NoteY(n.EndTick, cur, tps, receptorY, spawnY, settings.ScrollMs);
                    float bodyBottom = hit ? Math.Min(yHead, receptorY) : yHead;
                    if (bodyBottom > yTail)
                    {
                        float bw = HoldWidth(r);
                        var body = new RectangleF(cx - bw / 2, yTail, bw, bodyBottom - yTail);
                        using (var path = Rounded(body, Math.Min(bw / 2, 10))) g.FillPath(miss ? holdMissBrush : holdBrush, path);
                    }
                }

                if (hit) continue; // hit heads disappear like osu!
                FillShape(g, miss ? missBrush : noteBrush, cx, yHead, r);
            }
        }

        private void DrawReceptor(Graphics g, float cx, float y, float r)
        {
            bool held = session.JumpHeld;
            scratch.Color = held ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(14, 14, 18);
            FillShape(g, scratch, cx, y, r);

            double since = session.Now - session.LastJudgeAt;
            if (session.LastJudge != Judgement.None && session.LastJudge != Judgement.Miss && since < 0.15)
            {
                int a = (int)(160 * (1 - since / 0.15));
                scratch.Color = Color.FromArgb(Math.Max(0, a), JudgeColor(session.LastJudge));
                FillShape(g, scratch, cx, y, r);
            }
            using (var pen = new Pen(held ? Color.White : Color.FromArgb(225, 225, 235), held ? 4.5f : 3.5f))
            {
                pen.LineJoin = LineJoin.Round;
                OutlineShape(g, pen, cx, y, r);
            }
        }

        // ---------------- Note / receptor shapes ----------------

        // Up arrow in a unit box centred on (0,0): head on top, shaft below.
        private static readonly PointF[] ArrowPoints =
        {
            new PointF(0f, -1f), new PointF(1f, 0.05f), new PointF(0.42f, 0.05f), new PointF(0.42f, 1f),
            new PointF(-0.42f, 1f), new PointF(-0.42f, 0.05f), new PointF(-1f, 0.05f)
        };
        private readonly PointF[] arrowScratch = new PointF[7];

        private PointF[] Arrow(float cx, float y, float r)
        {
            for (int i = 0; i < ArrowPoints.Length; i++)
                arrowScratch[i] = new PointF(cx + ArrowPoints[i].X * r, y + ArrowPoints[i].Y * r);
            return arrowScratch;
        }

        // Line notes: a flat bar across most of the lane.
        private RectangleF Bar(float cx, float y, float r)
        {
            float w = Math.Min(Width * 0.84f, r * 3.4f);
            float h = Math.Max(9f, r * 0.36f);
            return new RectangleF(cx - w / 2, y - h / 2, w, h);
        }

        private float HoldWidth(float r)
        {
            switch (settings.Shape)
            {
                case NoteShape.Arrow: return r * 0.84f;              // matches the arrow shaft
                case NoteShape.Line: return Bar(0, 0, r).Width * 0.55f;
                default: return r * 1.25f;
            }
        }

        private void FillShape(Graphics g, Brush b, float cx, float y, float r)
        {
            switch (settings.Shape)
            {
                case NoteShape.Arrow:
                    g.FillPolygon(b, Arrow(cx, y, r));
                    break;
                case NoteShape.Line:
                    var bar = Bar(cx, y, r);
                    using (var p = Rounded(bar, bar.Height / 2)) g.FillPath(b, p);
                    break;
                default:
                    g.FillEllipse(b, cx - r, y - r, r * 2, r * 2);
                    break;
            }
        }

        private void OutlineShape(Graphics g, Pen pen, float cx, float y, float r)
        {
            switch (settings.Shape)
            {
                case NoteShape.Arrow:
                    g.DrawPolygon(pen, Arrow(cx, y, r - 2));
                    break;
                case NoteShape.Line:
                    // Hit line across the lane; notes land on it exactly on time.
                    float margin = 6;
                    g.DrawLine(pen, margin, y, Width - margin, y);
                    var bar = Bar(cx, y, r);
                    g.DrawLine(pen, bar.Left, y - bar.Height / 2 - 3, bar.Left, y + bar.Height / 2 + 3);
                    g.DrawLine(pen, bar.Right, y - bar.Height / 2 - 3, bar.Right, y + bar.Height / 2 + 3);
                    break;
                default:
                    g.DrawEllipse(pen, cx - r + 2, y - r + 2, r * 2 - 4, r * 2 - 4);
                    break;
            }
        }

        private void DrawJudgement(Graphics g, Rectangle lane, float cx, float receptorY)
        {
            if (session.LastJudge == Judgement.None || session.CuesHidden) return;
            double t = session.Now - session.LastJudgeAt;
            if (t > 0.6) return;

            string text = JudgeText(session.LastJudge);
            float scale = t < 0.08 ? (float)(1.25 - t / 0.08 * 0.25) : 1f;
            int alpha = t < 0.4 ? 255 : (int)(255 * (1 - (t - 0.4) / 0.2));
            float y = lane.Top + (receptorY - lane.Top) * 0.42f;

            var state = g.Save();
            g.TranslateTransform(cx, y);
            g.ScaleTransform(scale, scale);
            SizeF sz = g.MeasureString(text, fontJudge);
            var rect = new RectangleF(-sz.Width / 2, -sz.Height / 2, sz.Width, sz.Height);
            scratch.Color = Color.FromArgb(alpha / 2, 0, 0, 0);
            g.DrawString(text, fontJudge, scratch, rect.X + 2, rect.Y + 2);
            if (session.LastJudge == Judgement.Perfect)
            {
                using (var grad = new LinearGradientBrush(rect, Color.FromArgb(alpha, 255, 250, 140), Color.FromArgb(alpha, 255, 180, 30), LinearGradientMode.Vertical))
                    g.DrawString(text, fontJudge, grad, rect.X, rect.Y);
            }
            else
            {
                scratch.Color = Color.FromArgb(alpha, JudgeColor(session.LastJudge));
                g.DrawString(text, fontJudge, scratch, rect.X, rect.Y);
            }
            g.Restore(state);

            if (settings.ShowEarlyLate && session.LastJudge != Judgement.Miss && session.LastJudge != Judgement.Perfect)
            {
                int key = (int)Math.Round(session.LastDeltaMs);
                if (key != elKey) { elKey = key; elText = (key < 0 ? "EARLY " : "LATE ") + Math.Abs(key) + "ms"; }
                scratch.Color = Color.FromArgb(alpha, key < 0 ? Color.FromArgb(120, 190, 255) : Color.FromArgb(255, 150, 110));
                SizeF s2 = g.MeasureString(elText, fontSmallBold);
                g.DrawString(elText, fontSmallBold, scratch, cx - s2.Width / 2, y + sz.Height / 2);
            }
        }

        private static string JudgeText(Judgement j)
        {
            switch (j)
            {
                case Judgement.Perfect: return "PERFECT!";
                case Judgement.Great: return "GREAT";
                case Judgement.Good: return "GOOD";
                case Judgement.Meh: return "MEH";
                default: return "MISS";
            }
        }

        private void DrawCountdown(Graphics g, Rectangle lane, float cx, float receptorY, float r, double cur, double tps)
        {
            var chart = session.Chart;
            if (chart == null || session.CuesHidden) return;

            if (session.Combo > 1)
            {
                if (session.Combo != comboKey) { comboKey = session.Combo; comboText = comboKey + "x"; }
                scratch.Color = Color.FromArgb(200, 255, 255, 255);
                g.DrawString(comboText, fontCombo, scratch, 8, lane.Top + 6);
            }

            int next = chart.UpperBound(cur);          // binary search, no scan
            int remaining = chart.Notes.Count - next;
            long key;
            if (remaining == 0) key = -2;
            else
            {
                int centis = (int)Math.Floor((chart.Notes[next].Tick - cur) / tps * 100.0);
                key = ((long)remaining << 32) | (uint)centis;
            }
            if (key != countdownKey)
            {
                countdownKey = key;
                countdownText = remaining == 0 ? "no clicks left"
                    : "next " + ((key & 0xffffffff) / 100.0).ToString("0.00") + "s  ·  " + remaining + " left";
            }
            SizeF s = g.MeasureString(countdownText, fontSmall);
            g.DrawString(countdownText, fontSmall, mutedBrush, cx - s.Width / 2, receptorY + r + 1);
        }

        private void DrawMessage(Graphics g, Rectangle lane)
        {
            string msg = null;
            if (session.Demo) msg = null;
            else if (session.Status == LinkStatus.IncompatibleVersion) msg = "SYNC Bridge version doesn't match this app.\n\nUpdate both to the same release.";
            else if (!session.Connected) msg = "Waiting for Geometry Dash…\n\nInstall the SYNC Bridge mod in Geode, then open a level.\n\nSettings ⚙ > Demo to try the lane.";
            else if (!session.InLevel) msg = "Connected to Geometry Dash.\n\nOpen a level to start.";
            else if (session.CuesHidden) msg = "Cues are hidden outside practice mode.\n\n(Settings > Only show in practice)";
            else if (session.Chart == null) msg = "No replay for this level yet.\n\nSettings ⚙ > Record, then play it in practice mode, or drop a .gdr macro here.";
            if (msg == null) return;

            var rect = new RectangleF(lane.Left + 14, lane.Top + 40, lane.Width - 28, lane.Height - 80);
            scratch.Color = Color.FromArgb(200, 200, 215);
            g.DrawString(msg, fontMsg, scratch, rect, centered);
        }

        private void DrawProgress(Graphics g, Rectangle lane, double cur)
        {
            var chart = session.Chart;
            if (chart == null || chart.LastTick <= 0 || session.CuesHidden) return;
            float p = (float)Math.Max(0, Math.Min(1, cur / chart.LastTick));
            float x = lane.Right - 7, top = lane.Top + 8, bottom = lane.Bottom - 8;
            scratch.Color = Color.FromArgb(40, 255, 255, 255);
            g.FillRectangle(scratch, x, top, 3, bottom - top);
            scratch.Color = Color.FromArgb(200, 170, 230, 240);
            g.FillRectangle(scratch, x, bottom - (bottom - top) * p, 3, (bottom - top) * p);
        }

        private void DrawTopBar(Graphics g, int w)
        {
            g.FillRectangle(barBrush, 0, 0, w, TopBar);
            CloseRect = new Rectangle(w - 28, 0, 28, TopBar);
            GearRect = new Rectangle(w - 54, 0, 26, TopBar);
            g.DrawString("✕", fontIcon, mutedBrush, CloseRect.X + 6, 6);
            g.DrawString("⚙", fontIcon, mutedBrush, GearRect.X + 4, 5);

            int key = (int)Math.Round(session.Accuracy * 100);
            if (key != accKey) { accKey = key; accText = (key / 100.0).ToString("0.00") + "%"; }
            SizeF accSize = g.MeasureString(accText, fontAcc);
            float accX = GearRect.X - accSize.Width - 2;
            g.DrawString(accText, fontAcc, whiteBrush, accX, 5);

            float left = 6;
            if (session.Recorder.State == RecorderState.Recording || session.Recorder.State == RecorderState.Armed)
            {
                bool rec = session.Recorder.State == RecorderState.Recording;
                bool blink = rec && ((int)(session.Now * 2) & 1) == 0;
                scratch.Color = rec ? (blink ? Color.FromArgb(255, 70, 70) : Color.FromArgb(160, 40, 40)) : Color.FromArgb(240, 200, 90);
                g.FillEllipse(scratch, left, 10, 10, 10);
                left += 14;
            }
            string title = string.IsNullOrEmpty(session.Title) ? "SYNC" : session.Title;
            var titleRect = new RectangleF(left, 8, Math.Max(10, accX - left - 4), 16);
            g.DrawString(title, fontSmallBold, accentBrush, titleRect, ellipsis);
        }

        private void DrawStatus(Graphics g, int w, int h)
        {
            int y = h - StatusBar;
            g.FillRectangle(barBrush, 0, y, w, StatusBar);

            int state;
            Color dot;
            if (session.Demo) { state = 1; dot = Accent; }
            else if (session.Status == LinkStatus.IncompatibleVersion) { state = 2; dot = Color.FromArgb(255, 110, 110); }
            else if (!session.Connected) { state = 3; dot = Color.FromArgb(255, 110, 110); }
            else if (!session.InLevel) { state = 4; dot = Color.FromArgb(240, 200, 90); }
            else if (session.GameIdle) { state = 5; dot = Color.FromArgb(240, 200, 90); }
            else { state = 6; dot = Color.FromArgb(90, 220, 140); }

            var rec = session.Recorder;
            int key = state | (session.Practice ? 1 << 4 : 0) | (session.Paused ? 1 << 5 : 0) | (session.Dead ? 1 << 6 : 0)
                      | ((int)rec.State << 7) | (settings.HideFromCapture ? 0 : 1 << 9) | (Math.Min(rec.Count, 99999) << 10);
            if (key != statusKey)
            {
                statusKey = key;
                string s;
                switch (state)
                {
                    case 1: s = "demo"; break;
                    case 2: s = "bridge version mismatch"; break;
                    case 3: s = "game not running"; break;
                    case 4: s = "in menus"; break;
                    case 5: s = "game idle (paused/minimized)"; break;
                    default:
                        s = (session.Practice ? "practice" : "normal") + (session.Paused ? " · paused" : "") + (session.Dead ? " · dead" : "");
                        break;
                }
                if (rec.State == RecorderState.Recording) s = "REC " + rec.Count + " · " + s;
                else if (rec.State == RecorderState.Armed) s = "armed · " + s;
                if (!settings.HideFromCapture) s += " · VISIBLE";
                statusText = s;
            }
            scratch.Color = dot;
            g.FillEllipse(scratch, 7, y + 7, 8, 8);
            g.DrawString(statusText, fontSmall, mutedBrush, 19, y + 3);
        }

        // Stays up until fixed: with the old mod loaded, start positions can't be detected.
        private void DrawRestartBanner(Graphics g, Rectangle lane)
        {
            if (!session.NeedsGameRestart) return;
            var rect = new RectangleF(lane.Left + 1, lane.Top, lane.Width - 2, 52);
            scratch.Color = Color.FromArgb(240, 150, 40, 40);
            g.FillRectangle(scratch, rect);
            g.DrawString("Restart Geometry Dash to finish the SYNC update. Start pos won't work until then.", fontSmall, whiteBrush, rect, centeredBoth);
        }

        private void DrawToast(Graphics g, Rectangle lane)
        {
            if (session.Toast == null) return;
            double t = session.Now - session.ToastAt;
            double life = session.ToastSeconds;
            if (t > life) { session.Toast = null; return; }
            int alpha = t < life - 0.5 ? 235 : (int)(235 * (1 - (t - (life - 0.5)) / 0.5));
            var rect = new RectangleF(lane.Left + 8, lane.Bottom - 90, lane.Width - 16, 70);
            using (var path = Rounded(rect, 8))
            {
                scratch.Color = Color.FromArgb(alpha, 34, 34, 46);
                g.FillPath(scratch, path);
            }
            scratch.Color = Color.FromArgb(alpha, 230, 230, 240);
            g.DrawString(session.Toast, fontSmall, scratch, rect, centeredBoth);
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
                laneBrush.Dispose(); barBrush.Dispose(); noteBrush.Dispose(); missBrush.Dispose();
                holdBrush.Dispose(); holdMissBrush.Dispose(); mutedBrush.Dispose(); whiteBrush.Dispose();
                accentBrush.Dispose(); scratch.Dispose(); borderPen.Dispose(); gripPen.Dispose();
                centered.Dispose(); centeredBoth.Dispose(); ellipsis.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
