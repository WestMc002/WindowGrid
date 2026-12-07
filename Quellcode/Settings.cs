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
                bool german = Ui.Language == UiLanguage.DE;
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
        public int Columns = 12;
        public int Rows = 8;
        public int Gap = 8;
        public int Dim = 35;
        public bool UseSystemAccent = true;
        public Color CustomColor = Color.FromArgb(0, 151, 167);
        public bool ShowSize = true;
        public bool ShowMargins = true;
        public bool Animate = true;
        public bool ResizeEnabled = true;
        public int ResizeKey = 0x20;   // Leertaste
        public bool MoveEnabled = true;
        public int MoveKey = 0x11;     // Strg (links oder rechts)
        public bool CenterEnabled = true;
        public int CenterKey = 0x43;   // C
        public bool KeepOldTask = false;   // alte Aufgabe "WindowGrid" in der Aufgabenplanung behalten (nicht mehr fragen)
        public int SnapBarOriginal = -1;          // ursprünglicher Windows-Wert EnableSnapBar (-1 = nicht geändert)
        public QuickZone[] Zones = QuickZone.Defaults();
        public RectangleF LastSelection = RectangleF.Empty; // in % des Arbeitsbereichs
        public bool Paused = false;
        public bool FirstRun = true;
        public UiLanguage Language = UiLanguage.Auto;
        public bool NavPinned = true;   // Navigation im Einstellungsfenster angepinnt (ausgeklappt)
        public bool UpdateCheck = true;           // kurz nach jedem Start (und alle 6 Stunden) auf GitHub nach neuen Versionen sehen
        public bool AutoInstall = false;          // neue Version ohne Rückfrage installieren, sobald WindowGrid nicht beschäftigt ist
        public string LastUpdateCheck = "";       // Zeitpunkt der letzten erfolgreichen Prüfung (UTC, ISO 8601)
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
            ResizeEnabled = o.ResizeEnabled; ResizeKey = o.ResizeKey;
            MoveEnabled = o.MoveEnabled; MoveKey = o.MoveKey;
            CenterEnabled = o.CenterEnabled; CenterKey = o.CenterKey;
            KeepOldTask = o.KeepOldTask;
            SnapBarOriginal = o.SnapBarOriginal;
            Zones = new QuickZone[o.Zones.Length];
            for (int i = 0; i < o.Zones.Length; i++) Zones[i] = o.Zones[i].Clone();
            LastSelection = o.LastSelection;
            Paused = o.Paused; FirstRun = o.FirstRun;
            UpdateCheck = o.UpdateCheck; LastUpdateCheck = o.LastUpdateCheck; AutoInstall = o.AutoInstall;
            ZoneHotkeys = o.ZoneHotkeys;
            NavPinned = o.NavPinned;
            Language = o.Language;
            Excluded = o.Excluded ?? "";
            Monitors = new List<MonitorGrid>();
            foreach (MonitorGrid m in o.Monitors) Monitors.Add(m.Clone());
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
        /// kopiert und gelöscht und erst danach beim Laden abgelehnt). Geschrieben wird genau der gelesene Inhalt in
        /// eine temporäre Datei, die dann den Namen WindowGrid.ini bekommt; gelöscht wird das Original erst danach.
        /// Klappt das Übernehmen nicht, wird die alte Datei weiter gelesen.
        /// </summary>
        private static string MigrateOldFile()
        {
            foreach (string old in OldPaths)
            {
                if (!File.Exists(old)) continue;
                byte[] data;
                try { data = SafeIo.ReadBytes(old, 1024 * 1024); }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen übernehmen", ex);
                    continue;
                }
                if (data == null)
                {
                    Log.Write("Einstellungen übernehmen", "Eine frühere WindowGrid.ini ist größer als 1 MB – nicht übernommen, sie bleibt unverändert am bisherigen Ort.");
                    continue;
                }
                string temp = null;
                try
                {
                    Directory.CreateDirectory(DataDirectory);
                    temp = Path.Combine(DataDirectory, "WindowGrid.ini." + Guid.NewGuid().ToString("N") + ".tmp");
                    using (FileStream fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(data, 0, data.Length);
                        fs.Flush(true);
                    }
                    File.Move(temp, DataPath); // schlägt fehl, wenn es WindowGrid.ini inzwischen gibt – nichts überschreiben
                    temp = null;
                }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen übernehmen", ex);
                    if (temp != null) try { File.Delete(temp); } catch { }
                    return File.Exists(DataPath) ? DataPath : old;
                }
                try { File.Delete(old); } catch { } // z. B. Ordner ohne Schreibrechte: alte Datei bleibt, wird aber nicht mehr gelesen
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
            Settings s = new Settings();
            try
            {
                string text = ReadLimited(path);
                if (text == null) Log.Write("Einstellungen laden", "Die Einstellungsdatei ist größer als 1 MB und wird nicht gelesen.");
                else s.ParseText(text);
            }
            catch (Exception ex) { Log.Write("Einstellungen laden", ex); }
            return s;
        }

        /// <summary>Einstellungsdatei mit einem einzigen Öffnen und höchstens 1 MB lesen; null, wenn sie größer ist.</summary>
        private static string ReadLimited(string path)
        {
            return SafeIo.ReadText(path, 1024 * 1024);
        }

        /// <summary>Einstellungen aus einer anderen Datei lesen (Import). null, wenn die Datei keine WindowGrid.ini ist.</summary>
        public static Settings LoadFrom(string path)
        {
            try
            {
                // Datei von außen: einmal öffnen, höchstens 1 MB lesen (eine WindowGrid.ini hat nur wenige KB)
                // und genau diesen Text prüfen und einlesen
                string text = ReadLimited(path);
                if (text == null) return null;
                if (text.IndexOf("[Raster]", StringComparison.OrdinalIgnoreCase) < 0 ||
                    text.IndexOf("Spalten", StringComparison.OrdinalIgnoreCase) < 0) return null;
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
                string last;
                if (values.TryGetValue("LetzteAuswahl", out last)) s.LastSelection = ParseRect(last);
                s.Paused = GetBool(values, "Pausiert", s.Paused);
                s.FirstRun = GetBool(values, "ErsterStart", s.FirstRun);
                s.NavPinned = GetBool(values, "NavigationAngepinnt", s.NavPinned);
                string language;
                if (values.TryGetValue("Sprache", out language) || values.TryGetValue("Language", out language)) s.Language = Ui.ParseLanguage(language);
                s.UpdateCheck = GetBool(values, "UpdatesPruefen", s.UpdateCheck);
                s.AutoInstall = GetBool(values, "AutomatischAktualisieren", s.AutoInstall);
                string lastCheck;
                if (values.TryGetValue("LetzteUpdatePruefung", out lastCheck)) s.LastUpdateCheck = lastCheck.Trim();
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
                        if (Columns > 24 || Rows > 24) Gap = 0;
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
            string text = ToIni();
            string[] targets = _filePath != null && _filePath != DataPath ? new[] { DataPath, _filePath } : new[] { DataPath };
            Exception last = null;
            foreach (string t in targets)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    File.WriteAllText(t, text, new UTF8Encoding(false));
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
            File.WriteAllText(path, ToIni(), new UTF8Encoding(false));
        }

        /// <summary>Inhalt der WindowGrid.ini.</summary>
        public string ToIni()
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
            sb.AppendLine("[Allgemein]");
            sb.AppendLine("; Sprache der Oberfläche: Auto (nach Windows), DE, EN oder SK");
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
            sb.AppendLine("LetzteAuswahl=" + RectToIni(LastSelection));
            sb.AppendLine("ErsterStart=" + B(FirstRun));
            sb.AppendLine("NavigationAngepinnt=" + B(NavPinned));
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

        public QuickZone Clone() { return new QuickZone(Name, Left, Top, Right, Bottom); }

        public RectangleF Frac
        {
            get { return RectangleF.FromLTRB(Left, Top, Right, Bottom); }
        }

        public bool IsValid
        {
            get { return Right > Left && Bottom > Top; }
        }

        private static readonly TextId[] DefaultNames =
        {
            TextId.ZoneLeftHalf, TextId.ZoneRightHalf, TextId.ZoneMiddleThird,
            TextId.ZoneLeftThird, TextId.ZoneRightThird, TextId.ZoneLeftTwoThirds,
            TextId.ZoneRightTwoThirds, TextId.ZoneCenter, TextId.ZoneFullScreen
        };

        public string DisplayName(int index)
        {
            TextId id = DefaultNames[index];
            return Name == Ui.German(id) ? Ui.Get(id) : Name;
        }

        public static QuickZone[] Defaults()
        {
            return new QuickZone[]
            {
                new QuickZone(Ui.German(DefaultNames[0]), 0, 0, 50, 100),
                new QuickZone(Ui.German(DefaultNames[1]), 50, 0, 100, 100),
                new QuickZone(Ui.German(DefaultNames[2]), 33, 0, 67, 100),
                new QuickZone(Ui.German(DefaultNames[3]), 0, 0, 33, 100),
                new QuickZone(Ui.German(DefaultNames[4]), 67, 0, 100, 100),
                new QuickZone(Ui.German(DefaultNames[5]), 0, 0, 67, 100),
                new QuickZone(Ui.German(DefaultNames[6]), 33, 0, 100, 100),
                new QuickZone(Ui.German(DefaultNames[7]), 20, 10, 80, 90),
                new QuickZone(Ui.German(DefaultNames[8]), 0, 0, 100, 100)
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
}