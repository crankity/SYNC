using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Sync
{
    // Look of the notes and the receptor they land in.
    internal enum NoteShape { Circle, Arrow, Line }

    // Small key=value settings file in %APPDATA%\SYNC\settings.ini
    internal sealed class Settings
    {
        public bool HideFromCapture = true;
        public bool AlwaysOnTop = true;
        public int OpacityPercent = 100;
        public int ScrollMs = 350;          // how far ahead notes appear
        public int VisualOffsetMs = 0;      // + moves notes later on screen
        public bool ShowEarlyLate = true;
        public bool PracticeOnly = false;
        public NoteShape Shape = NoteShape.Circle;
        public int WindowX = int.MinValue, WindowY = int.MinValue;
        public int WindowW = 220, WindowH = 560;

        public static string AppDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SYNC"); }
        }

        private static string FilePath { get { return Path.Combine(AppDir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                s.HideFromCapture = B(d, "hideFromCapture", s.HideFromCapture);
                s.AlwaysOnTop = B(d, "alwaysOnTop", s.AlwaysOnTop);
                s.OpacityPercent = Clamp(I(d, "opacity", s.OpacityPercent), 20, 100);
                // Before timing v2 these ran at twice the labelled speed; halve them so the lane looks the same.
                int div = I(d, "timingVersion", 1) < 2 ? 2 : 1;
                s.ScrollMs = Clamp(I(d, "scrollMs", s.ScrollMs * div) / div, 125, 2000);
                s.VisualOffsetMs = Clamp(I(d, "visualOffsetMs", s.VisualOffsetMs) / div, -200, 200);
                s.ShowEarlyLate = B(d, "showEarlyLate", s.ShowEarlyLate);
                s.PracticeOnly = B(d, "practiceOnly", s.PracticeOnly);
                string shape;
                NoteShape parsed;
                if (d.TryGetValue("shape", out shape) && Enum.TryParse(shape, true, out parsed) && Enum.IsDefined(typeof(NoteShape), parsed))
                    s.Shape = parsed;
                s.WindowX = I(d, "x", s.WindowX);
                s.WindowY = I(d, "y", s.WindowY);
                s.WindowW = Clamp(I(d, "w", s.WindowW), 140, 2000);
                s.WindowH = Clamp(I(d, "h", s.WindowH), 280, 3000);
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                var lines = new List<string>
                {
                    "hideFromCapture=" + HideFromCapture,
                    "alwaysOnTop=" + AlwaysOnTop,
                    "opacity=" + OpacityPercent,
                    "timingVersion=2",
                    "scrollMs=" + ScrollMs,
                    "visualOffsetMs=" + VisualOffsetMs,
                    "showEarlyLate=" + ShowEarlyLate,
                    "practiceOnly=" + PracticeOnly,
                    "shape=" + Shape,
                    "x=" + WindowX, "y=" + WindowY, "w=" + WindowW, "h=" + WindowH
                };
                File.WriteAllLines(FilePath, lines.ToArray());
            }
            catch (Exception) { }
        }

        private static bool B(Dictionary<string, string> d, string k, bool def)
        {
            string v; bool r;
            return d.TryGetValue(k, out v) && bool.TryParse(v, out r) ? r : def;
        }

        private static int I(Dictionary<string, string> d, string k, int def)
        {
            string v; int r;
            return d.TryGetValue(k, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        private static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }
}
