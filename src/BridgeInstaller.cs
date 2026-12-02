using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sync
{
    internal enum InstallResult
    {
        AlreadyInstalled,   // the installed mod matches the one embedded in this exe
        Installed,          // newly installed
        Updated,            // replaced an older/different copy
        GameNotFound,
        GeodeMissing,
        AccessDenied,
        Failed,
        NoEmbeddedMod,
        UnknownGameVersion,     // couldn't tell which GD version is installed
        UnsupportedGameVersion  // detected, but no bridge build for it is embedded
    }

    // Installs the SYNC Bridge Geode mod into <Geometry Dash>\geode\mods. A Geode mod only
    // loads on the GD version it was built for, so one build per GD version is embedded
    // (resource "SyncBridge-<version>.geode") and the one matching the installed
    // GeometryDash.exe is chosen. Finds the game through Steam. Downloads nothing.
    internal static class BridgeInstaller
    {
        public const string ModFileName = "crankity.sync-bridge.geode";
        private const string ResourcePrefix = "SyncBridge-";
        private const string ResourceSuffix = ".geode";
        private const string SteamAppId = "322170";

        // PE header timestamps of GeometryDash.exe -> GD version (same table Geode's loader uses,
        // loader/src/platform/windows/gdTimestampMap.hpp).
        private static readonly Dictionary<uint, string> TimestampVersions = new Dictionary<uint, string>
        {
            { 1704948277, "2.203" }, { 1705041028, "2.204" }, { 1717243515, "2.206" },
            { 1731098609, "2.207" }, { 1731117052, "2.2071" }, { 1731130219, "2.2072" },
            { 1731156923, "2.2073" }, { 1731376950, "2.2074" }, { 1768823161, "2.208" },
            { 1768959392, "2.2081" }, { 1791899187, "2.209" }, { 1792203143, "2.2091" },
        };

        public static string LastGameDir { get; private set; }
        public static string LastGameVersion { get; private set; }
        public static string LastError { get; private set; }

        public static InstallResult EnsureInstalled()
        {
            LastError = null;
            string dir = null;
            foreach (var d in CandidateGameDirs()) { dir = d; break; }
            LastGameDir = dir;
            if (!IsGameDir(dir)) return InstallResult.GameNotFound;
            if (!HasGeode(dir)) return InstallResult.GeodeMissing;

            string version = DetectGameVersion(dir);
            LastGameVersion = version;
            if (version == null) return InstallResult.UnknownGameVersion;
            byte[] mod = EmbeddedMod(version);
            if (mod == null)
                return SupportedVersions().Count == 0 ? InstallResult.NoEmbeddedMod : InstallResult.UnsupportedGameVersion;
            return EnsureInstalled(dir, mod);
        }

        // GD version from the exe's PE timestamp; falls back to Geode's newest log
        // ("Running Geode vX in Geometry Dash v2.2081").
        public static string DetectGameVersion(string dir)
        {
            try
            {
                uint ts = PeTimestamp(Path.Combine(dir, "GeometryDash.exe"));
                string v;
                if (TimestampVersions.TryGetValue(ts, out v)) return v;
            }
            catch (Exception) { }

            try
            {
                string logs = Path.Combine(dir, "geode", "logs");
                if (!Directory.Exists(logs)) return null;
                var files = new DirectoryInfo(logs).GetFiles("*.log");
                Array.Sort(files, delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
                foreach (var f in files)
                {
                    using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var r = new StreamReader(fs))
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            string line = r.ReadLine();
                            if (line == null) break;
                            var m = Regex.Match(line, @"in Geometry Dash v(\d+\.\d+)");
                            if (m.Success) return m.Groups[1].Value;
                        }
                    }
                }
            }
            catch (Exception) { }
            return null;
        }

        public static uint PeTimestamp(string exe)
        {
            using (var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new BinaryReader(fs))
            {
                if (r.ReadUInt16() != 0x5A4D) throw new InvalidDataException("not an exe"); // "MZ"
                fs.Seek(0x3C, SeekOrigin.Begin);
                int pe = r.ReadInt32();
                fs.Seek(pe, SeekOrigin.Begin);
                if (r.ReadUInt32() != 0x00004550) throw new InvalidDataException("no PE header"); // "PE\0\0"
                fs.Seek(pe + 8, SeekOrigin.Begin);
                return r.ReadUInt32();
            }
        }

        // GD versions this exe carries a bridge build for, e.g. ["2.2081", "2.2091"].
        public static List<string> SupportedVersions()
        {
            var list = new List<string>();
            foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (name.StartsWith(ResourcePrefix) && name.EndsWith(ResourceSuffix))
                    list.Add(name.Substring(ResourcePrefix.Length, name.Length - ResourcePrefix.Length - ResourceSuffix.Length));
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // Testable core: install the given mod bytes into the given game folder.
        public static InstallResult EnsureInstalled(string dir, byte[] mod)
        {
            LastError = null;
            LastGameDir = dir;
            if (mod == null) return InstallResult.NoEmbeddedMod;
            if (!IsGameDir(dir)) return InstallResult.GameNotFound;
            if (!HasGeode(dir)) return InstallResult.GeodeMissing;

            string target = ModPath(dir);
            bool existed = File.Exists(target);
            if (existed && SameBytes(target, mod)) return InstallResult.AlreadyInstalled;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string tmp = target + ".tmp";
                File.WriteAllBytes(tmp, mod);       // temp file first: never leave a broken mod
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
                return existed ? InstallResult.Updated : InstallResult.Installed;
            }
            catch (UnauthorizedAccessException ex) { LastError = ex.Message; return InstallResult.AccessDenied; }
            catch (Exception ex) { LastError = ex.Message; return InstallResult.Failed; }
        }

        public static byte[] EmbeddedMod(string gdVersion)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + gdVersion + ResourceSuffix))
            {
                if (s == null) return null;
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static bool SameBytes(string path, byte[] data)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Length != data.Length) return false;
                byte[] cur = File.ReadAllBytes(path);
                for (int i = 0; i < cur.Length; i++) if (cur[i] != data[i]) return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        public static bool IsGameDir(string dir)
        {
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "GeometryDash.exe"));
        }

        public static bool HasGeode(string dir)
        {
            return File.Exists(Path.Combine(dir, "Geode.dll")) || Directory.Exists(Path.Combine(dir, "geode"));
        }

        public static string ModPath(string dir) { return Path.Combine(dir, "geode", "mods", ModFileName); }

        public static bool GameRunning()
        {
            var ps = Process.GetProcessesByName("GeometryDash");
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        }

        public static IEnumerable<string> CandidateGameDirs()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var libraries = new List<string>();

            string steam = RegString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
                        ?? RegString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
                        ?? RegString(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
            if (steam != null)
            {
                steam = steam.Replace('/', '\\');
                libraries.Add(steam);
                string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                try
                {
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                }
                catch (Exception) { }
            }

            string uninstall = RegString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + SteamAppId, "InstallLocation")
                            ?? RegString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + SteamAppId, "InstallLocation");
            if (IsGameDir(uninstall) && seen.Add(Path.GetFullPath(uninstall))) yield return Path.GetFullPath(uninstall);

            foreach (var lib in libraries)
            {
                string dir;
                try { dir = Path.GetFullPath(Path.Combine(lib, @"steamapps\common\Geometry Dash")); }
                catch (Exception) { continue; }
                if (IsGameDir(dir) && seen.Add(dir)) yield return dir;
            }
        }

        private static string RegString(RegistryKey root, string path, string name)
        {
            try
            {
                using (var k = root.OpenSubKey(path))
                {
                    var v = k == null ? null : k.GetValue(name) as string;
                    return string.IsNullOrEmpty(v) ? null : v;
                }
            }
            catch (Exception) { return null; }
        }

        // One-line message for the overlay, or null when there is nothing to say.
        public static string Describe(InstallResult r)
        {
            string restart = GameRunning() ? " Restart Geometry Dash to load it." : "";
            switch (r)
            {
                case InstallResult.Installed: return "SYNC Bridge installed for GD " + LastGameVersion + "." + restart;
                case InstallResult.Updated: return "SYNC Bridge updated for GD " + LastGameVersion + "." + restart;
                case InstallResult.UnknownGameVersion: return "Couldn't detect your Geometry Dash version, so SYNC Bridge wasn't installed. Start GD with Geode once, then reopen SYNC.";
                case InstallResult.UnsupportedGameVersion:
                    return "SYNC Bridge has no build for GD " + LastGameVersion + " yet (supported: " + string.Join(", ", SupportedVersions()) + ").";
                case InstallResult.NoEmbeddedMod: return "This SYNC.exe was built without the bridge mod.";
                case InstallResult.GameNotFound: return "Geometry Dash (Steam) not found, so SYNC Bridge wasn't installed.";
                case InstallResult.GeodeMissing: return "Geode isn't installed. Install it from geode-sdk.org, then reopen SYNC.";
                case InstallResult.AccessDenied: return "Couldn't install SYNC Bridge: access denied. Run SYNC as administrator once.";
                case InstallResult.Failed: return "Couldn't install SYNC Bridge: " + LastError;
                default: return null;
            }
        }
    }
}
