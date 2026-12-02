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
        NoEmbeddedMod
    }

    // Installs the SYNC Bridge Geode mod (embedded in this exe as a resource) into
    // <Geometry Dash>\geode\mods. Finds the game through Steam. Downloads nothing.
    internal static class BridgeInstaller
    {
        public const string ModFileName = "crankity.sync-bridge.geode";
        public const string ResourceName = "SyncBridge.geode";
        private const string SteamAppId = "322170";

        public static string LastGameDir { get; private set; }
        public static string LastError { get; private set; }

        public static InstallResult EnsureInstalled()
        {
            LastError = null;
            byte[] mod = EmbeddedMod();
            if (mod == null) return InstallResult.NoEmbeddedMod;

            string dir = null;
            foreach (var d in CandidateGameDirs()) { dir = d; break; }
            return EnsureInstalled(dir, mod);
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

        public static byte[] EmbeddedMod()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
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
                case InstallResult.Installed: return "SYNC Bridge installed into Geometry Dash." + restart;
                case InstallResult.Updated: return "SYNC Bridge updated." + restart;
                case InstallResult.GameNotFound: return "Geometry Dash (Steam) not found, so SYNC Bridge wasn't installed.";
                case InstallResult.GeodeMissing: return "Geode isn't installed. Install it from geode-sdk.org, then reopen SYNC.";
                case InstallResult.AccessDenied: return "Couldn't install SYNC Bridge: access denied. Run SYNC as administrator once.";
                case InstallResult.Failed: return "Couldn't install SYNC Bridge: " + LastError;
                default: return null;
            }
        }
    }
}
