// GeodePluginInstall - installs the SYNC Bridge Geode mod into Geometry Dash.
// The .geode file is embedded in this exe. It finds Geometry Dash through Steam
// (registry + libraryfolders.vdf), checks that Geode is installed, and copies the
// mod into <Geometry Dash>\geode\mods. It downloads nothing.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("GeodePluginInstall")]
[assembly: AssemblyProduct("SYNC")]
[assembly: AssemblyDescription("Installs the SYNC Bridge Geode mod into Geometry Dash")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace SyncInstaller
{
    internal static class Installer
    {
        public const string ModFileName = "crankity.sync-bridge.geode";
        public const string ResourceName = "SyncBridge.geode";
        public const string SteamAppId = "322170";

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
            if (uninstall != null && IsGameDir(uninstall) && seen.Add(uninstall)) yield return uninstall;

            foreach (var lib in libraries)
            {
                string dir = Path.Combine(lib, @"steamapps\common\Geometry Dash");
                if (IsGameDir(dir) && seen.Add(Path.GetFullPath(dir))) yield return Path.GetFullPath(dir);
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

        // Writes via a temp file so a failed copy never leaves a broken mod behind.
        public static void Install(string dir, byte[] mod)
        {
            string target = ModPath(dir);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string tmp = target + ".tmp";
            File.WriteAllBytes(tmp, mod);
            if (File.Exists(target)) File.Delete(target);
            File.Move(tmp, target);
        }

        public static void Uninstall(string dir)
        {
            string target = ModPath(dir);
            if (File.Exists(target)) File.Delete(target);
        }
    }

    internal sealed class InstallerForm : Form
    {
        private static readonly Color Bg = Color.FromArgb(18, 18, 24);
        private static readonly Color Panel = Color.FromArgb(28, 28, 38);
        private static readonly Color Muted = Color.FromArgb(150, 150, 170);
        private static readonly Color Good = Color.FromArgb(90, 220, 140);
        private static readonly Color Bad = Color.FromArgb(255, 110, 110);
        private static readonly Color Warn = Color.FromArgb(240, 200, 90);

        private readonly TextBox pathBox;
        private readonly Label gameStatus, geodeStatus, modStatus, result;
        private readonly Button installBtn, removeBtn;
        private readonly byte[] mod;

        public InstallerForm(string presetDir, string autoAction)
        {
            Text = "SYNC Bridge installer";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(480, 300);
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            mod = Installer.EmbeddedMod();

            var title = new Label { Text = "SYNC Bridge for Geometry Dash", Font = new Font("Segoe UI Semibold", 13f), ForeColor = Color.FromArgb(120, 200, 255), AutoSize = true, Location = new Point(18, 14) };
            var sub = new Label { Text = "Installs the read-only Geode mod that connects the game to SYNC.exe.", ForeColor = Muted, AutoSize = true, Location = new Point(20, 44) };

            var pathLabel = new Label { Text = "Geometry Dash folder", ForeColor = Muted, AutoSize = true, Location = new Point(20, 78) };
            pathBox = new TextBox { Location = new Point(22, 98), Width = 350, BackColor = Panel, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            pathBox.TextChanged += delegate { Refresh2(); };
            var browse = MakeButton("Browse\u2026", new Point(380, 96), 80);
            browse.Click += delegate { Browse(); };

            gameStatus = MakeStatus(134);
            geodeStatus = MakeStatus(158);
            modStatus = MakeStatus(182);

            installBtn = MakeButton("Install", new Point(22, 218), 140);
            installBtn.Click += delegate { DoInstall(); };
            removeBtn = MakeButton("Uninstall", new Point(170, 218), 110);
            removeBtn.Click += delegate { DoUninstall(); };
            var close = MakeButton("Close", new Point(380, 218), 80);
            close.Click += delegate { Close(); };

            result = new Label { AutoSize = false, Location = new Point(20, 256), Size = new Size(440, 40), ForeColor = Muted };

            Controls.AddRange(new Control[] { title, sub, pathLabel, pathBox, browse, gameStatus, geodeStatus, modStatus, installBtn, removeBtn, close, result });

            if (presetDir != null) pathBox.Text = presetDir;
            else
            {
                foreach (var d in Installer.CandidateGameDirs()) { pathBox.Text = d; break; }
            }
            Refresh2();

            if (mod == null) SetResult("This installer is missing its embedded mod file. Rebuild it with build-dist.cmd.", Bad);
            if (autoAction == "install") Shown += delegate { DoInstall(); };
            else if (autoAction == "uninstall") Shown += delegate { DoUninstall(); };
        }

        private Label MakeStatus(int y)
        {
            var l = new Label { AutoSize = true, Location = new Point(20, y) };
            Controls.Add(l);
            return l;
        }

        private Button MakeButton(string text, Point at, int width)
        {
            var b = new Button { Text = text, Location = at, Width = width, Height = 30, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(34, 34, 46), ForeColor = Color.White };
            b.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 80);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(50, 50, 66);
            return b;
        }

        private string Dir { get { return pathBox.Text.Trim().Trim('"'); } }

        private void Refresh2()
        {
            string dir = Dir;
            bool game = Installer.IsGameDir(dir);
            bool geode = game && Installer.HasGeode(dir);
            bool installed = game && File.Exists(Installer.ModPath(dir));

            Set(gameStatus, game ? "\u2714 Geometry Dash found" : "\u2716 Geometry Dash not found here (pick the folder with GeometryDash.exe)", game ? Good : Bad);
            Set(geodeStatus, !game ? "" : geode ? "\u2714 Geode is installed" : "\u2716 Geode is not installed. Install it first from geode-sdk.org", geode ? Good : Bad);
            Set(modStatus, !game ? "" : installed ? "\u2714 SYNC Bridge is installed" : "\u2022 SYNC Bridge is not installed yet", installed ? Good : Muted);
            installBtn.Enabled = game && geode && mod != null;
            installBtn.Text = installed ? "Reinstall / update" : "Install";
            removeBtn.Enabled = installed;
        }

        private static void Set(Label l, string text, Color c) { l.Text = text; l.ForeColor = c; }
        private void SetResult(string text, Color c) { result.Text = text; result.ForeColor = c; }

        private void Browse()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Select the Geometry Dash folder (the one containing GeometryDash.exe)" })
            {
                if (Installer.IsGameDir(Dir)) dlg.SelectedPath = Dir;
                if (dlg.ShowDialog(this) == DialogResult.OK) pathBox.Text = dlg.SelectedPath;
            }
        }

        private void DoInstall()
        {
            string dir = Dir;
            if (!Installer.IsGameDir(dir) || !Installer.HasGeode(dir) || mod == null) { Refresh2(); return; }
            try
            {
                Installer.Install(dir, mod);
                Refresh2();
                SetResult(Installer.GameRunning()
                    ? "Installed. Restart Geometry Dash to load SYNC Bridge."
                    : "Installed. Start Geometry Dash, then run SYNC.exe.", Good);
            }
            catch (UnauthorizedAccessException) { OfferElevation("install"); }
            catch (IOException ex) { SetResult("Couldn't copy the mod: " + ex.Message + (Installer.GameRunning() ? " Close Geometry Dash and try again." : ""), Bad); }
        }

        private void DoUninstall()
        {
            string dir = Dir;
            try
            {
                Installer.Uninstall(dir);
                Refresh2();
                SetResult("SYNC Bridge removed." + (Installer.GameRunning() ? " Restart Geometry Dash to unload it." : ""), Good);
            }
            catch (UnauthorizedAccessException) { OfferElevation("uninstall"); }
            catch (IOException ex) { SetResult("Couldn't remove the mod: " + ex.Message, Bad); }
        }

        private void OfferElevation(string action)
        {
            var answer = MessageBox.Show(this, "Windows denied access to the Geometry Dash folder.\n\nRun the installer as administrator?",
                "SYNC Bridge installer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes) { SetResult("Access denied. Run GeodePluginInstall as administrator.", Bad); return; }
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = "--" + action + " \"" + Dir + "\"",
                    Verb = "runas",
                    UseShellExecute = true
                });
                Close();
            }
            catch (System.ComponentModel.Win32Exception) { SetResult("Administrator access was declined.", Bad); }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string dir = null, action = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--install" || args[i] == "--uninstall")
                {
                    action = args[i].Substring(2);
                    if (i + 1 < args.Length) dir = args[++i];
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm(dir, action));
        }
    }
}
