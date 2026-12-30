// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Programmdaten. AppInfo.Version erzeugt die Erstellen.bat in Quellcode\VersionInfo.cs.</summary>
    public static partial class AppInfo
    {
        public const string Name = "WindowGrid";

        public static string ExeDirectory
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        public const string ManualGerman = "Anleitung.txt", ManualEnglish = "Manual.txt";

        /// <summary>
        /// Anleitung in der eingestellten Sprache: Deutsch = Anleitung.txt, sonst Manual.txt. Fehlt die Datei
        /// (z. B. nach dem ersten Update, siehe UpdateCheck), die andere Sprache.
        /// </summary>
        public static string ManualPath
        {
            get
            {
                bool german = L.German;
                string path = Path.Combine(ExeDirectory, german ? ManualGerman : ManualEnglish);
                if (File.Exists(path)) return path;
                string other = Path.Combine(ExeDirectory, german ? ManualEnglish : ManualGerman);
                return File.Exists(other) ? other : path;
            }
        }

        /// <summary>
        /// Version für die Anzeige. In den Screenshots (--screenshots) nur Haupt.Neben, damit sich die Bilder
        /// nicht mit jedem Build ändern.
        /// </summary>
        public static string ShownVersion
        {
            get { return DisplayVersion; }
        }

        /// <summary>
        /// Angezeigte Version: nur Haupt.Neben (z. B. 1.87, globale Vorgabe „Kurze Versionsnummer“); die volle Nummer
        /// mit Datum bleibt in der Dateiversion und steht im Info-Fenster im Tooltip.
        /// </summary>
        public static string DisplayVersion
        {
            get { return ShortVersion(Version); }
        }

        /// <summary>"1.87.2026.1206" → "1.87"; kurze Nummern bleiben unverändert.</summary>
        public static string ShortVersion(string version)
        {
            string[] parts = (version ?? "").Split('.');
            return parts.Length > 2 ? parts[0] + "." + parts[1] : version ?? "";
        }
    }

    /// <summary>
    /// Einstellungen, gespeichert als %LOCALAPPDATA%\WindowGrid\WindowGrid.ini (wie die anderen Programme).
    /// Eine WindowGrid.ini früherer Versionen (neben der EXE oder unter %APPDATA%) wird beim ersten Start übernommen.
    /// </summary>
    internal sealed class Settings
    {
        // Standardraster (ab 1.121 deutlich feiner, vorher 12 × 8 mit Abstand 8): auf 16:9 mit Taskleiste quadratische Felder
        // (Full HD bei 125 %: 25,6 × 25,5 Einheiten, 4K bei 175 %: 36,6 × 37,1), Spalten glatt durch 2, 3 und 4 teilbar.
        // Gespeicherte Werte bleiben unverändert
        public const int DefaultColumns = 60, DefaultRows = 32, DefaultGap = 0;
        public int Columns = DefaultColumns;
        public int Rows = DefaultRows;
        public int Gap = DefaultGap;
        public int Dim = 35;
        public bool UseSystemAccent = true;
        public Color CustomColor = Color.FromArgb(0, 151, 167);
        public bool ShowSize = true;
        public bool ShowMargins = true;
        public bool Animate = true;
        public bool AskElevated = true;           // ab 1.101: bei Fenstern mit Administratorrechten den Neustart anbieten
        public bool ResizeEnabled = true;
        public int ResizeKey = 0x20;   // Leertaste
        public bool MoveEnabled = true;
        public int MoveKey = 0x11;     // Strg (links oder rechts)
        public bool CenterEnabled = true;
        public int CenterKey = 0x43;   // C
        public bool KeepOldTask = false;   // alte Aufgabe "WindowGrid" in der Aufgabenplanung behalten (nicht mehr fragen)
        public int SnapBarOriginal = -1;          // ursprünglicher Windows-Wert EnableSnapBar (-1 = nicht geändert)
        public QuickZone[] Zones = QuickZone.Defaults();
        public List<ZoneLayout> Layouts = ZoneLayout.Defaults(); // ab 1.101: Layouts mit gemeinsamen Trennlinien
        public RectangleF LastSelection = RectangleF.Empty; // in % des Arbeitsbereichs
        public bool Paused = false;
        public bool FirstRun = true;
        public string Language = L.AutoSetting;
        public bool NavPinned = true;   // Navigation im Einstellungsfenster angepinnt (ausgeklappt)
        // Einstellungsfenster (ab 1.104 veränderbar, Regel „Veränderbare Fenster“ und „Fenstergröße und -position“):
        // zusätzliche Breite und Höhe über der Mindestgröße in Einheiten bei 100 % (ohne Hinweisleiste), maximiert und
        // Bildschirm beim letzten Schließen. Nur lokal: nicht im Export, zählt nicht als ungespeicherte Änderung.
        public int WindowExtraWidth = 0;
        public int WindowExtraHeight = 0;
        public bool WindowMaximized = false;
        public string WindowScreen = "";
        public bool UpdateCheck = true;           // kurz nach jedem Start (und alle 6 Stunden) auf GitHub nach neuen Versionen sehen
        public bool AutoInstall = false;          // neue Version ohne Rückfrage installieren, sobald WindowGrid nicht beschäftigt ist
        public string LastUpdateCheck = "";       // Zeitpunkt der letzten erfolgreichen Prüfung (UTC, ISO 8601)
        // Administratorrechte beim automatischen Update abgelehnt: diese Version nicht mehr von selbst installieren (ab 1.126,
        // Updater.AutoAllowed). Nur lokal: nicht im Export, zählt nicht als ungespeicherte Änderung.
        public string UpdateDeclined = "";
        public bool ZoneHotkeys = true;           // Strg+Win+Alt+1–9 setzt das aktive Fenster auf die Schnellzone
        public string Excluded = "";              // Programme ohne Raster: Prozessnamen ohne .exe, mit Semikolon getrennt
        public List<MonitorGrid> Monitors = new List<MonitorGrid>(); // eigenes Raster je Monitor (sonst Spalten/Zeilen)

        private static string _filePath;

        public Color Accent
        {
            get { return UseSystemAccent ? Theme.SystemAccent : CustomColor; }
        }

        public Settings Clone()
        {
            Settings s = new Settings();
            s.CopyFrom(this);
            return s;
        }

        public void CopyFrom(Settings o)
        {
            Columns = o.Columns; Rows = o.Rows; Gap = o.Gap; Dim = o.Dim;
            UseSystemAccent = o.UseSystemAccent; CustomColor = o.CustomColor;
            ShowSize = o.ShowSize; ShowMargins = o.ShowMargins; Animate = o.Animate;
            AskElevated = o.AskElevated;
            ResizeEnabled = o.ResizeEnabled; ResizeKey = o.ResizeKey;
            MoveEnabled = o.MoveEnabled; MoveKey = o.MoveKey;
            CenterEnabled = o.CenterEnabled; CenterKey = o.CenterKey;
            KeepOldTask = o.KeepOldTask;
            SnapBarOriginal = o.SnapBarOriginal;
            Zones = new QuickZone[o.Zones.Length];
            for (int i = 0; i < o.Zones.Length; i++) Zones[i] = o.Zones[i].Clone();
            Layouts = new List<ZoneLayout>();
            foreach (ZoneLayout l in o.Layouts) Layouts.Add(l.Clone());
            LastSelection = o.LastSelection;
            Paused = o.Paused; FirstRun = o.FirstRun;
            UpdateCheck = o.UpdateCheck; LastUpdateCheck = o.LastUpdateCheck; AutoInstall = o.AutoInstall; UpdateDeclined = o.UpdateDeclined ?? "";
            ZoneHotkeys = o.ZoneHotkeys;
            NavPinned = o.NavPinned;
            CopyWindowFrom(o);
            Language = o.Language;
            Excluded = o.Excluded ?? "";
            Monitors = new List<MonitorGrid>();
            foreach (MonitorGrid m in o.Monitors) Monitors.Add(m.Clone());
        }

        /// <summary>Größe, Zustand und Bildschirm des Einstellungsfensters übernehmen (nur lokal, siehe WindowExtraWidth).</summary>
        public void CopyWindowFrom(Settings o)
        {
            WindowExtraWidth = o.WindowExtraWidth;
            WindowExtraHeight = o.WindowExtraHeight;
            WindowMaximized = o.WindowMaximized;
            WindowScreen = o.WindowScreen ?? "";
        }

        /// <summary>
        /// Verknüpfte Schnellzonen auf die Maße ihrer Layout-Zone setzen (ab 1.101). Ungültige Verknüpfungen (Layout oder
        /// Zone gibt es nicht mehr) werden aufgehoben; die Schnellzone behält dann ihre bisherigen Werte.
        /// </summary>
        public Settings()
        {
            LinkMatchingZones(); // Standard: Hälften und Drittel mit den passenden Standardzonen verknüpft
        }

        /// <summary>
        /// Nicht verknüpfte Schnellzonen mit einer Layout-Zone verknüpfen, deren Maße genau übereinstimmen (ab 1.101):
        /// beim ersten Start, beim Umstieg von einer älteren Version und nach „Standardzonen“.
        /// </summary>
        public void LinkMatchingZones()
        {
            foreach (QuickZone q in Zones)
            {
                if (q.LinkLayout >= 0) continue;
                for (int li = 0; li < Layouts.Count && q.LinkLayout < 0; li++)
                    for (int zi = 0; zi < Layouts[li].ZoneCount; zi++)
                    {
                        int l, t, r, b;
                        Layouts[li].ZoneBounds(zi, out l, out t, out r, out b);
                        if (l == q.Left && t == q.Top && r == q.Right && b == q.Bottom) { q.LinkLayout = li; q.LinkZone = zi; break; }
                    }
            }
        }

        public void ApplyLayoutLinks()
        {
            foreach (QuickZone z in Zones)
            {
                if (z.LinkLayout < 0) { z.LinkZone = -1; continue; }
                if (z.LinkLayout >= Layouts.Count || z.LinkZone < 0 || z.LinkZone >= Layouts[z.LinkLayout].ZoneCount)
                {
                    z.LinkLayout = -1;
                    z.LinkZone = -1;
                    continue;
                }
                int l, t, r, b;
                Layouts[z.LinkLayout].ZoneBounds(z.LinkZone, out l, out t, out r, out b);
                z.Left = l; z.Top = t; z.Right = r; z.Bottom = b;
            }
        }

        // ------------------------------------------------------------------ Ausnahmen und Raster je Monitor

        /// <summary>Liste der Ausnahmen bereinigen: ohne Pfad und ".exe", ohne Doppelte, mit "; " getrennt.</summary>
        public static string NormalizeExcluded(string text)
        {
            List<string> names = new List<string>();
            foreach (string raw in (text ?? "").Split(';', ',', '\n', '\r'))
            {
                string n = raw.Trim().Trim('"');
                int slash = Math.Max(n.LastIndexOf('\\'), n.LastIndexOf('/'));
                if (slash >= 0) n = n.Substring(slash + 1);
                if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                n = n.Trim();
                if (n.Length == 0) continue;
                if (!names.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) names.Add(n);
            }
            return string.Join("; ", names.ToArray());
        }

        /// <summary>true, wenn das Programm (Prozessname ohne .exe) vom Raster ausgenommen ist.</summary>
        public bool IsExcluded(string processName)
        {
            if (string.IsNullOrEmpty(processName) || string.IsNullOrEmpty(Excluded)) return false;
            foreach (string raw in Excluded.Split(';'))
                if (string.Equals(raw.Trim(), processName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Gerätename eines Bildschirms (z. B. \\.\DISPLAY1), ohne angehängte Nullzeichen.</summary>
        public static string DeviceName(Screen screen)
        {
            string n = screen != null ? screen.DeviceName ?? "" : "";
            int zero = n.IndexOf('\0');
            if (zero >= 0) n = n.Substring(0, zero);
            return n.Trim();
        }

        /// <summary>Eigenes Raster dieses Monitors (null = es gelten Spalten/Zeilen).</summary>
        public MonitorGrid GridFor(string device)
        {
            foreach (MonitorGrid m in Monitors)
                if (string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase)) return m;
            return null;
        }

        /// <summary>Ordner der Laufzeitdaten: %LOCALAPPDATA%\WindowGrid.</summary>
        public static string DataDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name); }
        }

        /// <summary>Einstellungsdatei: %LOCALAPPDATA%\WindowGrid\WindowGrid.ini.</summary>
        public static string DataPath
        {
            get { return Path.Combine(DataDirectory, "WindowGrid.ini"); }
        }

        /// <summary>Frühere Orte: neben der EXE (portabel, bis 1.41) und %APPDATA%\WindowGrid (Ersatz bei schreibgeschütztem Ordner).</summary>
        private static string[] OldPaths
        {
            get
            {
                return new[]
                {
                    Path.Combine(AppInfo.ExeDirectory, "WindowGrid.ini"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowGrid", "WindowGrid.ini")
                };
            }
        }

        /// <summary>
        /// Übernimmt eine WindowGrid.ini vom früheren Ort nach %LOCALAPPDATA%\WindowGrid und löscht die alte Datei,
        /// damit es nur noch eine gibt. Ab 1.89 wird die Altdatei zuerst begrenzt gelesen (ein Öffnen, höchstens 1 MB):
        /// Ist sie größer, bleibt sie unverändert am alten Ort und wird nicht übernommen (vorher wurde sie vollständig
        /// kopiert und gelöscht und erst danach beim Laden abgelehnt). Geschrieben wird genau der gelesene Inhalt über
        /// SafeFile; gelöscht wird das Original erst danach.
        /// Klappt das Übernehmen nicht, wird die alte Datei weiter gelesen.
        /// </summary>
        private static string MigrateOldFile()
        {
            foreach (string old in OldPaths)
            {
                if (!File.Exists(old)) continue;
                byte[] data;
                // nicht lesbar oder zu groß: nicht übernehmen; Load liest sie dann selbst, meldet den Grund und sperrt das Speichern
                try { data = ReadRetry(old); }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen übernehmen", ex);
                    return old;
                }
                // zu groß oder keine WindowGrid.ini: ebenso (nie fremden Inhalt in den Datenordner kopieren)
                if (data == null || !IsSettingsText(Encoding.UTF8.GetString(data))) return old;
                try
                {
                    SafeFile.WriteBytes(DataPath, data, false, true); // schlägt fehl, wenn es WindowGrid.ini inzwischen gibt – nichts überschreiben
                }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen übernehmen", ex);
                    return File.Exists(DataPath) ? DataPath : old;
                }
                try { SafeFile.DeleteFile(old); } catch { } // z. B. Ordner ohne Schreibrechte: alte Datei bleibt, wird aber nicht mehr gelesen
                return DataPath;
            }
            return null;
        }

        public static Settings Load()
        {
            string path = File.Exists(DataPath) ? DataPath : MigrateOldFile();
            if (path == null)
            {
                Settings fresh = new Settings();
                fresh.ImportOldWindowGrid();
                return fresh;
            }
            _filePath = path;
            string reason;
            try
            {
                byte[] data = ReadRetry(path);
                if (data == null) reason = L.T("Die Datei ist zu groß.");
                else
                {
                    string text;
                    using (StreamReader r = new StreamReader(new MemoryStream(data), Encoding.UTF8, true)) text = r.ReadToEnd();
                    if (IsSettingsText(text))
                    {
                        Settings s = new Settings();
                        s.ParseText(text);
                        return s;
                    }
                    reason = L.T("Die Datei ist beschädigt oder enthält keine WindowGrid-Einstellungen.");
                }
            }
            catch (Exception ex) { reason = L.F("Die Datei kann nicht gelesen werden: {0}", ex.Message); }
            LoadProblem = reason;
            Log.Write("Einstellungen laden", path + ": " + reason + " Die Datei wird bis zum Neustart nicht geschrieben.");
            Settings defaults = new Settings();
            defaults.FirstRun = false; // kein erster Start, nur nicht lesbar
            return defaults;
        }

        /// <summary>
        /// Grund, warum die vorhandene Einstellungsdatei nicht geladen wurde (Regel „Eigene Einstellungs- und Datendateien
        /// laden“, ab 1.110); null = alles in Ordnung. Solange er gesetzt ist, schreibt Save nichts (auch nicht nebenbei) und
        /// außerhalb der Datei bleibt alles, wie es ist (Autostart, alte Aufgabe, Andocklayouts, automatische Updates).
        /// </summary>
        public static string LoadProblem { get; private set; }

        /// <summary>Tatsächlich verwendete Einstellungsdatei (auch ein früherer Ort).</summary>
        public static string CurrentPath { get { return _filePath ?? DataPath; } }

        /// <summary>
        /// „Neu beginnen“ (nur nach ausdrücklicher Bestätigung): Die nicht lesbare Datei wird umbenannt und bleibt als
        /// WindowGrid-alt-&lt;Datum&gt;.ini im selben Ordner; danach gelten Standardwerte und es wird wieder gespeichert.
        /// </summary>
        public static Settings StartOver()
        {
            string path = CurrentPath;
            string stem = Path.Combine(Path.GetDirectoryName(path),
                "WindowGrid-alt-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture));
            string copy = stem + ".ini";
            for (int i = 2; File.Exists(copy); i++) copy = stem + "-" + i.ToString(CultureInfo.InvariantCulture) + ".ini";
            if (File.Exists(path)) SafeFile.RenameFile(path, Path.GetFileName(copy));
            Log.Write("Einstellungen laden", "Neu begonnen, alte Datei: " + copy);
            LoadProblem = null;
            _filePath = null;
            return new Settings();
        }

        /// <summary>Datei lesen (höchstens MaxFile, sonst null); ist sie gerade gesperrt, bis zu 1 s lang wiederholen.</summary>
        private static byte[] ReadRetry(string path)
        {
            for (int i = 0; ; i++)
            {
                try { return SafeIo.ReadBytes(path, MaxFile); }
                catch (Exception ex)
                {
                    if (i >= 9 || !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                }
                System.Threading.Thread.Sleep(100);
            }
        }

        /// <summary>Gleiche Grenze beim Lesen und Schreiben, damit nie eine Datei entsteht, die danach nicht mehr lesbar ist.</summary>
        private const int MaxFile = 1024 * 1024;

        /// <summary>Jede WindowGrid.ini (seit der ersten Version) enthält diese beiden Einträge.</summary>
        private static bool IsSettingsText(string text)
        {
            return text.IndexOf("[Raster]", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   text.IndexOf("Spalten", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Einstellungsdatei mit einem einzigen Öffnen und höchstens 1 MB lesen; null, wenn sie größer ist.</summary>
        private static string ReadLimited(string path)
        {
            return SafeIo.ReadText(path, MaxFile);
        }

        /// <summary>Einstellungen aus einer anderen Datei lesen (Import). null, wenn die Datei keine WindowGrid.ini ist.</summary>
        public static Settings LoadFrom(string path)
        {
            try
            {
                // Datei von außen: einmal öffnen, höchstens 1 MB lesen (eine WindowGrid.ini hat nur wenige KB)
                // und genau diesen Text prüfen und einlesen
                string text = ReadLimited(path);
                if (text == null || !IsSettingsText(text)) return null;
                Settings s = new Settings();
                s.ParseText(text);
                s.FirstRun = false;
                return s;
            }
            catch (Exception ex)
            {
                Log.Write("Einstellungen importieren", ex);
                return null;
            }
        }

        private void ParseText(string text)
        {
            Settings s = this;
            {
                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                s.Columns = GetInt(values, "Spalten", s.Columns, 1, 100);
                s.Rows = GetInt(values, "Zeilen", s.Rows, 1, 100);
                s.Gap = GetInt(values, "Abstand", s.Gap, 0, 64);
                s.Dim = GetInt(values, "Abdunkelung", s.Dim, 0, 80);
                s.UseSystemAccent = GetBool(values, "WindowsAkzentfarbe", s.UseSystemAccent);
                s.CustomColor = GetColor(values, "EigeneFarbe", s.CustomColor);
                s.ShowSize = GetBool(values, "GroesseAnzeigen", s.ShowSize);
                s.ShowMargins = GetBool(values, "AbstaendeAnzeigen", s.ShowMargins);
                s.Animate = GetBool(values, "Animation", s.Animate);
                s.AskElevated = GetBool(values, "AdminRueckfrage", s.AskElevated);
                // ältere Einträge (Leertaste/Strg) werden noch gelesen
                s.ResizeEnabled = GetBool(values, "GroesseAktiv", GetBool(values, "Leertaste", s.ResizeEnabled));
                s.ResizeKey = GetInt(values, "TasteGroesse", s.ResizeKey, 7, 254);
                s.MoveEnabled = GetBool(values, "VerschiebenAktiv", GetBool(values, "Strg", s.MoveEnabled));
                s.MoveKey = GetInt(values, "TasteVerschieben", s.MoveKey, 7, 254);
                s.CenterEnabled = GetBool(values, "ZentrierenAktiv", s.CenterEnabled);
                s.CenterKey = GetInt(values, "TasteZentrieren", s.CenterKey, 7, 254);
                s.KeepOldTask = GetBool(values, "AlteAufgabeBehalten", s.KeepOldTask);
                s.SnapBarOriginal = GetInt(values, "AndocklayoutsVorher", s.SnapBarOriginal, -1, 1);
                for (int i = 0; i < s.Zones.Length; i++)
                {
                    string z;
                    if (values.TryGetValue("Zone" + (i + 1), out z))
                    {
                        QuickZone q = QuickZone.Parse(z);
                        if (q != null) s.Zones[i] = q;
                    }
                }
                // ab 1.101: Layouts (höchstens 9) und Verknüpfungen der Schnellzonen; ältere Versionen ignorieren die Schlüssel.
                // Ohne „LayoutAnzahl“ stammt die Datei von einer älteren Version: dann die Standard-Layouts behalten und
                // nur Schnellzonen mit genau passenden Maßen verknüpfen (eigene Werte bleiben unverändert).
                foreach (QuickZone q in s.Zones) q.LinkLayout = q.LinkZone = -1;
                if (!values.ContainsKey("LayoutAnzahl")) s.LinkMatchingZones();
                else s.Layouts.Clear();
                for (int i = 1; i <= ZoneLayout.MaxLayouts && values.ContainsKey("LayoutAnzahl"); i++)
                {
                    string lv;
                    if (!values.TryGetValue("Layout" + i, out lv)) continue;
                    ZoneLayout l = ZoneLayout.Parse(lv);
                    if (l != null) s.Layouts.Add(l);
                }
                for (int i = 0; i < s.Zones.Length && values.ContainsKey("LayoutAnzahl"); i++)
                {
                    string lk;
                    if (!values.TryGetValue("Zone" + (i + 1) + "Layout", out lk)) continue;
                    string[] p = lk.Split(':');
                    int li, zi;
                    if (p.Length == 2 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out li) &&
                        int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out zi))
                    {
                        s.Zones[i].LinkLayout = li - 1;
                        s.Zones[i].LinkZone = zi - 1;
                    }
                }
                s.ApplyLayoutLinks();
                string last;
                if (values.TryGetValue("LetzteAuswahl", out last)) s.LastSelection = ParseRect(last);
                s.Paused = GetBool(values, "Pausiert", s.Paused);
                s.FirstRun = GetBool(values, "ErsterStart", s.FirstRun);
                s.NavPinned = GetBool(values, "NavigationAngepinnt", s.NavPinned);
                s.WindowExtraWidth = GetInt(values, "FensterMehrBreite", 0, 0, 10000);
                s.WindowExtraHeight = GetInt(values, "FensterMehrHoehe", 0, 0, 10000);
                s.WindowMaximized = GetBool(values, "FensterMaximiert", false);
                string screen;
                if (values.TryGetValue("FensterBildschirm", out screen)) s.WindowScreen = screen.Trim();
                string language;
                if (values.TryGetValue("Sprache", out language) || values.TryGetValue("Language", out language)) s.Language = L.ParseSetting(language);
                s.UpdateCheck = GetBool(values, "UpdatesPruefen", s.UpdateCheck);
                s.AutoInstall = GetBool(values, "AutomatischAktualisieren", s.AutoInstall);
                string lastCheck;
                if (values.TryGetValue("LetzteUpdatePruefung", out lastCheck)) s.LastUpdateCheck = lastCheck.Trim();
                string declined;
                if (values.TryGetValue("UpdateAbgelehnt", out declined)) s.UpdateDeclined = declined.Trim();
                s.ZoneHotkeys = GetBool(values, "SchnellzonenTasten", s.ZoneHotkeys);
                string excluded;
                if (values.TryGetValue("Ausnahmen", out excluded)) s.Excluded = NormalizeExcluded(excluded);
                s.Monitors.Clear();
                for (int i = 1; i <= 16; i++)
                {
                    string mon;
                    if (!values.TryGetValue("Monitor" + i, out mon)) continue;
                    MonitorGrid mg = MonitorGrid.Parse(mon);
                    if (mg != null && s.GridFor(mg.Device) == null) s.Monitors.Add(mg);
                }
            }
        }

        /// <summary>Übernimmt beim ersten Start die Rasterwerte aus der alten WindowGrid.settings, falls vorhanden.</summary>
        private void ImportOldWindowGrid()
        {
            string[] candidates =
            {
                Path.Combine(AppInfo.ExeDirectory, "WindowGrid.settings")
            };
            foreach (string c in candidates)
            {
                try
                {
                    // automatischer Zugriff auf den Programmordner: nur lokal ohne Umleitung, höchstens 1 MB
                    if (!SafeIo.IsLocalUnredirected(c) || !File.Exists(c)) continue;
                    string json = SafeIo.ReadText(c, 1024 * 1024); // ein Öffnen, Grenze beim Lesen
                    if (json == null) continue;
                    Match mx = Rx.Match(json, "\"GridX\"\\s*:\\s*(\\d+)");
                    Match my = Rx.Match(json, "\"GridY\"\\s*:\\s*(\\d+)");
                    if (mx.Success && my.Success)
                    {
                        Columns = Math.Max(1, Math.Min(100, int.Parse(mx.Groups[1].Value)));
                        Rows = Math.Max(1, Math.Min(100, int.Parse(my.Groups[1].Value)));
                        Gap = Columns > 24 || Rows > 24 ? 0 : 8; // grobes altes Raster behält den Abstand
                    }
                    Match mc = Rx.Match(json, "\"ColorStart\"\\s*:\\s*\"#([0-9A-Fa-f]{8})\"");
                    if (mc.Success)
                    {
                        int argb = int.Parse(mc.Groups[1].Value, NumberStyles.HexNumber);
                        CustomColor = Color.FromArgb(255, Color.FromArgb(argb));
                    }
                    return;
                }
                catch { }
            }
        }

        public bool Save()
        {
            if (LoadProblem != null) return false; // nicht lesbare Datei bis zum Neustart nicht anfassen
            string text = ToIni();
            string[] targets = _filePath != null && _filePath != DataPath ? new[] { DataPath, _filePath } : new[] { DataPath };
            Exception last = null;
            foreach (string t in targets)
            {
                try
                {
                    WriteAtomic(t, text, true);
                    _filePath = t;
                    return true;
                }
                catch (Exception ex) { last = ex; }
            }
            Log.Write("Einstellungen speichern", last);
            return false;
        }

        /// <summary>Einstellungen in eine andere Datei schreiben (Export).</summary>
        public void SaveTo(string path)
        {
            WriteAtomic(path, ToIni(false), false); // Ziel vom Benutzer gewählt (auch Netzlaufwerk oder umgeleiteter Ordner)
        }

        /// <summary>
        /// Datei sicher schreiben (Befund P3, seit 1.110 über SafeFile): vollständig in eine neue Hilfsdatei im Zielordner, dann
        /// über denselben Handle in einem Schritt ersetzen. Bricht das Schreiben ab oder geht das Ersetzen nicht, bleibt die
        /// bisherige Datei unverändert und die Ausnahme geht an den Aufrufer. Mit checkFolder (automatisches Speichern) schreibt
        /// WindowGrid als Administrator nie in einen umgeleiteten Ordner (Befund P2).
        /// </summary>
        private static void WriteAtomic(string path, string text, bool checkFolder)
        {
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            if (data.Length > MaxFile) throw new IOException(L.T("Die Datei ist zu groß."));
            SafeFile.WriteBytes(path, data, true, checkFolder);
        }

        /// <summary>Inhalt der WindowGrid.ini.</summary>
        public string ToIni()
        {
            return ToIni(true);
        }

        /// <summary>Inhalt der WindowGrid.ini; ohne <paramref name="window"/> fehlen die Fensterangaben und das abgelehnte Update (Export, Vergleich).</summary>
        public string ToIni(bool window)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; WindowGrid " + AppInfo.Version + " - Einstellungen");
            sb.AppendLine("[Raster]");
            sb.AppendLine("Spalten=" + Columns);
            sb.AppendLine("Zeilen=" + Rows);
            sb.AppendLine("Abstand=" + Gap);
            sb.AppendLine("[Bedienung]");
            sb.AppendLine("; Tasten als virtueller Tastencode (32 = Leertaste, 17 = Strg, 16 = Umschalt, 18 = Alt)");
            sb.AppendLine("GroesseAktiv=" + B(ResizeEnabled));
            sb.AppendLine("TasteGroesse=" + ResizeKey);
            sb.AppendLine("VerschiebenAktiv=" + B(MoveEnabled));
            sb.AppendLine("TasteVerschieben=" + MoveKey);
            sb.AppendLine("ZentrierenAktiv=" + B(CenterEnabled));
            sb.AppendLine("TasteZentrieren=" + CenterKey);
            sb.AppendLine("[Darstellung]");
            sb.AppendLine("Abdunkelung=" + Dim);
            sb.AppendLine("WindowsAkzentfarbe=" + B(UseSystemAccent));
            sb.AppendLine("EigeneFarbe=#" + CustomColor.R.ToString("X2") + CustomColor.G.ToString("X2") + CustomColor.B.ToString("X2"));
            sb.AppendLine("GroesseAnzeigen=" + B(ShowSize));
            sb.AppendLine("AbstaendeAnzeigen=" + B(ShowMargins));
            sb.AppendLine("Animation=" + B(Animate));
            sb.AppendLine("AdminRueckfrage=" + B(AskElevated));
            sb.AppendLine("[Allgemein]");
            sb.AppendLine("; Sprache der Oberfläche: Auto (nach Windows) oder Sprachcode (de, en, sk)");
            sb.AppendLine("Sprache=" + Language);
            sb.AppendLine("Pausiert=" + B(Paused));
            sb.AppendLine("AlteAufgabeBehalten=" + B(KeepOldTask));
            sb.AppendLine("; Beim Start auf GitHub nach einer neuen Version sehen, höchstens einmal täglich (1 = ja)");
            sb.AppendLine("UpdatesPruefen=" + B(UpdateCheck));
            sb.AppendLine("AutomatischAktualisieren=" + B(AutoInstall));
            sb.AppendLine("LetzteUpdatePruefung=" + LastUpdateCheck);
            sb.AppendLine("; Ursprünglicher Windows-Wert aus einer früheren Version (wird beim Start zurückgesetzt, -1 = nichts zu tun)");
            sb.AppendLine("AndocklayoutsVorher=" + SnapBarOriginal);
            sb.AppendLine("[Schnellzonen]");
            sb.AppendLine("; Name|Links|Oben|Rechts|Unten in Prozent des Arbeitsbereichs");
            for (int i = 0; i < Zones.Length; i++) sb.AppendLine("Zone" + (i + 1) + "=" + Zones[i].ToIni());
            sb.AppendLine("; Layouts: Name|Spaltengrenzen|Zeilengrenzen je Spalte (mit ; getrennt), alles in Prozent");
            sb.AppendLine("LayoutAnzahl=" + Math.Min(Layouts.Count, ZoneLayout.MaxLayouts));
            for (int i = 0; i < Layouts.Count && i < ZoneLayout.MaxLayouts; i++) sb.AppendLine("Layout" + (i + 1) + "=" + Layouts[i].ToIni());
            sb.AppendLine("; Verknüpfte Schnellzonen: ZoneNLayout=Layout:Zone (Werte kommen dann aus dem Layout)");
            for (int i = 0; i < Zones.Length; i++)
                if (Zones[i].LinkLayout >= 0)
                    sb.AppendLine("Zone" + (i + 1) + "Layout=" + (Zones[i].LinkLayout + 1) + ":" + (Zones[i].LinkZone + 1));
            sb.AppendLine("LetzteAuswahl=" + RectToIni(LastSelection));
            sb.AppendLine("ErsterStart=" + B(FirstRun));
            sb.AppendLine("NavigationAngepinnt=" + B(NavPinned));
            if (window)
            {
                sb.AppendLine("; Einstellungsfenster: zusätzliche Breite/Höhe über der Mindestgröße (bei 100 %), maximiert, Bildschirm");
                sb.AppendLine("FensterMehrBreite=" + WindowExtraWidth);
                sb.AppendLine("FensterMehrHoehe=" + WindowExtraHeight);
                sb.AppendLine("FensterMaximiert=" + B(WindowMaximized));
                sb.AppendLine("FensterBildschirm=" + (WindowScreen ?? "").Replace("\r", "").Replace("\n", ""));
                sb.AppendLine("; Version, für die beim automatischen Update die Administratorrechte abgelehnt wurden (leer = keine)");
                sb.AppendLine("UpdateAbgelehnt=" + (UpdateDeclined ?? "").Replace("\r", "").Replace("\n", ""));
            }
            sb.AppendLine("; Strg+Win+Alt+1 bis 9 setzt das aktive Fenster ohne Maus auf die Schnellzone (1 = ja)");
            sb.AppendLine("SchnellzonenTasten=" + B(ZoneHotkeys));
            sb.AppendLine("[Ausnahmen]");
            sb.AppendLine("; Programme, bei denen WindowGrid nichts tut: Prozessnamen ohne .exe, mit Semikolon getrennt");
            sb.AppendLine("Ausnahmen=" + (Excluded ?? ""));
            sb.AppendLine("[Monitore]");
            sb.AppendLine("; Eigenes Raster je Monitor: Gerätename|Spalten|Zeilen (ohne Eintrag gelten Spalten/Zeilen von oben)");
            // nach Gerätename sortiert, damit die Reihenfolge der Einträge keine Rolle spielt
            List<MonitorGrid> sorted = new List<MonitorGrid>(Monitors);
            sorted.Sort(delegate (MonitorGrid a, MonitorGrid b) { return string.Compare(a.Device, b.Device, StringComparison.OrdinalIgnoreCase); });
            for (int i = 0; i < sorted.Count; i++) sb.AppendLine("Monitor" + (i + 1) + "=" + sorted[i].ToIni());
            return sb.ToString();
        }

        private static string B(bool b) { return b ? "1" : "0"; }

        private static string RectToIni(RectangleF r)
        {
            if (r.IsEmpty) return "";
            CultureInfo c = CultureInfo.InvariantCulture;
            return r.Left.ToString("0.###", c) + "|" + r.Top.ToString("0.###", c) + "|" + r.Right.ToString("0.###", c) + "|" + r.Bottom.ToString("0.###", c);
        }

        private static RectangleF ParseRect(string s)
        {
            string[] p = (s ?? "").Split('|');
            if (p.Length != 4) return RectangleF.Empty;
            float l, t, r, b;
            CultureInfo c = CultureInfo.InvariantCulture;
            if (!float.TryParse(p[0], NumberStyles.Float, c, out l) || !float.TryParse(p[1], NumberStyles.Float, c, out t) ||
                !float.TryParse(p[2], NumberStyles.Float, c, out r) || !float.TryParse(p[3], NumberStyles.Float, c, out b)) return RectangleF.Empty;
            if (r <= l || b <= t) return RectangleF.Empty;
            return RectangleF.FromLTRB(l, t, r, b);
        }

        private static int GetInt(Dictionary<string, string> v, string key, int def, int min, int max)
        {
            string s;
            int i;
            if (v.TryGetValue(key, out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i))
                return Math.Max(min, Math.Min(max, i));
            return def;
        }

        private static bool GetBool(Dictionary<string, string> v, string key, bool def)
        {
            string s;
            if (!v.TryGetValue(key, out s)) return def;
            s = s.ToLowerInvariant();
            return s == "1" || s == "true" || s == "ja";
        }

        private static Color GetColor(Dictionary<string, string> v, string key, Color def)
        {
            string s;
            if (!v.TryGetValue(key, out s)) return def;
            s = s.TrimStart('#');
            int rgb;
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return def;
        }
    }

    /// <summary>Eigenes Raster eines Monitors (Gerätename wie \\.\DISPLAY2).</summary>
    internal sealed class MonitorGrid
    {
        public string Device;
        public int Columns, Rows;

        public MonitorGrid(string device, int columns, int rows)
        {
            Device = device;
            Columns = Math.Max(1, Math.Min(100, columns));
            Rows = Math.Max(1, Math.Min(100, rows));
        }

        public MonitorGrid Clone() { return new MonitorGrid(Device, Columns, Rows); }

        public string ToIni() { return Device + "|" + Columns + "|" + Rows; }

        public static MonitorGrid Parse(string s)
        {
            string[] p = (s ?? "").Split('|');
            int c, r;
            if (p.Length != 3 || p[0].Trim().Length == 0 || !int.TryParse(p[1], out c) || !int.TryParse(p[2], out r)) return null;
            return new MonitorGrid(p[0].Trim(), c, r);
        }
    }

    /// <summary>Schnellzone: Bereich in Prozent des Arbeitsbereichs (unabhängig von der Rasterfeinheit).</summary>
    internal sealed class QuickZone
    {
        public string Name;
        public int Left, Top, Right, Bottom;

        public QuickZone(string name, int l, int t, int r, int b)
        {
            Name = name; Left = l; Top = t; Right = r; Bottom = b;
        }

        /// <summary>Verknüpfung mit einer Layout-Zone (0-basiert, -1 = keine); die Werte kommen dann aus dem Layout.</summary>
        public int LinkLayout = -1, LinkZone = -1;

        public bool IsLinked { get { return LinkLayout >= 0; } }

        public QuickZone Clone()
        {
            QuickZone c = new QuickZone(Name, Left, Top, Right, Bottom);
            c.LinkLayout = LinkLayout;
            c.LinkZone = LinkZone;
            return c;
        }

        public RectangleF Frac
        {
            get { return RectangleF.FromLTRB(Left, Top, Right, Bottom); }
        }

        public bool IsValid
        {
            get { return Right > Left && Bottom > Top; }
        }

        private static readonly string[] DefaultNames =
        {
            "Linke Hälfte", "Rechte Hälfte", "Mittleres Drittel",
            "Linkes Drittel", "Rechtes Drittel", "Linke zwei Drittel",
            "Rechte zwei Drittel", "Mitte", "Ganzer Bildschirm"
        };

        public string DisplayName(int index)
        {
            string german = DefaultNames[index];
            return Name == german ? L.T(german) : Name;
        }

        public static QuickZone[] Defaults()
        {
            return new QuickZone[]
            {
                new QuickZone(DefaultNames[0], 0, 0, 50, 100),
                new QuickZone(DefaultNames[1], 50, 0, 100, 100),
                new QuickZone(DefaultNames[2], 33, 0, 67, 100),
                new QuickZone(DefaultNames[3], 0, 0, 33, 100),
                new QuickZone(DefaultNames[4], 67, 0, 100, 100),
                new QuickZone(DefaultNames[5], 0, 0, 67, 100),
                new QuickZone(DefaultNames[6], 33, 0, 100, 100),
                new QuickZone(DefaultNames[7], 20, 10, 80, 90),
                new QuickZone(DefaultNames[8], 0, 0, 100, 100)
            };
        }

        public string ToIni()
        {
            return (Name ?? "").Replace("|", "/") + "|" + Left + "|" + Top + "|" + Right + "|" + Bottom;
        }

        public static QuickZone Parse(string s)
        {
            string[] p = (s ?? "").Split('|');
            if (p.Length != 5) return null;
            int l, t, r, b;
            if (!int.TryParse(p[1], out l) || !int.TryParse(p[2], out t) || !int.TryParse(p[3], out r) || !int.TryParse(p[4], out b)) return null;
            l = Math.Max(0, Math.Min(100, l)); t = Math.Max(0, Math.Min(100, t));
            r = Math.Max(0, Math.Min(100, r)); b = Math.Max(0, Math.Min(100, b));
            return new QuickZone(p[0].Trim(), l, t, r, b);
        }
    }
    /// <summary>
    /// Layout (ab 1.101, Idee von Vaso73): Aufteilung des Bildschirms in Spalten, jede Spalte optional waagrecht geteilt.
    /// Benachbarte Zonen teilen sich ihre Trennlinie; verschiebt man sie, ändern sich beide Zonen zusammen. Zonen werden
    /// spaltenweise von links oben gezählt. Alle Werte in ganzen Prozent des Arbeitsbereichs.
    /// </summary>
    internal sealed class ZoneLayout
    {
        public const int MaxLayouts = 9, MaxColumns = 6, MaxRows = 6, MinSize = 5;

        public string Name;
        /// <summary>Spaltengrenzen von links nach rechts, beginnt mit 0 und endet mit 100.</summary>
        public List<int> Cols = new List<int>();
        /// <summary>Zeilengrenzen je Spalte von oben nach unten, je mit 0 beginnend und mit 100 endend.</summary>
        public List<List<int>> Rows = new List<List<int>>();

        /// <summary>Neues Layout aus Spaltengrenzen, jede Spalte ungeteilt.</summary>
        public static ZoneLayout Create(string name, params int[] cols)
        {
            ZoneLayout l = new ZoneLayout();
            l.Name = name;
            l.Cols.AddRange(cols.Length >= 2 ? cols : new[] { 0, 50, 100 });
            for (int c = 0; c < l.Cols.Count - 1; c++) l.Rows.Add(new List<int> { 0, 100 });
            return l;
        }

        /// <summary>Standard-Layouts „Hälften“ und „Drittel“ (passend zu den Standardzonen 1–5).</summary>
        public static List<ZoneLayout> Defaults()
        {
            return new List<ZoneLayout>
            {
                Create("Hälften", 0, 50, 100),
                Create("Drittel", 0, 33, 67, 100)
            };
        }

        /// <summary>Anzeigename: die Standardnamen erscheinen in der eingestellten Sprache.</summary>
        public string DisplayName
        {
            get
            {
                if (Name == "Hälften") return L.T("Hälften");
                if (Name == "Drittel") return L.T("Drittel");
                return Name;
            }
        }

        public ZoneLayout Clone()
        {
            ZoneLayout c = new ZoneLayout();
            c.Name = Name;
            c.Cols.AddRange(Cols);
            foreach (List<int> r in Rows) c.Rows.Add(new List<int>(r));
            return c;
        }

        public int ColumnCount { get { return Cols.Count - 1; } }

        public int ZoneCount
        {
            get
            {
                int n = 0;
                foreach (List<int> r in Rows) n += r.Count - 1;
                return n;
            }
        }

        /// <summary>Spalte und Zeile der Zone mit dieser Nummer (0-basiert); false, wenn es sie nicht gibt.</summary>
        public bool Locate(int zone, out int col, out int row)
        {
            col = row = -1;
            if (zone < 0) return false;
            int n = zone;
            for (int c = 0; c < Rows.Count; c++)
            {
                int count = Rows[c].Count - 1;
                if (n < count) { col = c; row = n; return true; }
                n -= count;
            }
            return false;
        }

        public int IndexOf(int col, int row)
        {
            int n = 0;
            for (int c = 0; c < col; c++) n += Rows[c].Count - 1;
            return n + row;
        }

        public void ZoneBounds(int zone, out int left, out int top, out int right, out int bottom)
        {
            int c, r;
            if (!Locate(zone, out c, out r)) { left = top = 0; right = bottom = 100; return; }
            left = Cols[c]; right = Cols[c + 1];
            top = Rows[c][r]; bottom = Rows[c][r + 1];
        }

        /// <summary>Zone, die den Punkt (in Prozent) enthält; -1, wenn keine.</summary>
        public int ZoneAt(float x, float y)
        {
            for (int c = 0; c < ColumnCount; c++)
            {
                if (x < Cols[c] || x > Cols[c + 1]) continue;
                for (int r = 0; r < Rows[c].Count - 1; r++)
                    if (y >= Rows[c][r] && y <= Rows[c][r + 1]) return IndexOf(c, r);
            }
            return -1;
        }

        public string ToIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append((Name ?? "").Replace("|", "/")).Append('|');
            sb.Append(Join(Cols)).Append('|');
            for (int c = 0; c < Rows.Count; c++)
            {
                if (c > 0) sb.Append(';');
                sb.Append(Join(Rows[c]));
            }
            return sb.ToString();
        }

        private static string Join(List<int> list)
        {
            string[] parts = new string[list.Count];
            for (int i = 0; i < list.Count; i++) parts[i] = list[i].ToString(CultureInfo.InvariantCulture);
            return string.Join(",", parts);
        }

        /// <summary>Einlesen mit Prüfung (Grenzen aufsteigend, mindestens MinSize Abstand, höchstens 6×6); null bei Fehler.</summary>
        public static ZoneLayout Parse(string s)
        {
            if (s == null || s.Length > 2000) return null;
            string[] p = s.Split('|');
            if (p.Length != 3) return null;
            ZoneLayout l = new ZoneLayout();
            l.Name = p[0].Trim();
            if (l.Name.Length > 40) l.Name = l.Name.Substring(0, 40);
            if (!ParseBounds(p[1], MaxColumns, l.Cols)) return null;
            string[] rows = p[2].Split(';');
            if (rows.Length != l.ColumnCount) return null;
            foreach (string r in rows)
            {
                List<int> list = new List<int>();
                if (!ParseBounds(r, MaxRows, list)) return null;
                l.Rows.Add(list);
            }
            return l;
        }

        private static bool ParseBounds(string text, int maxParts, List<int> into)
        {
            string[] parts = text.Split(',');
            if (parts.Length < 2 || parts.Length > maxParts + 1) return false;
            int last = -1;
            foreach (string part in parts)
            {
                int v;
                if (!int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out v) || v > 100) return false;
                if (last >= 0 && v - last < MinSize) return false;
                into.Add(v);
                last = v;
            }
            return into[0] == 0 && into[into.Count - 1] == 100;
        }
    }
}