// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Tray-Symbol mit Menü – das Programm läuft unsichtbar im Hintergrund.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        public const string ShowSettingsEventName = "WindowGrid_Modern_ShowSettings";

        private readonly Settings _settings;
        private readonly GridEngine _engine;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private Point _menuAnchor; // Mausposition beim Öffnen des Tray-Menüs
        private readonly Icon _appIcon;
        private readonly Icon _trayIcon;
        private readonly Icon _trayIconPaused;
        private MenuTheme _menuTheme;
        private float _menuScale = 1f;
        private readonly EventWaitHandle _showEvent;
        private readonly RegisteredWaitHandle _showWait;
        private readonly Control _invoker;
        private SettingsForm _form;
        private readonly System.Windows.Forms.Timer _updateTimer;
        private readonly System.Windows.Forms.Timer _autoRetry; // automatisch aktualisieren: beschäftigt → alle 5 Minuten erneut
        private bool _balloonIsUpdate;
        private string _notifiedVersion;

        /// <summary>Nur für die Screenshots: Menü mit Beispieldaten, ohne Tray-Symbol und ohne Hooks.</summary>
        private TrayContext(Settings settings, Icon appIcon)
        {
            _settings = settings;
            _appIcon = appIcon;
            _menu = new ContextMenuStrip();
            BuildMenu();
            _menu.Opened += delegate { MenuHelper.RoundCorners(_menu); };
        }

        internal static ContextMenuStrip CreateDemoMenu(Settings settings, Icon appIcon)
        {
            return new TrayContext(settings, appIcon)._menu;
        }

        /// <param name="afterUpdate">Neustart durch das Update-Skript (--nach-update): Ergebnis anzeigen.</param>
        /// <param name="trayOnly">Nach dem Update nur im Infobereich (/tray); sonst wieder die Einstellungen öffnen.</param>
        /// <param name="settings">Geladene Einstellungen (Program lädt sie und fragt nach, wenn die Datei nicht lesbar ist).</param>
        public TrayContext(bool afterUpdate, bool trayOnly, Settings settings)
        {
            _invoker = new Control();
            IntPtr h = _invoker.Handle;
            GC.KeepAlive(h);

            _settings = settings;
            L.Set(_settings.Language);
            _appIcon = LoadIcon(32);
            _trayIcon = LoadIcon(SystemInformation.SmallIconSize.Width);
            _trayIconPaused = MakeGrayIcon(_trayIcon);

            _engine = new GridEngine(_settings);
            _engine.Start();
            // Einstellungen nicht lesbar: nichts außerhalb der Datei nach Standardwerten ändern
            if (Settings.LoadProblem == null)
            {
                SnapBar.Cleanup(_settings); // Änderung einer früheren Version einmalig zurücksetzen
                Autostart.UpdateMovedPath(); // Programmordner verschoben: Autostart auf den neuen Pfad umstellen
                if (!Demo.Active && !_settings.KeepOldTask) CheckOldTask();
            }
            _engine.ElevatedWindowDragged += OnElevatedWindowDragged;

            _menu = new ContextMenuStrip();
            BuildMenu();
            KeepOpenForToggles(_menu);
            _menu.Opening += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                BuildMenu(); // jedes Mal frisch: Design, Akzentfarbe und Zustände aktuell
                _menuAnchor = Cursor.Position;
                e.Cancel = false;
            };
            _menu.Opened += delegate
            {
                // bei mehreren Bildschirmen nicht auf den Nachbarbildschirm ragen (globale Vorgabe)
                MenuHelper.KeepOnScreen(_menu, _menuAnchor);
                MenuHelper.RoundCorners(_menu);
            };

            _tray = new NotifyIcon();
            _tray.ContextMenuStrip = _menu;
            // Linksklick und Doppelklick = Einstellungen, Rechtsklick = Menü
            _tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };
            _tray.MouseDoubleClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };
            UpdateTray();
            _tray.Visible = true;

            // Zweiter Programmstart öffnet die Einstellungen der laufenden Instanz
            _showEvent = SingleInstance.CreateShowEvent(ShowSettingsEventName);
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate
            {
                try { _invoker.BeginInvoke((MethodInvoker)ShowSettings); } catch { }
            }, null, -1, false);

            if (_settings.FirstRun)
            {
                _settings.FirstRun = false;
                _settings.Save();
                _tray.ShowBalloonTip(6000, L.T("WindowGrid läuft"),
                    L.F("Fenster ziehen und dabei „{0}“ drücken – das Raster erscheint.", KeyNames.Get(_settings.ResizeKey)),
                    ToolTipIcon.Info);
            }
            WarnIfOldVersionRunning();

            // ---------- Updates (Vorlage: Fensterpositionen wiederherstellen) ----------
            if (afterUpdate)
            {
                string result = Updater.LastResult(Program.UpdateAttempt);
                if (result == null || !result.StartsWith("OK ", StringComparison.Ordinal))
                {
                    Updater.BlockAuto(); // sonst käme derselbe Versuch gleich wieder (Neustart im Kreis)
                    if (result == null) Log.Write("Update", "Kein Ergebnis des Updates gefunden.");
                }
                // kurze, verständliche Meldung; der technische Text steht im Fehlerprotokoll
                if (result != null && result.StartsWith("OK "))
                    _tray.ShowBalloonTip(6000, L.T("WindowGrid aktualisiert"), L.F("Version {0} ist installiert.", AppInfo.ShortVersion(result.Substring(2).Trim())), ToolTipIcon.Info);
                else if (result != null && result.StartsWith("ZURUECK"))
                    _tray.ShowBalloonTip(6000, L.T("Vorherige Version wiederhergestellt"), L.T("Das Update kann jetzt erneut installiert werden."), ToolTipIcon.Info);
                else if (result != null)
                {
                    Log.Write("Update", result);
                    _tray.ShowBalloonTip(8000, L.T("Update nicht installiert"),
                        L.T("Die bisherige Version läuft weiter. Einzelheiten stehen im Fehlerprotokoll."), ToolTipIcon.Warning);
                }
                // Einstellungen waren vor dem Update offen: wieder öffnen
                if (!trayOnly) _invoker.BeginInvoke((MethodInvoker)ShowSettings);
            }
            AboutDialog.LiveSettings = _settings;
            // "Automatisch aktualisieren" eingeschaltet bzw. Info-Fenster geschlossen: sofort versuchen,
            // wenn schon eine neue Version bekannt ist
            AboutDialog.AutoInstallChanged = delegate { _invoker.BeginInvoke((MethodInvoker)TryAutoUpdate); };
            AboutDialog.StartInstall = delegate
            {
                _invoker.BeginInvoke((MethodInvoker)delegate { Updater.InstallInteractive(VisibleForm, _invoker, null); });
            };
            Updater.AdminDeclined = delegate (string version)
            {
                _settings.UpdateDeclined = version;
                _settings.Save();
            };
            Updater.AvailableChanged += delegate { NotifyUpdate(); };
            Updater.ExitRequested += delegate { ExitApp(); };
            _tray.BalloonTipClicked += delegate
            {
                if (_balloonIsUpdate) Updater.InstallInteractive(VisibleForm, _invoker, null);
            };
            _tray.BalloonTipClosed += delegate { _balloonIsUpdate = false; };
            // still im Hintergrund (globale Vorgabe): etwa 15 s nach jedem Start ohne 20-Stunden-Sperre,
            // danach alle 6 Stunden nachsehen, ob die Prüfung fällig ist (höchstens alle 20 Stunden).
            // Abschaltbar im Info-Fenster ("Automatisch prüfen").
            _updateTimer = new System.Windows.Forms.Timer();
            _updateTimer.Interval = 15000;
            _updateTimer.Tick += delegate
            {
                bool atStart = _updateTimer.Interval != 6 * 60 * 60 * 1000;
                _updateTimer.Interval = 6 * 60 * 60 * 1000;
                if (Demo.Active || !_settings.UpdateCheck || Settings.LoadProblem != null) return;
                if (atStart || Updater.Due(_settings))
                    Updater.CheckAsync(_settings, _invoker, false, delegate { TryAutoUpdate(); });
            };
            _updateTimer.Start();
            // „--aktualisieren“: mit normalen Rechten neu gestartet, um das Update zu installieren (ohne neue Rückfrage) –
            // ab 1.90 aber nur das Release, dem in der alten Instanz zugestimmt wurde (Version und signierte Prüfsumme aus
            // dem Auftrag). Ist inzwischen ein anderes Release veröffentlicht, erneut fragen (Rückfrage mit der neuen Version).
            if (Program.InstallNow && !Demo.Active && !Autostart.IsElevated)
                Updater.CheckAsync(_settings, _invoker, false, delegate
                {
                    // ab 1.103 (Regel vom 13.12.2026, Referenz RDP Pilot 1.74): Kommt es trotz übernommenem Auftrag nicht
                    // zur Installation (kein Update mehr, anderes Release, Installation gescheitert oder nicht möglich),
                    // den Merker zurücksetzen; die normale Update-Prüfung (Timer, 15 s nach dem Start) läuft unabhängig
                    // davon und behält danach ihre üblichen Regeln.
                    ReleaseInfo found = Updater.Available;
                    if (found == null || !Updater.CanInstall() || Updater.Busy)
                    {
                        EndInstallOrder(found == null ? "kein Update mehr verfügbar" : "Update derzeit nicht installierbar");
                        return;
                    }
                    if (!string.Equals(found.Version, Program.ApprovedVersion, StringComparison.Ordinal) ||
                        !string.Equals(found.Sha256, Program.ApprovedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        EndInstallOrder("Updateauftrag für Version " + Program.ApprovedVersion + ", gefunden wurde " +
                            found.Version + " (oder eine andere Prüfsumme) – nicht ohne neue Zustimmung installiert");
                        Updater.InstallInteractive(VisibleForm, _invoker, null);
                        return;
                    }
                    Updater.InstallSilently(_invoker, trayOnly, delegate (string error)
                    {
                        EndInstallOrder("Installation gescheitert");
                        MessageBox.Show(L.F("Update nicht installiert – WindowGrid läuft in der bisherigen Version weiter.\n\n{0}", error),
                            AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                });
            if (Program.OldInstanceUnclear) Updater.BlockAuto(); // Updateauftrag ohne Installation, wie EndInstallOrder
            if (Program.OldInstanceUnclear && !Demo.Active)
                _invoker.BeginInvoke((MethodInvoker)delegate
                {
                    MessageBox.Show(L.T("Update nicht installiert – die bisherige WindowGrid-Instanz hat sich nicht nachweislich beendet.\n\nWindowGrid läuft in der bisherigen Version weiter. Das Update kann später erneut gestartet werden."),
                        AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            _autoRetry = new System.Windows.Forms.Timer();
            _autoRetry.Interval = 5 * 60 * 1000;
            _autoRetry.Tick += delegate { _autoRetry.Stop(); TryAutoUpdate(); };
        }

        /// <summary>
        /// Updateauftrag aus „--aktualisieren“ beenden, ohne zu installieren: Merker zurücksetzen und den Grund ins
        /// Fehlerprotokoll schreiben. Danach gilt die normale Update-Prüfung; von selbst installiert wird erst wieder nach dem
        /// nächsten eigenen Programmstart (ab 1.126, Updater.BlockAuto).
        /// </summary>
        private static void EndInstallOrder(string reason)
        {
            if (!Program.InstallNow) return;
            Updater.BlockAuto();
            Program.InstallNow = false;
            Program.ApprovedVersion = Program.ApprovedSha256 = null;
            Log.Write("Update", "Updateauftrag beendet ohne Installation: " + reason + ".");
        }

        /// <summary>
        /// Automatisch aktualisieren (globale Vorgabe): neue Version ohne Rückfrage installieren, wenn der Schalter an ist,
        /// das Release ein ZIP hat und WindowGrid nicht im Projektordner läuft. Beschäftigt (Fenster wird gezogen,
        /// ungespeicherte Einstellungen, ein Dialog offen) → in 5 Minuten erneut versuchen. Nach einem gescheiterten Update
        /// oder abgelehnten Administratorrechten nicht von selbst wiederholen (ab 1.126, Updater.AutoAllowed).
        /// </summary>
        private void TryAutoUpdate()
        {
            if (Demo.Active || !_settings.UpdateCheck || !_settings.AutoInstall || Settings.LoadProblem != null) return;
            if (!Updater.AutoAllowed(_settings)) return;
            // läuft WindowGrid mit Administratorrechten: mit normalen Rechten neu starten und dort installieren
            // (nie nach „--aktualisieren“, damit sich nichts im Kreis startet)
            bool restart = !Program.InstallNow && Updater.OnlyElevationBlocks();
            if (!restart && !Updater.CanInstall()) return;
            if (BusyForUpdate())
            {
                _autoRetry.Stop();
                _autoRetry.Start();
                return;
            }
            _autoRetry.Stop();
            if (restart)
            {
                if (Updater.RestartUnelevated(VisibleForm == null, Updater.Available)) ExitApp();
                else Updater.BlockAuto();
                return;
            }
            Updater.InstallSilently(_invoker, VisibleForm == null);
        }

        /// <summary>
        /// Alte Aufgabe "WindowGrid" (Autostart mit höchsten Rechten aus früheren Versionen) im Hintergrund suchen und
        /// das Entfernen anbieten; danach den normalen Autostart setzen. "Nein" merkt sich WindowGrid (AlteAufgabeBehalten).
        /// </summary>
        private void CheckOldTask()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                OldTask task = Autostart.QueryOldTask();
                if (task == null) return; // keine alte Aufgabe
                if (task.Error != null)
                {
                    // Lesefehler gesondert melden (nicht als "keine Aufgabe" werten); beim nächsten Start erneut versuchen
                    Log.Write("Alte Aufgabe prüfen", "Aufgabenplanung nicht lesbar: " + task.Error);
                    return;
                }
                try { _invoker.BeginInvoke((MethodInvoker)delegate { AskOldTask(task); }); } catch { }
            });
        }

        // Rückfrage "mit Adminrechten neu starten": bei jedem Ziehen eines Admin-Fensters, aber nie zwei zugleich
        private bool _adminAskOpen; // Rückfrage läuft oder wartet auf das Loslassen
        private string _adminWindow;

        /// <summary>
        /// Ein Fenster eines Programms mit Administratorrechten wurde gezogen: nach dem Loslassen fragen, ob WindowGrid
        /// mit Administratorrechten neu starten soll (gilt bis zum nächsten Beenden). Kommt bei jedem Ziehen wieder;
        /// außerdem jederzeit möglich über das Tray-Menü „Mit Administratorrechten neu starten“.
        /// </summary>
        private void OnElevatedWindowDragged(string name)
        {
            if (_adminAskOpen) return;
            _adminAskOpen = true;
            _adminWindow = name;
            System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer();
            wait.Interval = 300;
            wait.Tick += delegate
            {
                if (_engine.Dragging || (Control.MouseButtons & MouseButtons.Left) != 0) return; // erst nach dem Loslassen
                wait.Stop();
                wait.Dispose();
                try { AskRestartAsAdmin(); }
                finally { _adminAskOpen = false; }
            };
            wait.Start();
        }

        private void AskRestartAsAdmin()
        {
            string who = string.IsNullOrEmpty(_adminWindow) ? L.T("Dieses Fenster gehört zu einem Programm, das mit Administratorrechten läuft.") : L.F("Das Fenster von „{0}“ gehört zu einem Programm, das mit Administratorrechten läuft.", _adminWindow);
            DialogResult r = MessageBox.Show(
                who + " " + L.T("Solche Fenster kann WindowGrid nur anordnen, wenn es selbst mit Administratorrechten läuft.\n\nDas gilt nur bis zum nächsten Beenden von WindowGrid; beim nächsten Windows-Start läuft es wieder normal.\n\nWindowGrid jetzt mit Administratorrechten neu starten?"),
                "WindowGrid", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            RestartElevated();
        }

        /// <summary>WindowGrid mit Administratorrechten neu starten (runas). false, wenn nicht neu gestartet wurde.</summary>
        private bool RestartElevated()
        {
            if (_form != null && !_form.IsDisposed && _form.HasChanges())
            {
                MessageBox.Show(L.T("Bitte zuerst die Einstellungen speichern oder verwerfen."), "WindowGrid",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (!Autostart.RestartAsAdmin()) return false;
            ExitApp();
            return true;
        }

        private void AskOldTask(OldTask task)
        {
            bool own = Autostart.IsOwnExe(task);
            string cmds = task.Commands.Count > 0 ? string.Join("\n", task.Commands.ToArray()) : L.T("(keine Aktion)");
            string text =
                L.T("In der Aufgabenplanung gibt es noch die Aufgabe „WindowGrid“ aus einer früheren Version") +
                (task.Highest ? L.T(" (startet mit Administratorrechten)") : "") + ":\n\n" + cmds +
                (task.User.Length > 0 ? L.T("\nBenutzer: ") + task.User : "") +
                (own ? "" : L.T("\n\nDie Aufgabe startet nicht nur dieses WindowGrid – bitte genau prüfen.")) +
                L.T("\n\nWindowGrid startet nicht mehr mit Administratorrechten, der Autostart läuft jetzt ohne Aufgabe. Windows fragt zum Entfernen einmal nach Administratorrechten.\n\nAufgabe jetzt entfernen?");
            DialogResult r = MessageBox.Show(text, "WindowGrid", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                own ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2);
            if (r == DialogResult.Yes)
            {
                if (Autostart.RemoveOldTask(task))
                {
                    if (!Autostart.Set(true))
                        MessageBox.Show(L.T("Die Aufgabe ist entfernt, aber der Autostart konnte nicht eingerichtet werden."),
                            "WindowGrid", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                    MessageBox.Show(L.T("Die Aufgabe wurde nicht entfernt (Nachfrage abgebrochen oder Aufgabe inzwischen verändert). WindowGrid fragt beim nächsten Start erneut."),
                        "WindowGrid", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                _settings.KeepOldTask = true; // nicht mehr fragen
                try { _settings.Save(); } catch { }
            }
        }

        private bool BusyForUpdate()
        {
            if (_engine.Dragging || _engine.ChoosingWindow) return true;
            if (_form != null && !_form.IsDisposed && _form.HasChanges()) return true;
            foreach (Form f in Application.OpenForms) if (f.Modal) return true; // Info-Fenster, Rückfragen …
            if (_menu.Visible) return true;
            return false;
        }

        private Form VisibleForm
        {
            get { return _form != null && !_form.IsDisposed && _form.Visible ? _form : null; }
        }

        /// <summary>Hinweis im Infobereich, einmal je Version und Programmstart; Klick startet das Update.</summary>
        private void NotifyUpdate()
        {
            ReleaseInfo r = Updater.Available;
            if (r == null || r.Version == _notifiedVersion) return;
            _notifiedVersion = r.Version;
            _balloonIsUpdate = true;
            _tray.ShowBalloonTip(10000, L.F("WindowGrid {0} ist verfügbar", AppInfo.ShortVersion(r.Version)),
                L.F("Installiert ist {0}. Klicken, um jetzt zu aktualisieren.", AppInfo.DisplayVersion), ToolTipIcon.Info);
        }

        /// <summary>Status im Kopf des Tray-Menüs: grün = aktiv, grau = pausiert.</summary>
        private void SetHeaderStatus(MenuHeader header)
        {
            header.Status = _settings.Paused ? L.T("Pausiert") : L.F("Aktiv · Fenster ziehen + {0}", KeyNames.Get(_settings.ResizeKey));
            header.StatusColor = _settings.Paused ? MenuHeader.StatusOff : MenuHeader.StatusActive;
            header.Size = header.GetPreferredSize(Size.Empty);
        }

        /// <summary>Schalter im Tray-Menü lassen das Menü offen (globale Vorgabe).</summary>
        private static void KeepOpenForToggles(ContextMenuStrip menu)
        {
            menu.Closing += delegate (object sender, ToolStripDropDownClosingEventArgs e)
            {
                if (e.CloseReason != ToolStripDropDownCloseReason.ItemClicked) return;
                foreach (ToolStripItem i in menu.Items)
                {
                    GlyphMenuItem g = i as GlyphMenuItem;
                    if (g != null && g.IsToggle && g.Selected && g.Enabled) { e.Cancel = true; return; }
                }
            };
        }

        internal static Icon LoadIcon(int size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WindowGrid.ico"))
                {
                    if (s != null) return new Icon(s, size, size);
                }
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            return SystemIcons.Application;
        }

        private static Icon MakeGrayIcon(Icon source)
        {
            try
            {
                using (Bitmap bmp = Theme.IconToBitmap(source, source.Width))
                using (Bitmap gray = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(gray))
                    {
                        ColorMatrix cm = new ColorMatrix(new float[][]
                        {
                            new float[] { 0.3f, 0.3f, 0.3f, 0, 0 },
                            new float[] { 0.59f, 0.59f, 0.59f, 0, 0 },
                            new float[] { 0.11f, 0.11f, 0.11f, 0, 0 },
                            new float[] { 0, 0, 0, 0.55f, 0 },
                            new float[] { 0, 0, 0, 0, 1 }
                        });
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    IntPtr hIcon = gray.GetHicon();
                    return Icon.FromHandle(hIcon);
                }
            }
            catch { return source; }
        }

        /// <summary>Tray-Menü im Windows-11-Stil (wie Monitor Dimmer): Kopf mit Status, Symbole, Schalter.</summary>
        private void BuildMenu()
        {
            Theme.Accent = _settings.Accent;
            ToolStripItem[] old = new ToolStripItem[_menu.Items.Count];
            _menu.Items.CopyTo(old, 0);
            _menu.Items.Clear();
            foreach (ToolStripItem o in old) o.Dispose();

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _menuScale = g.DpiX / 96f;
            _menuTheme = MenuTheme.Current();
            _menu.Renderer = new ModernRenderer(_menuTheme, _menuScale);
            _menu.Font = new Font("Segoe UI", 9.5f);
            _menu.ShowCheckMargin = false;
            _menu.ShowItemToolTips = false;
            // Ab Windows 11 zeichnet das System selbst einen Schatten – den alten WinForms-Schatten abschalten
            if (Environment.OSVersion.Version.Build >= 22000) _menu.DropShadowEnabled = false;
            _menu.ShowImageMargin = true;
            _menu.ImageScalingSize = new Size(IconWidth, (int)(16 * _menuScale));
            _menu.Padding = new Padding(0, (int)(4 * _menuScale), 0, (int)(4 * _menuScale));

            // ---------- Kopf ----------
            Image icon = null;
            try { icon = Theme.IconToBitmap(_appIcon, (int)(64 * _menuScale)); } catch { }
            MenuHeader header = new MenuHeader(_menuTheme, _menuScale, icon);
            header.Title = "WindowGrid";
            header.Badge = !Demo.Active && Autostart.IsElevated ? "ADMIN" : null;
            // neue Version auch im Kopf: "v1.84 → 1.85" in Akzentfarbe
            ReleaseInfo update = Demo.Active ? null : Updater.Available;
            header.VersionHighlight = update != null;
            header.Version = "v" + AppInfo.DisplayVersion + (update != null ? " \u2192 " + AppInfo.ShortVersion(update.Version) : "");
            SetHeaderStatus(header);
            _menu.Items.Add(header);
            _menu.Items.Add(new ToolStripSeparator());

            // Einheitlicher Aufbau (globale Vorgabe, Referenz Wake on LAN 1.91):
            // Einstellungen | Funktionen | Programm-Schalter | Update, Info, Beenden
            // WindowGrid hat kein Hauptfenster: "Einstellungen …" ist der fette Eintrag (wie ein Klick auf das Symbol)
            GlyphMenuItem settings = Item(L.T("Einstellungen …"), MenuHelper.Settings, ShowSettings);
            settings.Font = new Font(_menu.Font, FontStyle.Bold);
            _menu.Items.Add(settings);
            _menu.Items.Add(new ToolStripSeparator());

            GlyphMenuItem pause = null;
            pause = Item(L.T("Pausieren"), MenuHelper.Pause, delegate
            {
                SetPaused(!_settings.Paused);
                // Menü bleibt offen: Schalter und Status sofort neu zeichnen
                pause.ToggleOn = _settings.Paused;
                SetHeaderStatus(header);
                _menu.Invalidate();
            });
            MakeToggle(pause, _settings.Paused);
            _menu.Items.Add(pause);
            _menu.Items.Add(new ToolStripSeparator());

            GlyphMenuItem auto = null;
            auto = Item(L.T("Mit Windows starten"), MenuHelper.Startup, delegate
            {
                if (Demo.Active) return;
                if (!Autostart.Set(!Autostart.IsEnabled))
                    MessageBox.Show(L.T("Der Autostart konnte nicht geändert werden."), "WindowGrid", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                auto.ToggleOn = Autostart.IsEnabled;
                _menu.Invalidate();
            });
            MakeToggle(auto, Demo.Active || Autostart.IsEnabled);
            _menu.Items.Add(auto);
            if (!Autostart.IsElevated)
                _menu.Items.Add(Item(L.T("Mit Administratorrechten neu starten"), MenuHelper.Shield, delegate
                {
                    if (!Demo.Active) RestartElevated();
                }));
            _menu.Items.Add(new ToolStripSeparator());

            // ---------- Update (nur bei neuer Version), Info, Beenden ----------
            if (update != null)
            {
                GlyphMenuItem upd = Item(L.F("Update auf {0} installieren …", AppInfo.ShortVersion(update.Version)), MenuHelper.Download,
                    delegate { Updater.InstallInteractive(VisibleForm, _invoker, null); });
                upd.Font = new Font(_menu.Font, FontStyle.Bold);
                _menu.Items.Add(upd);
            }
            _menu.Items.Add(Item(L.T("Info über WindowGrid"), MenuHelper.Info, delegate
            {
                AboutDialog.ShowFor(_form != null && !_form.IsDisposed && _form.Visible ? _form : null);
            }));
            _menu.Items.Add(Item(L.T("Beenden"), MenuHelper.Power, ExitApp));
            // Unsichtbare Leerzeile: mehr Luft unter "Beenden" (der Innenabstand unten wird von Windows ignoriert)
            _menu.Items.Add(new MenuSpacer((int)(6 * _menuScale)));
        }

        private int IconWidth
        {
            get { return (int)(36 * _menuScale); }
        }

        /// <summary>Einheitliche Zeilenhöhe wie im Monitor Dimmer: Schrifthöhe + je 4 Einheiten oben und unten.</summary>
        private int RowHeight
        {
            get { return TextRenderer.MeasureText("Ag", _menu.Font).Height + (int)(8 * _menuScale); }
        }

        private GlyphMenuItem Item(string text, char glyph, MethodInvoker action)
        {
            GlyphMenuItem item = new GlyphMenuItem(text);
            int pad = (int)(5 * _menuScale);
            item.Padding = new Padding(0, pad, (int)(8 * _menuScale), pad);
            item.ShowShortcutKeys = true;
            item.FixedHeight = RowHeight;
            if (glyph != '\0') item.Glyph = MenuHelper.Glyph(glyph, _menuTheme.Text, (int)(16 * _menuScale));
            // Unsichtbarer Platzhalter: reserviert die volle Breite der Symbolspalte
            item.Image = MenuHelper.Blank(IconWidth, (int)(16 * _menuScale));
            item.ImageScaling = ToolStripItemImageScaling.None;
            if (action != null) item.Click += delegate { action(); };
            return item;
        }

        /// <summary>Schalter rechts im Menüeintrag statt Haken.</summary>
        private static void MakeToggle(GlyphMenuItem item, bool on)
        {
            item.IsToggle = true;
            item.ToggleOn = on;
            // Platz rechts für den Schalter: Windows reserviert die Breite des "Tastenkürzel"-Texts
            item.ShortcutKeyDisplayString = "\u2007\u2007\u2007\u2007\u2007\u2007";
        }

        private void UpdateTray()
        {
            _tray.Icon = _settings.Paused ? _trayIconPaused : _trayIcon;
            string text = L.F("WindowGrid – Fenster ziehen + {0}", KeyNames.Get(_settings.ResizeKey));
            if (text.Length > 63) text = text.Substring(0, 63);
            _tray.Text = _settings.Paused ? L.T("WindowGrid (pausiert)") : text;
        }

        private void SetPaused(bool paused)
        {
            _settings.Paused = paused;
            if (paused) _engine.DismissWindowPicker();
            _settings.Save();
            UpdateTray();
        }

        private void ShowSettings()
        {
            if (_form == null || _form.IsDisposed)
            {
                _form = new SettingsForm(_settings, _appIcon);
                _form.Saved += delegate (object sender, EventArgs e)
                {
                    SettingsForm savedForm = (SettingsForm)sender;
                    L.Language language = L.Resolve(_settings.Language);
                    if (L.Current != language)
                    {
                        L.Set(_settings.Language);
                        int page = savedForm.CurrentPage;
                        Point position = savedForm.Location;
                        _invoker.BeginInvoke((MethodInvoker)delegate
                        {
                            if (_form != savedForm || savedForm.IsDisposed) return;
                            bool saved = savedForm.SaveSucceeded;
                            savedForm.CloseWithoutAsking();
                            ShowSettings();
                            _form.Location = position;
                            _form.SelectPage(page);
                            _form.SetStatus(saved ? L.T("Gespeichert") : L.T("Autostart konnte nicht geändert werden."), saved ? StatusKind.Success : StatusKind.Error);
                        });
                    }
                    UpdateTray();
                    _engine.UpdateHotkeys(); // Strg+Win+Alt+1–9 an- oder abmelden
                    // "Automatisch aktualisieren" eingeschaltet: gleich versuchen, wenn schon eine neue Version bekannt ist
                    if (AboutDialog.AutoInstallChanged != null) AboutDialog.AutoInstallChanged();
                };
                _form.ExitRequested += delegate { ExitApp(); };
                _form.FormClosed += delegate
                {
                    _form = null;
                    Theme.Accent = _settings.Accent; // Vorschau-Farbe verwerfen, falls mit "Abbrechen" geschlossen
                };
                _form.Show();
            }
            if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;
            _form.Activate();
            _form.BringToFront();
        }

        private void WarnIfOldVersionRunning()
        {
            bool oldRunning = false;
            try
            {
                if (Process.GetProcessesByName("WindowGridOverlay").Length > 0) oldRunning = true;
                int me = Process.GetCurrentProcess().Id;
                foreach (Process p in Process.GetProcessesByName("WindowGrid"))
                {
                    if (p.Id == me) continue;
                    try
                    {
                        if (!string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                            oldRunning = true;
                    }
                    catch { oldRunning = true; }
                }
            }
            catch { }
            if (oldRunning)
            {
                _tray.ShowBalloonTip(8000, L.T("Alte WindowGrid-Version läuft noch"),
                    L.T("Bitte die alte Version (2016) beenden, sonst reagieren beide Programme beim Ziehen."),
                    ToolTipIcon.Warning);
            }
        }

        private void ExitApp()
        {
            if (_form != null && !_form.IsDisposed) _form.CloseWithoutAsking();
            if (_updateTimer != null) _updateTimer.Stop();
            if (_autoRetry != null) _autoRetry.Stop();
            _tray.Visible = false;
            _showWait.Unregister(null);
            _engine.Dispose();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tray.Dispose();
                _menu.Dispose();
                _showEvent.Dispose();
                _invoker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}