using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Sync
{
    internal struct InputEv
    {
        public int Frame;   // simulation tick
        public bool Down;
        public InputEv(int frame, bool down) { Frame = frame; Down = down; }
    }

    // Versioned replay file (*.cguide.json). Contains only the surviving input timeline
    // and level metadata: no checkpoint snapshots, positions or physics.
    internal sealed class Replay
    {
        public const int CurrentVersion = 1;
        public const double SupportedTps = 240;

        public int Version = CurrentVersion;
        public int LevelId;
        public string LevelName = "";
        public double Tps = SupportedTps;
        public List<InputEv> Inputs = new List<InputEv>();

        public string ToJson()
        {
            var sb = new StringBuilder(64 + Inputs.Count * 32);
            sb.Append("{\n");
            sb.Append("  \"Version\": ").Append(Version.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"LevelId\": ").Append(LevelId.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"LevelName\": ").Append(JsonString(LevelName)).Append(",\n");
            sb.Append("  \"Tps\": ").Append(Tps.ToString("R", CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("  \"Inputs\": [");
            for (int i = 0; i < Inputs.Count; i++)
            {
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    { \"Frame\": ").Append(Inputs[i].Frame.ToString(CultureInfo.InvariantCulture))
                  .Append(", \"Down\": ").Append(Inputs[i].Down ? "true" : "false").Append(" }");
            }
            sb.Append(Inputs.Count > 0 ? "\n  ]\n}\n" : "]\n}\n");
            return sb.ToString();
        }

        private static string JsonString(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        // Parses and validates. Returns null with an error message when the file is not acceptable.
        public static Replay FromJson(string json, out string error)
        {
            error = null;
            object root;
            try
            {
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 16 };
                root = js.DeserializeObject(json);
            }
            catch (Exception ex) { error = "Invalid JSON: " + ex.Message; return null; }

            var map = root as IDictionary<string, object>;
            if (map == null) { error = "Top level must be an object"; return null; }

            int version;
            if (!TryInt(map, "Version", out version)) { error = "Missing Version"; return null; }
            if (version != CurrentVersion) { error = "Unsupported format version " + version; return null; }

            var r = new Replay { Version = version };
            if (!TryInt(map, "LevelId", out r.LevelId)) { error = "Missing LevelId"; return null; }
            object name;
            if (!map.TryGetValue("LevelName", out name) || !(name is string)) { error = "Missing LevelName"; return null; }
            r.LevelName = (string)name;

            object tpsObj;
            if (!map.TryGetValue("Tps", out tpsObj) || !IsNumber(tpsObj)) { error = "Missing Tps"; return null; }
            r.Tps = Convert.ToDouble(tpsObj, CultureInfo.InvariantCulture);
            if (Math.Abs(r.Tps - SupportedTps) > 1e-9) { error = "Unsupported TPS " + r.Tps; return null; }

            object inputsObj;
            if (!map.TryGetValue("Inputs", out inputsObj)) { error = "Missing Inputs"; return null; }
            var list = inputsObj as IList;
            if (list == null) { error = "Inputs must be an array"; return null; }
            if (list.Count > ReplayStore.MaxInputs) { error = "Too many inputs (" + list.Count + ")"; return null; }

            int prev = -1;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i] as IDictionary<string, object>;
                int frame;
                object down;
                if (item == null || !TryInt(item, "Frame", out frame) || !item.TryGetValue("Down", out down) || !(down is bool))
                {
                    error = "Invalid input entry #" + i;
                    return null;
                }
                if (frame < 0) { error = "Negative frame in input #" + i; return null; }
                if (frame < prev) { error = "Inputs are not in chronological order at #" + i; return null; }
                prev = frame;
                r.Inputs.Add(new InputEv(frame, (bool)down));
            }
            return r;
        }

        private static bool IsNumber(object o)
        {
            return o is int || o is long || o is decimal || o is double || o is float;
        }

        private static bool TryInt(IDictionary<string, object> m, string key, out int value)
        {
            value = 0;
            object o;
            if (!m.TryGetValue(key, out o) || !IsNumber(o)) return false;
            decimal d = Convert.ToDecimal(o, CultureInfo.InvariantCulture);
            if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) return false;
            value = (int)d;
            return true;
        }
    }

    // replays folder: <sanitized level name>_<id>_<yyyyMMdd-HHmmss>.cguide.json
    internal static class ReplayStore
    {
        public const long MaxFileBytes = 32L * 1024 * 1024;
        public const int MaxInputs = 2000000;
        public const string Extension = ".cguide.json";

        private static string dir;

        public static string Dir
        {
            get { return dir ?? Path.Combine(Settings.AppDir, "replays"); }
            set { dir = value; }   // tests point this at a temp folder
        }

        public static string Sanitize(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (char.IsLetterOrDigit(c) || c == '-') sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                if (sb.Length >= 48) break;
            }
            string s = sb.ToString().Trim('_');
            return s.Length == 0 ? "level" : s;
        }

        // Writes to a temp file first, then moves it into place. Throws on failure.
        public static string Save(Replay r, DateTime when)
        {
            if (r.Inputs.Count == 0) throw new InvalidOperationException("Empty recording");
            Directory.CreateDirectory(Dir);
            string baseName = Sanitize(r.LevelName) + "_" + r.LevelId + "_" + when.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(Dir, baseName + Extension);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(Dir, baseName + "-" + n + Extension);

            string tmp = path + ".tmp";
            File.WriteAllText(tmp, r.ToJson(), new UTF8Encoding(false));
            File.Move(tmp, path);
            return path;
        }

        public static Replay Load(string path, out string error)
        {
            error = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { error = "File not found"; return null; }
                if (info.Length > MaxFileBytes) { error = "File too large"; return null; }
                return Replay.FromJson(File.ReadAllText(path, Encoding.UTF8), out error);
            }
            catch (Exception ex)
            {
                error = "Could not read file: " + ex.Message;
                return null;
            }
        }

        // Newest valid replay whose LevelId AND LevelName both match. Called on level entry, not per frame.
        public static Replay FindLatest(int levelId, string levelName, out string path)
        {
            path = null;
            if (!Directory.Exists(Dir)) return null;
            string[] files;
            try { files = Directory.GetFiles(Dir, Sanitize(levelName) + "_" + levelId + "_*" + Extension); }
            catch (Exception) { return null; }
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = files.Length - 1; i >= 0; i--)
            {
                string err;
                var r = Load(files[i], out err);
                if (r != null && r.LevelId == levelId && r.LevelName == levelName) { path = files[i]; return r; }
            }
            return null;
        }
    }
}
