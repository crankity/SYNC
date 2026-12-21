using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Sync
{
    // Reads GDR v1 replay files (.gdr) as written by zBot 3, xdBot and others:
    // MessagePack, or JSON as a fallback. Only player 1's jump button is used.
    internal sealed class ImportedMacro
    {
        public int LevelId;
        public string LevelName = "";
        public string Bot = "";
        public double Framerate = 240;
        public List<InputEv> Inputs = new List<InputEv>();
    }

    internal static class GdrImport
    {
        public static ImportedMacro Load(string path, out string error)
        {
            error = null;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                object root = LooksLikeJson(data) ? ParseJson(data) : new MsgPackReader(data).Read();
                var map = root as IDictionary;
                if (map == null) { error = "Not a GDR replay (unsupported format, maybe GDR2?)"; return null; }

                var m = new ImportedMacro();
                m.Framerate = Num(Get(map, "framerate"), 240);
                if (m.Framerate <= 1) m.Framerate = 240;
                var level = Get(map, "level") as IDictionary;
                if (level != null)
                {
                    m.LevelId = (int)Num(Get(level, "id"), 0);
                    m.LevelName = Convert.ToString(Get(level, "name") ?? "");
                }
                var bot = Get(map, "bot") as IDictionary;
                if (bot != null) m.Bot = Convert.ToString(Get(bot, "name") ?? "");

                var inputs = Get(map, "inputs") as IList;
                if (inputs == null) { error = "Replay has no inputs list"; return null; }
                foreach (object o in inputs)
                {
                    var inp = o as IDictionary;
                    if (inp == null) continue;
                    int btn = (int)Num(Get(inp, "btn"), 1);
                    bool p2 = Bool(Get(inp, "2p"));
                    if (btn != 1 || p2) continue;
                    double frame = Num(Get(inp, "frame"), -1);
                    if (frame < 0) continue;
                    m.Inputs.Add(new InputEv((int)Math.Round(frame), Bool(Get(inp, "down"))));
                }
                if (m.Inputs.Count == 0) { error = "Replay has no player-1 jump inputs"; return null; }
                m.Inputs = FrameRate.ToNative(m.Inputs, m.Framerate);
                return m;
            }
            catch (Exception ex)
            {
                error = "Could not read replay: " + ex.Message;
                return null;
            }
        }

        private static bool LooksLikeJson(byte[] d)
        {
            foreach (byte b in d)
            {
                if (b == ' ' || b == '\t' || b == '\r' || b == '\n' || b == 0xEF || b == 0xBB || b == 0xBF) continue;
                return b == '{';
            }
            return false;
        }

        private static object ParseJson(byte[] d)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
            return js.DeserializeObject(Encoding.UTF8.GetString(d));
        }

        private static object Get(IDictionary m, string key) { return m.Contains(key) ? m[key] : null; }

        private static double Num(object o, double def)
        {
            if (o == null) return def;
            try { return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { return def; }
        }

        private static bool Bool(object o)
        {
            if (o == null) return false;
            if (o is bool) return (bool)o;
            return Num(o, 0) != 0;
        }
    }

    // Minimal MessagePack decoder (maps -> Dictionary<string,object>, arrays -> List<object>).
    internal sealed class MsgPackReader
    {
        private readonly byte[] d;
        private int p;

        public MsgPackReader(byte[] data) { d = data; }

        public object Read()
        {
            byte b = d[p++];
            if (b <= 0x7f) return (long)b;
            if (b >= 0xe0) return (long)(sbyte)b;
            if (b >= 0x80 && b <= 0x8f) return Map(b & 0x0f);
            if (b >= 0x90 && b <= 0x9f) return Arr(b & 0x0f);
            if (b >= 0xa0 && b <= 0xbf) return Str(b & 0x1f);
            switch (b)
            {
                case 0xc0: return null;
                case 0xc2: return false;
                case 0xc3: return true;
                case 0xc4: return Bin(U(1));
                case 0xc5: return Bin(U(2));
                case 0xc6: return Bin(U(4));
                case 0xc7: { int n = U(1); p += 1 + n; return null; }
                case 0xc8: { int n = U(2); p += 1 + n; return null; }
                case 0xc9: { int n = U(4); p += 1 + n; return null; }
                case 0xca: { var bytes = Take(4); Array.Reverse(bytes); return (double)BitConverter.ToSingle(bytes, 0); }
                case 0xcb: { var bytes = Take(8); Array.Reverse(bytes); return BitConverter.ToDouble(bytes, 0); }
                case 0xcc: return (long)U(1);
                case 0xcd: return (long)U(2);
                case 0xce: return (long)(uint)U(4);
                case 0xcf: { var bytes = Take(8); Array.Reverse(bytes); return (long)BitConverter.ToUInt64(bytes, 0); }
                case 0xd0: return (long)(sbyte)d[p++];
                case 0xd1: { var bytes = Take(2); Array.Reverse(bytes); return (long)BitConverter.ToInt16(bytes, 0); }
                case 0xd2: { var bytes = Take(4); Array.Reverse(bytes); return (long)BitConverter.ToInt32(bytes, 0); }
                case 0xd3: { var bytes = Take(8); Array.Reverse(bytes); return BitConverter.ToInt64(bytes, 0); }
                case 0xd4: p += 2; return null;
                case 0xd5: p += 3; return null;
                case 0xd6: p += 5; return null;
                case 0xd7: p += 9; return null;
                case 0xd8: p += 17; return null;
                case 0xd9: return Str(U(1));
                case 0xda: return Str(U(2));
                case 0xdb: return Str(U(4));
                case 0xdc: return Arr(U(2));
                case 0xdd: return Arr(U(4));
                case 0xde: return Map(U(2));
                case 0xdf: return Map(U(4));
            }
            throw new InvalidDataException("Bad MessagePack byte 0x" + b.ToString("x2"));
        }

        private int U(int n)
        {
            int v = 0;
            for (int i = 0; i < n; i++) v = (v << 8) | d[p++];
            return v;
        }

        private byte[] Take(int n)
        {
            var r = new byte[n];
            Buffer.BlockCopy(d, p, r, 0, n);
            p += n;
            return r;
        }

        private byte[] Bin(int n) { return Take(n); }
        private string Str(int n) { string s = Encoding.UTF8.GetString(d, p, n); p += n; return s; }

        private List<object> Arr(int n)
        {
            var l = new List<object>(n);
            for (int i = 0; i < n; i++) l.Add(Read());
            return l;
        }

        private Dictionary<string, object> Map(int n)
        {
            var m = new Dictionary<string, object>(n);
            for (int i = 0; i < n; i++)
            {
                object k = Read();
                m[Convert.ToString(k)] = Read();
            }
            return m;
        }
    }
}
