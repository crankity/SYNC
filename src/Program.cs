// SYNC - single-lane Geometry Dash timing trainer.
// Circles fall down one lane and land in the ring exactly when you need to click,
// like osu!mania. Timing comes from the SYNC Bridge Geode mod (game physics ticks).
// The window is excluded from screen capture (SetWindowDisplayAffinity), so OBS,
// Discord, TikTok LIVE Studio etc. don't record it. It never clicks for you.

using System;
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
            bool demo = false, visible = false;
            foreach (var a in args)
            {
                if (a == "--demo") demo = true;
                else if (a == "--visible") visible = true; // start with capture protection off
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var settings = Settings.Load();
            if (visible) settings.HideFromCapture = false;
            Application.Run(new OverlayForm(settings, demo));
        }
    }
}
