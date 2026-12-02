// SYNC - single-lane Geometry Dash timing trainer.
// Circles fall down one lane and land in the ring exactly when you need to click,
// like osu!mania. Timing comes from the SYNC Bridge Geode mod (game physics ticks).
// The window is excluded from screen capture (SetWindowDisplayAffinity), so OBS,
// Discord, TikTok LIVE Studio etc. don't record it. It never clicks for you.

using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("SYNC")]
[assembly: AssemblyProduct("SYNC")]
[assembly: AssemblyDescription("Single-lane Geometry Dash timing trainer, hidden from screen capture")]
[assembly: AssemblyVersion("3.0.0.0")]
[assembly: AssemblyFileVersion("3.0.0.0")]
[assembly: InternalsVisibleTo("SyncTests")]

namespace Sync
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool demo = false, visible = false, installOnly = false, skipInstall = false;
            string shapeArg = null;
            foreach (var a in args)
            {
                if (a.StartsWith("--shape=")) { shapeArg = a.Substring(8); continue; }
                if (a == "--demo") demo = true;
                else if (a == "--visible") visible = true;          // start with capture protection off
                else if (a == "--install-bridge") installOnly = true; // elevated helper run
                else if (a == "--no-install") skipInstall = true;
            }

            if (installOnly)
            {
                Environment.Exit((int)BridgeInstaller.EnsureInstalled());
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Every launch: make sure the SYNC Bridge Geode mod is installed and current, then open the lane.
            string startupMessage = skipInstall ? null : InstallBridge();

            var settings = Settings.Load();
            if (visible) settings.HideFromCapture = false;
            NoteShape shape;
            if (shapeArg != null && Enum.TryParse(shapeArg, true, out shape)) settings.Shape = shape;
            Application.Run(new OverlayForm(settings, demo, startupMessage));
        }

        private static string InstallBridge()
        {
            InstallResult r = BridgeInstaller.EnsureInstalled();
            if (r == InstallResult.AccessDenied)
            {
                var answer = MessageBox.Show(
                    "SYNC needs to copy its Geode mod into:\n" + BridgeInstaller.LastGameDir + "\\geode\\mods\n\n" +
                    "Windows denied access. Install it with administrator rights?",
                    "SYNC", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer == DialogResult.Yes)
                {
                    try
                    {
                        using (var p = Process.Start(new ProcessStartInfo
                        {
                            FileName = Application.ExecutablePath,
                            Arguments = "--install-bridge",
                            Verb = "runas",
                            UseShellExecute = true
                        }))
                        {
                            p.WaitForExit(30000);
                            r = p.HasExited ? (InstallResult)p.ExitCode : InstallResult.Failed;
                        }
                    }
                    catch (System.ComponentModel.Win32Exception) { /* declined: keep AccessDenied */ }
                }
            }
            return BridgeInstaller.Describe(r);
        }
    }
}
