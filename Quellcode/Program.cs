// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Threading;
using System.Windows.Forms;

namespace WindowGrid
{
    internal static class Program
    {
        /// <summary>Versuchskennung aus „--nach-update &lt;Kennung&gt;“ (ab 1.68), sonst null.</summary>
        internal static string UpdateAttempt;

        /// <summary>„--aktualisieren“: WindowGrid lief mit Administratorrechten und hat sich für das Update mit normalen
        /// Rechten neu gestartet – nach dem Start ohne weitere Rückfrage aktualisieren.</summary>
        internal static bool InstallNow;

        [STAThread]
        private static int Main(string[] args)
        {
            // Screenshots für GitHub mit Beispieldaten: WindowGrid.exe --screenshots [Zielordner]
            int shot = Array.FindIndex(args, a => string.Equals(a, "--screenshots", StringComparison.OrdinalIgnoreCase));
            if (shot >= 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string dir = shot + 1 < args.Length ? args[shot + 1] : System.IO.Path.Combine(AppInfo.ExeDirectory, "Screenshots");
                return Demo.RunScreenshots(dir) ? 0 : 1;
            }

            bool afterUpdate = Array.Exists(args, a => string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase));
            // ab 1.68 folgt die Versuchskennung (32 Hex-Zeichen): nur das Ergebnis genau dieses Versuchs lesen
            int at = Array.FindIndex(args, a => string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < args.Length && Updater.IsAttemptId(args[at + 1])) UpdateAttempt = args[at + 1];
            InstallNow = Array.Exists(args, a => string.Equals(a, "--aktualisieren", StringComparison.OrdinalIgnoreCase));
            bool restart = afterUpdate || InstallNow || Array.Exists(args, a => string.Equals(a, "/neustart", StringComparison.OrdinalIgnoreCase));

            // Einzelinstanz-Sperre. Hält eine Instanz mit Administratorrechten sie noch (z. B. kurz vor ihrem Ende nach
            // „--aktualisieren“), darf eine normale Instanz sie nicht öffnen (UnauthorizedAccessException).
            // Bei einem Neustart dann bis zu 10 s warten, bis die alte Instanz beendet ist; sonst nicht starten.
            bool created = false;
            Mutex mutex = null;
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                try { mutex = new Mutex(true, "WindowGrid_Modern_SingleInstance", out created); break; }
                catch (UnauthorizedAccessException)
                {
                    if (!restart || DateTime.UtcNow >= until) break;
                    Thread.Sleep(200);
                }
            }
            if (mutex == null)
            {
                if (restart) Log.Write("Start", "WindowGrid wurde nicht gestartet, weil die alte Instanz mit Administratorrechten noch läuft.");
                return 0;
            }
            using (mutex)
            {
                // Neustart: warten, bis sich die alte Instanz beendet hat
                if (!created && restart)
                {
                    try { created = mutex.WaitOne(10000); }
                    catch (AbandonedMutexException) { created = true; }
                }
                if (!created)
                {
                    // Läuft schon – dort die Einstellungen öffnen
                    try
                    {
                        EventWaitHandle ev = EventWaitHandle.OpenExisting(TrayContext.ShowSettingsEventName);
                        ev.Set();
                        ev.Dispose();
                    }
                    catch { }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // Falls WindowGrid unerwartet endet: Windows-Andocken wieder einschalten
                AppDomain.CurrentDomain.ProcessExit += delegate { GridEngine.RestoreSnap(); };
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
                {
                    GridEngine.RestoreSnap();
                    Log.Write("Unerwarteter Fehler", e.ExceptionObject as Exception);
                };
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e)
                {
                    GridEngine.RestoreSnap();
                    Log.Write("Unerwarteter Fehler", e.Exception);
                    MessageBox.Show("Unerwarteter Fehler:\n\n" + e.Exception.Message, "WindowGrid",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                // /tray: nach dem Update nur im Infobereich starten (Fenster war vorher zu)
                bool tray = Array.Exists(args, a => string.Equals(a, "/tray", StringComparison.OrdinalIgnoreCase));
                Application.Run(new TrayContext(afterUpdate, tray));
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}