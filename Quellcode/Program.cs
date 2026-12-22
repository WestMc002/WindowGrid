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

        /// <summary>„--aktualisieren“, aber das Ende der alten Instanz ließ sich nicht bestätigen: nicht installieren.</summary>
        internal static bool OldInstanceUnclear;
        /// <summary>„--aktualisieren“ (ab 1.90): Version und SHA-256 des Release, dem die alte Instanz zugestimmt hat.</summary>
        internal static string ApprovedVersion, ApprovedSha256;

        [STAThread]
        private static int Main(string[] args)
        {
            // Screenshots für GitHub mit Beispieldaten: WindowGrid.exe --screenshots [Zielordner]
            int shot = Array.FindIndex(args, a => string.Equals(a, "--screenshots", StringComparison.OrdinalIgnoreCase));
            if (shot >= 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                L.Set("de"); // Screenshots für GitHub immer deutsch
                string dir = shot + 1 < args.Length ? args[shot + 1] : System.IO.Path.Combine(AppInfo.ExeDirectory, "Screenshots");
                return Demo.RunScreenshots(dir) ? 0 : 1;
            }

            L.Set(L.AutoSetting);
            bool afterUpdate = Array.Exists(args, a => string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase));
            // ab 1.68 folgt die Versuchskennung (32 Hex-Zeichen): nur das Ergebnis genau dieses Versuchs lesen
            int at = Array.FindIndex(args, a => string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < args.Length && Updater.IsAttemptId(args[at + 1])) UpdateAttempt = args[at + 1];
            // „--aktualisieren <Prozess-ID> <Kennung>“ (ab 1.89): Prozess-ID der alten (erhöhten) Instanz und einmalige
            // Kennung ihres Updateauftrags. Installiert wird nur, wenn die alte Instanz den Auftrag über ihren Kanal
            // erteilt hat und diese Instanz ihn übernommen und bestätigt hat (Vorgabe vom 07.12.2026). Sonst (z. B. von
            // Hand mit „--aktualisieren“ gestartet) normal starten, ohne zu installieren; der Grund steht im Protokoll.
            int an = Array.FindIndex(args, a => string.Equals(a, "--aktualisieren", StringComparison.OrdinalIgnoreCase));
            InstallNow = false;
            int oldPid = 0;
            long oldStart = 0;
            if (an >= 0)
            {
                string token = an + 2 < args.Length ? args[an + 2] : null;
                if (an + 1 < args.Length)
                    int.TryParse(args[an + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out oldPid);
                string refused = Updater.AcceptRestart(oldPid, token, out oldStart, out ApprovedVersion, out ApprovedSha256);
                if (refused == null) InstallNow = true;
                else Log.Write("Update", "Start mit „--aktualisieren“ ohne Updateauftrag – nicht installiert (" + refused + ").");
            }
            // /neustart: Neustart mit Administratorrechten (Fenster von Admin-Programmen anordnen)
            bool restart = afterUpdate || InstallNow || Array.Exists(args, a => string.Equals(a, "/neustart", StringComparison.OrdinalIgnoreCase));
            // gemeinsame Frist für das Ende der alten Instanz und die Freigabe der Sperre
            DateTime until = DateTime.UtcNow.AddSeconds(30);
            // erst installieren, wenn die alte Instanz nachweislich beendet ist (Prozess-ID plus Startzeit), nicht schon,
            // wenn sie die Einzelinstanz-Sperre freigibt
            if (InstallNow && !Updater.WaitForOldInstance(oldPid, oldStart, 30000))
            {
                InstallNow = false;
                OldInstanceUnclear = true;
                Log.Write("Update", "Update nicht installiert – das Ende der bisherigen Instanz ließ sich nicht bestätigen.");
            }

            // Einzelinstanz-Sperre mit Zugriffsrechten für das eigene Konto (auch zwischen Instanzen mit und ohne
            // Administratorrechte); beim Neustart bis zur Frist auf die Freigabe warten
            bool created;
            Mutex lockHandle = SingleInstance.Acquire(restart, until, out created);
            if (lockHandle == null || !created)
            {
                if (lockHandle != null) lockHandle.Dispose();
                // Läuft schon – dort die Einstellungen öffnen (bei einer Instanz mit Administratorrechten aus Versionen
                // bis 1.73 ist das Ereignis nicht erreichbar; dann bleibt es still beim Beenden)
                try
                {
                    EventWaitHandle ev = EventWaitHandle.OpenExisting(TrayContext.ShowSettingsEventName);
                    ev.Set();
                    ev.Dispose();
                }
                catch { }
                if (restart)
                {
                    Log.Write("Start", "Neustart abgebrochen – die bisherige Instanz läuft noch.");
                    if (OldInstanceUnclear)
                    {
                        Settings saved = Settings.LoadFrom(Settings.DataPath);
                        if (saved != null) L.Set(saved.Language);
                        MessageBox.Show(L.T("Update nicht installiert – die bisherige WindowGrid-Instanz hat sich nicht beendet.\n\nWindowGrid läuft in der bisherigen Version weiter."), "WindowGrid", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                return 0;
            }
            using (Mutex mutex = lockHandle)
            {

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
                    MessageBox.Show(L.T("Unerwarteter Fehler:\n\n") + e.Exception.Message, "WindowGrid",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                // /tray: nach dem Update nur im Infobereich starten (Fenster war vorher zu)
                bool tray = Array.Exists(args, a => string.Equals(a, "/tray", StringComparison.OrdinalIgnoreCase));
                Settings settings = LoadSettings();
                if (settings == null) return 0; // „Beenden“
                Application.Run(new TrayContext(afterUpdate, tray, settings));
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        /// <summary>
        /// Einstellungen laden (Regel „Eigene Einstellungs- und Datendateien laden“, ab 1.110). Ist die Datei vorhanden, aber
        /// nicht lesbar, fragt WindowGrid; ohne ausdrückliches „Neu beginnen“ wird sie bis zum Neustart nicht geschrieben.
        /// Rückgabe: null = beenden.
        /// </summary>
        private static Settings LoadSettings()
        {
            Settings settings = Settings.Load();
            if (Settings.LoadProblem == null) return settings;
            int c = MessageBox.Choose(L.T("Die Einstellungen können nicht geladen werden.") + "\n" + Settings.LoadProblem +
                "\n\n" + Settings.CurrentPath + "\n\n" +
                L.T("„Ohne Speichern weiter“: WindowGrid läuft mit Standardwerten, die Datei bleibt unverändert und wird bis zum Neustart nicht geschrieben.") + "\n" +
                L.T("„Neu beginnen“: WindowGrid beginnt mit Standardwerten, die alte Datei bleibt als Kopie im selben Ordner."),
                MessageBoxIcon.Warning, new[] { L.T("Neu beginnen"), L.T("Ohne Speichern weiter"), L.T("Beenden") }, 1);
            if (c == 2) return null;
            if (c == 0)
            {
                try { return Settings.StartOver(); }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen laden", ex);
                    MessageBox.Show(L.F("Die alte Datei konnte nicht umbenannt werden: {0}", ex.Message), "WindowGrid", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            return settings;
        }
    }
}