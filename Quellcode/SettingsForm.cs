// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowGrid
{
    /// <summary>
    /// Einstellungsfenster mit Navigation links (globale Vorgabe, Vorlage Wake on LAN): Raster, Bedienung,
    /// Schnellzonen, Darstellung und Allgemein sind Seiten in einem Fenster. Änderungen werden über alle Seiten
    /// gesammelt und erst mit "Speichern" übernommen. Passt sich dem hellen/dunklen Windows-Design an.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly Settings _original;
        private readonly Settings _edit;
        private readonly float _sc;
        public event EventHandler Saved;

        /// <summary>"Beenden" in der Navigation: WindowGrid ganz beenden (das X schließt nur das Fenster).</summary>
        public event EventHandler ExitRequested;


        // Maße in logischen Einheiten (× Skalierung)
        private const int NavFull = 230, NavCompact = 68;      // Navigation aus- bzw. eingeklappt
        private const int ContentW = 768;                      // 28 Rand + 712 Inhalt + 28 Rand
        private const int HeaderH = 84, PageH = 532, FooterH = 64;

        private Stepper _cols, _rows, _gap;
        private GridPreview _preview;
        private ToggleSwitch _resizeOn, _moveOn, _centerOn, _zoneKeys;
        private bool _discard; // "Abbrechen"/Esc: ohne Rückfrage schließen
        private HotkeyBox _resizeKey, _moveKey, _centerKey;
        private Label _keyHint;
        private Slider _dim;
        private Label _dimValue;
        private ToggleSwitch _sysAccent, _showSize, _showMargins, _animate, _autostart, _askElevated, _updateCheck, _autoInstall;
        private Label _autoInstallLabel;
        private bool _autostartLoaded; // Stand von "Mit Windows starten" beim Laden (das Tray-Menü schaltet sofort um)
        private const int RowH = 56;   // Höhe einer Zeile mit Titel und Erklärung
        private ModernButton _language;
        private ContextMenuStrip _languageMenu;
        private ColorSwatch _swatch;
        private ModernButton _btnSave, _btnCancel;
        private int _footW; // Breite der Fußknöpfe (beide gleich, mindestens 120)
        // Statuszeile links neben den Knöpfen (ab 1.105 nach „Info- und Statuszeilen“): Erfolg verschwindet nach 5 s,
        // Hinweise, Warnungen und Fehler bleiben stehen
        private StatusLine _error;
        private Timer _statusTimer;
        private string _prevStatusText = "";     // Meldung vor einer Erfolgsmeldung, kommt nach 5 s zurück
        private StatusKind _prevStatusKind;
        private bool _saveOk;                    // letztes „Speichern“ ganz gelungen (für TrayContext)
        private PictureBox _logo;
        private UpdateBar _bar;
        private bool _barShown;
        private readonly EventHandler _onUpdateChanged;

        // Navigation und Seiten
        private Panel _content, _nav;
        private Panel[] _pages;
        private NavButton[] _navItems;
        private NavButton _navMenu, _navPin, _navMore, _navQuit;
        private bool _navOpen;       // ausgeklappt, obwohl nicht angepinnt (liegt dann über dem Inhalt)
        private int _page;
        private Timer _navTimer;
        private Timer _navHover;     // nicht angepinnt: nach 400 ms Verweilen ausklappen
        private ContextMenuStrip _moreMenu;
        private ModernToolTip _tips;
        private ZonesEditor _zones;
        private LayoutsEditor _layoutsEd;
        private MonitorsEditor _monitors;
        private ExcludeEditor _excluded;

        // Veränderbares Fenster (ab 1.104): zusätzliche Breite/Höhe über der Mindestgröße in Pixeln (ohne Hinweisleiste)
        private int _extraW, _extraH;
        private bool _layingOut;      // Größe wird gerade vom Programm gesetzt (OnResize nicht als Ziehen werten)
        private bool _placed;         // Größe und Bildschirm aus den Einstellungen angewendet (OnLoad)
        private Timer _windowSaveTimer; // speichert Größe und Bildschirm ca. 1 s nach dem Ziehen

        public SettingsForm(Settings settings, Icon icon)
        {
            _original = settings;
            _edit = settings.Clone();

            using (Graphics g = CreateGraphics()) _sc = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = L.T("WindowGrid – Einstellungen");
            Icon = icon;
            // Normaler Fensterrahmen wie in Monitor Dimmer / Fensterpositionen (Icon sitzt dann
            // mit gleichem Abstand in der Titelleiste); Größe wird in OnLoad festgesetzt.
            // Ab 1.104 veränderbar (Regel „Veränderbare Fenster“): Mindestgröße wie bisher, Maximieren erlaubt; Größe,
            // „maximiert“ und Bildschirm werden gemerkt (Regel „Fenstergröße und -position“), Platzierung in OnLoad.
            FormBorderStyle = FormBorderStyle.Sizable;
            SizeGripStyle = SizeGripStyle.Hide;
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
            KeyPreview = true;
            DoubleBuffered = true;
            _navOpen = _original.NavPinned;
            if (!Demo.Active) // der Screenshot-Modus ignoriert gespeicherte Werte
            {
                _extraW = S(Math.Max(0, _original.WindowExtraWidth));
                _extraH = S(Math.Max(0, _original.WindowExtraHeight));
            }
            _windowSaveTimer = new Timer();
            _windowSaveTimer.Interval = 1000;
            _windowSaveTimer.Tick += delegate { _windowSaveTimer.Stop(); SaveWindowState(); };

            BuildUi(icon);
            LoadValues();
            ApplyTheme();

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            // Hinweisleiste oben, wenn auf GitHub eine neuere Version liegt (wie in Fensterpositionen)
            _onUpdateChanged = delegate { if (!IsDisposed) ShowUpdateBar(Updater.Available != null); };
            Updater.AvailableChanged += _onUpdateChanged;
            ShowUpdateBar(!Demo.Active && Updater.Available != null);
        }

        private void ShowUpdateBar(bool show)
        {
            ReleaseInfo r = Updater.Available;
            show = show && r != null;
            if (show)
            {
                _bar.Text = L.F("Neue Version {0} verfügbar – installiert ist {1}.", AppInfo.ShortVersion(r.Version), AppInfo.DisplayVersion);
                _bar.NewVersion = AppInfo.ShortVersion(r.Version);
                _bar.Installed = AppInfo.DisplayVersion;
                _bar.Invalidate();
            }
            if (show == _barShown) return;
            _barShown = show;
            LayoutAll();
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        // ------------------------------------------------------------------ Aufbau

        private void BuildUi(Icon icon)
        {
            _tips = new ModernToolTip();

            // ---------- Kopfbereich (volle Breite) ----------
            _logo = new PictureBox();
            _logo.SizeMode = PictureBoxSizeMode.Zoom;
            _logo.Bounds = new Rectangle(S(24), S(20), S(44), S(44));
            try { _logo.Image = Theme.IconToBitmap(icon, S(48)); } catch { }
            Controls.Add(_logo);

            // Name ohne Innenabstand gezeichnet (wie gemessen) – so stimmt der Abstand zur Versions-Plakette genau.
            // Links um den früheren Innenabstand eingerückt, damit der Name an derselben Stelle steht wie bisher.
            Label title = new NoPaddingLabel();
            title.Text = "WindowGrid";
            title.AutoSize = true;
            title.Font = Theme.UiFont(22f * _sc, FontStyle.Bold);
            title.UseMnemonic = false;
            TextFormatFlags np = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            Size ts = TextRenderer.MeasureText(title.Text, title.Font, Size.Empty, np);
            int indent = (TextRenderer.MeasureText(title.Text, title.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width - ts.Width) / 2;
            title.Location = new Point(S(80) + indent, S(18));
            Controls.Add(title);

            Label subtitle = MakeLabel(L.T("Fenster beim Ziehen per Raster anordnen"), 13.5f, false, true);
            subtitle.Location = new Point(S(82), S(48));
            Controls.Add(subtitle);

            // Versionsnummer als Pille – Klick öffnet "Info über WindowGrid"
            VersionPill version = new VersionPill();
            version.Text = "Version " + AppInfo.ShownVersion;
            int vw;
            using (Font vf = Theme.UiFont(10.5f * _sc, FontStyle.Regular))
                vw = TextRenderer.MeasureText(version.Text, vf, Size.Empty, np).Width + S(16); // Innenabstand je 8
            // direkt rechts neben dem Programmnamen (globale Vorgabe, Referenz Wake on LAN HeaderPanel), senkrecht mittig.
            // Abstand ab dem letzten sichtbaren Pixel des Namens: 12 × Skalierung + 1 für den Rand des letzten Buchstabens.
            // Nicht ab der gemessenen Textbreite: Die kann (z. B. bei "Segoe UI Variable" Halbfett) größer sein als die
            // gezeichnete Schrift, der Abstand wirkt dann zu groß.
            int inkRight = NoPaddingLabel.InkRight(title);
            int textEnd = inkRight > 0 ? inkRight : ts.Width;
            version.Bounds = new Rectangle(title.Left + textEnd + S(13), title.Top + (ts.Height - S(21)) / 2, vw, S(21));
            version.Click += delegate { AboutDialog.ShowFor(this); };
            Controls.Add(version);

            // ---------- Inhaltsbereich rechts neben der Navigation ----------
            _content = new Panel();
            Controls.Add(_content);

            // Hinweisleiste "Neue Version verfügbar" (nur sichtbar, wenn es ein Update gibt)
            _bar = new UpdateBar(_sc);
            _bar.Bounds = new Rectangle(S(28), 0, S(712), S(52));
            _bar.Visible = false;
            _bar.Install.Click += delegate
            {
                Updater.InstallInteractive(this, this, delegate (bool busy)
                {
                    _bar.Install.Enabled = _bar.Page.Enabled = _bar.Later.Enabled = !busy;
                    if (busy) _bar.Text = L.F("Lade Version {0} …", AppInfo.ShortVersion(Updater.Available.Version));
                    else ShowUpdateBar(true);
                    _bar.Invalidate();
                });
            };
            _bar.Page.Click += delegate { Updater.OpenPage(); };
            _bar.Later.Click += delegate { ShowUpdateBar(false); };
            _content.Controls.Add(_bar);

            // Seiten: Raster, Bedienung, Schnellzonen, Darstellung, Ausnahmen, Allgemein
            _pages = new Panel[7];
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i] = new Panel();
                _pages[i].Visible = i == 0;
                _content.Controls.Add(_pages[i]);
            }
            int cardX = S(28), cardW = S(712);
            // Einheitliche Anordnung (globale Vorgabe): jede Einstellung eine Zeile mit Titel, grauer Erklärung und
            // Bedienelement rechts; Zeilen RowH hoch, die erste beginnt unter dem Kartentitel
            int r0 = S(48), rh = S(RowH);

            // ================= Seite 1: Raster =================
            Card grid = MakeCard(_pages[0], L.T("Raster"), new Rectangle(cardX, 0, cardW, r0 + 3 * rh + S(10)));
            _cols = MakeStepper(1, 100, null);
            _rows = MakeStepper(1, 100, null);
            _gap = MakeStepper(0, 64, "px");
            // Werte in der linken Hälfte, rechts daneben die Vorschau
            int half = cardW - S(348);
            AddRow(grid, L.T("Spalten"), L.T("Spalten im Raster"), _cols, r0, half);
            AddRow(grid, L.T("Zeilen"), L.T("Zeilen im Raster"), _rows, r0 + rh, half);
            AddRow(grid, L.T("Abstand"), L.T("Lücke zwischen Fenstern"), _gap, r0 + 2 * rh, half);
            _preview = new GridPreview();
            _preview.UiScale = _sc;
            _preview.Bounds = new Rectangle(S(366), r0 + S(8), S(328), grid.Height - r0 - S(26));
            grid.Controls.Add(_preview);

            Card monitors = MakeCard(_pages[0], L.T("Raster je Monitor"), new Rectangle(cardX, grid.Bottom + S(16), cardW, S(MonitorsEditor.CardHeight)));
            Label monitorsSub = MakeLabel(L.T("Sonst gelten Spalten und Zeilen von oben."), 12.5f, false, true);
            monitorsSub.Location = new Point(S(18), S(46));
            monitors.Controls.Add(monitorsSub);
            _monitors = new MonitorsEditor(monitors, _sc);
            _pages[0].AutoScroll = true; // erst ab fünf Monitoren nötig
            _pages[0].HandleCreated += delegate { ThemeScrollbars(); };

            // ================= Seite 2: Bedienung =================
            Card input = MakeCard(_pages[1], L.T("Bedienung"), new Rectangle(cardX, 0, cardW, S(300)));
            Label hint = MakeLabel(L.T("Beim Ziehen eines Fensters (linke Maustaste):"), 12.5f, false, true);
            hint.Location = new Point(S(18), S(44));
            input.Controls.Add(hint);
            int i0 = S(72);
            _resizeOn = MakeToggle();
            _moveOn = MakeToggle();
            _resizeKey = MakeHotkey();
            _moveKey = MakeHotkey();
            AddRow(input, L.T("Größe anpassen"), L.T("Beim Ziehen die Größe im Raster aufziehen"), _resizeOn, i0);
            PlaceHotkey(input, _resizeKey, _resizeOn);
            AddRow(input, L.T("Verschieben"), L.T("Beim Ziehen einrasten, die Größe bleibt"), _moveOn, i0 + rh);
            PlaceHotkey(input, _moveKey, _moveOn);
            _centerOn = MakeToggle();
            _centerKey = MakeHotkey();
            AddRow(input, L.T("Zentrieren"), L.T("Bei sichtbarem Raster mittig ausrichten"), _centerOn, i0 + 2 * rh);
            PlaceHotkey(input, _centerKey, _centerOn);
            _zoneKeys = MakeToggle();
            Label zoneKeysLabel = AddRow(input, L.T("Schnellzonen mit Strg+Win+Alt+1–9"), L.T("Aktives Fenster ohne Maus auf eine Zone setzen"), _zoneKeys, i0 + 3 * rh);
            _tips.SetToolTip(zoneKeysLabel,
                L.T("Setzt das gerade aktive Fenster ohne Maus auf die Schnellzone 1–9,\nauf dem Monitor, auf dem es liegt."));
            // ab 1.101: Rückfrage „mit Administratorrechten neu starten“ abschaltbar (kommt nur noch beim Aufruf des Rasters)
            _askElevated = MakeToggle();
            AddRow(input, L.T("Neustart mit Administratorrechten anbieten"), L.T("Fragen, wenn das Raster bei einem Admin-Fenster aufgerufen wird"), _askElevated, i0 + 4 * rh);
            _keyHint = MakeLabel(KeyHintText, 12.5f, false, true);
            _keyHint.Location = new Point(S(18), i0 + 5 * rh + S(6));
            input.Controls.Add(_keyHint);
            input.Height = _keyHint.Bottom + S(18);

            // ================= Seite 4: Schnellzonen =================
            Label zonesSub = MakeLabel(
                L.T("Bei sichtbarem Raster Ziffer 1–9 drücken, um das Fenster auf die Zone zu setzen.\nUmschalt+Ziffer speichert die aktuelle Auswahl als Zone. Werte in Prozent des Bildschirms."), 12.5f, false, true);
            zonesSub.MaximumSize = new Size(S(554), 0);
            zonesSub.Location = new Point(S(30), 0);
            _pages[3].Controls.Add(zonesSub);
            ModernButton zoneDefaults = new ModernButton();
            zoneDefaults.Kind = ButtonKind.Row;
            zoneDefaults.Glyph = "\uE7A7"; // Standard (Rückgängig)
            zoneDefaults.Text = L.T("Standardzonen");
            int zdW = zoneDefaults.PreferredWidth(_sc);
            zoneDefaults.Bounds = new Rectangle(cardX + cardW - zdW, S(2), zdW, S(32));
            _pages[3].Controls.Add(zoneDefaults);
            Card zonesCard = MakeCard(_pages[3], null, new Rectangle(cardX, S(56), cardW, S(ZonesEditor.CardHeight)));
            _zones = new ZonesEditor(zonesCard, _sc);
            _zones.Tips = _tips;
            zoneDefaults.Click += delegate
            {
                _edit.Zones = QuickZone.Defaults();
                _edit.LinkMatchingZones(); // passende Layout-Zonen (z. B. Hälften, Drittel) gleich wieder verknüpfen
                _edit.ApplyLayoutLinks();
                _zones.Load(_edit.Zones, _edit.Layouts);
            };

            // ================= Seite 3: Layouts (ab 1.101, Idee von Vaso73), in der Navigation vor den Schnellzonen =================
            _layoutsEd = new LayoutsEditor(_pages[2], _edit, _sc, _tips, cardX, cardW);

            // ================= Seite 5: Darstellung =================
            Card look = MakeCard(_pages[4], L.T("Darstellung"), new Rectangle(cardX, 0, cardW, r0 + 6 * rh + S(10)));
            _dim = new Slider();
            _dim.Minimum = 0;
            _dim.Maximum = 80;
            _dim.Size = new Size(S(150), S(24));
            _dimValue = MakeLabel("35 %", 13f, false, true);
            _dimValue.AutoSize = false;
            _dimValue.TextAlign = ContentAlignment.MiddleRight;
            _dimValue.Size = new Size(S(44), S(24));
            AddRow(look, L.T("Abdunkelung"), L.T("Wie stark der Bildschirm hinter dem Raster dunkler wird"), _dim, r0, S(52));
            _dimValue.Location = new Point(cardW - S(18) - _dimValue.Width, r0 + (rh - _dimValue.Height) / 2);
            look.Controls.Add(_dimValue);

            _sysAccent = MakeToggle();
            AddRow(look, L.T("Windows-Akzentfarbe"), L.T("Auswahl in der Akzentfarbe von Windows"), _sysAccent, r0 + rh);
            _swatch = new ColorSwatch();
            _swatch.Size = new Size(S(112), S(28));
            AddRow(look, L.T("Eigene Farbe"), L.T("Gilt, wenn die Windows-Akzentfarbe aus ist"), _swatch, r0 + 2 * rh);
            _showSize = MakeToggle();
            AddRow(look, L.T("Größe anzeigen"), L.T("Größe in Pixeln und Feldern in der Mitte"), _showSize, r0 + 3 * rh);
            _showMargins = MakeToggle();
            AddRow(look, L.T("Freie Felder zum Rand anzeigen"), L.T("Gestrichelte Maßlinien zum Bildschirmrand"), _showMargins, r0 + 4 * rh);
            _animate = MakeToggle();
            AddRow(look, L.T("Einblenden animieren"), L.T("Raster weich einblenden"), _animate, r0 + 5 * rh);

            // ================= Seite 6: Ausnahmen (Fachkarte) =================
            Card exclude = MakeCard(_pages[5], L.T("Ausnahmen"), new Rectangle(cardX, 0, cardW, S(280)));
            _excluded = new ExcludeEditor(exclude, _sc);
            exclude.Height = S(_excluded.CardHeight);
            _pages[5].AutoScroll = true; // viele laufende Programme
            _pages[5].HandleCreated += delegate { ThemeScrollbars(); };

            // ================= Seite 7: Allgemein =================
            // feste Reihenfolge der Karten (globale Vorgabe): Allgemein, Start und Hintergrund, Updates
            Card general = MakeCard(_pages[6], L.T("Allgemein"), new Rectangle(cardX, 0, cardW, r0 + 2 * rh + S(10)));
            _language = new ModernButton
            {
                Kind = ButtonKind.Row,
                HasDropDown = true,
                AccessibleRole = AccessibleRole.ButtonDropDown,
                Size = new Size(S(172), S(32))
            };
            _language.Click += delegate { ShowLanguageMenu(); };
            AddRow(general, L.T("Sprache"), L.T("Sprache der Oberfläche und der Anleitung"), _language, r0);
            ModernButton snapButton = new ModernButton();
            snapButton.Kind = ButtonKind.Row;
            snapButton.Glyph = "\uE772"; // Programm öffnen
            snapButton.Text = L.T("Öffnen …");
            snapButton.Size = new Size(snapButton.PreferredWidth(_sc), S(32));
            Label snapLabel = AddRow(general, L.T("Windows-Andocklayouts"), L.T("Windows-Leiste am oberen Rand ausschalten"), snapButton, r0 + rh);
            snapButton.Click += delegate { SnapBar.OpenWindowsSettings(); };
            _tips.SetToolTip(snapLabel,
                L.T("Öffnet Einstellungen → System → Multitasking. Dort den Haken bei\n„Andocklayouts anzeigen, wenn ich ein Fenster an den oberen Bildschirmrand ziehe“\nentfernen, damit sich die Windows-Leiste nicht mit dem Raster überlagert."));
            _tips.SetToolTip(snapButton, L.T("Windows-Einstellung für die Andocklayouts öffnen"));

            // kein Autostart mit Administratorrechten (globale Vorgabe)
            Card startup = MakeCard(_pages[6], L.T("Start und Hintergrund"), new Rectangle(cardX, general.Bottom + S(16), cardW, r0 + rh + S(10)));
            _autostart = MakeToggle();
            AddRow(startup, L.T("Mit Windows starten"), L.T("Startet beim Anmelden im Infobereich"), _autostart, r0);

            // "Automatisch prüfen" und "Automatisch aktualisieren" (nicht mehr im Info-Fenster, globale Vorgabe)
            Card updates = MakeCard(_pages[6], L.T("Updates"), new Rectangle(cardX, startup.Bottom + S(16), cardW, r0 + 2 * rh + S(10)));
            _updateCheck = MakeToggle();
            AddRow(updates, L.T("Automatisch prüfen"), L.T("Kurz nach dem Start und alle 6 Stunden auf GitHub nachsehen"), _updateCheck, r0);
            _autoInstall = MakeToggle();
            Label autoInstallLabel = AddRow(updates, L.T("Automatisch aktualisieren"), L.T("Ohne Rückfrage installieren, sobald WindowGrid frei ist"), _autoInstall, r0 + rh);
            _tips.SetToolTip(autoInstallLabel, L.T("Eine neue Version ohne Rückfrage installieren, sobald WindowGrid nicht beschäftigt ist. WindowGrid startet danach von selbst neu (im Infobereich, wenn das Fenster vorher zu war)."));
            _tips.SetToolTip(_autoInstall, L.T("Eine neue Version ohne Rückfrage installieren, sobald WindowGrid nicht beschäftigt ist. WindowGrid startet danach von selbst neu (im Infobereich, wenn das Fenster vorher zu war)."));
            // "Automatisch aktualisieren" nur bedienbar, wenn "Automatisch prüfen" an ist
            _autoInstallLabel = autoInstallLabel;
            _updateCheck.CheckedChanged += delegate { SyncAutoInstall(); };
            _autoInstall.CheckedChanged += delegate { if (_autoInstall.Checked) _autoInstallTurnedOn = true; };

            // Karte „Fenster“ (Regel „Fenstergröße und -position“): Größe des Einstellungsfensters zurücksetzen
            Card window = MakeCard(_pages[6], L.T("Fenster"), new Rectangle(cardX, updates.Bottom + S(16), cardW, r0 + rh + S(10)));
            ModernButton defaultSize = new ModernButton();
            defaultSize.Kind = ButtonKind.Row;
            defaultSize.Glyph = "\uE7A7"; // Wiederherstellen und Standard
            defaultSize.Text = L.T("Wiederherstellen");
            defaultSize.Size = new Size(defaultSize.PreferredWidth(_sc), S(32));
            AddRow(window, L.T("Standardgröße wiederherstellen"), L.T("Fenster wieder in der ursprünglichen Größe anzeigen"), defaultSize, r0);
            defaultSize.Click += delegate { RestoreDefaultSize(); };
            // feste Reihenfolge der Karten (Einheitliche Anordnung): Allgemein, Start und Hintergrund, Fenster, Updates
            window.Top = startup.Bottom + S(16);
            updates.Top = window.Bottom + S(16);
            _pages[6].AutoScroll = true; // mit vier Karten höher als die Seite in Mindestgröße
            _pages[6].HandleCreated += delegate { ThemeScrollbars(); };

            // ---------- Schaltflächen unter den Seiten (gelten für alle Seiten zusammen) ----------
            // "Abbrechen" links, "Speichern" (primär) ganz rechts, 10 Abstand; links davon die Statuszeile
            // Knopfgröße und Aussehen (ab 1.107): beide 120 × 36 (bei längerem Text gleich breit), „Speichern“ mit Diskette
            _btnCancel = MakeButton(L.T("Abbrechen"), false, new Rectangle(0, 0, S(120), S(36)));
            _btnSave = MakeButton(L.T("Speichern"), true, new Rectangle(0, 0, S(120), S(36)));
            _btnSave.Glyph = "\uE74E";
            _footW = ModernButton.SameWidth(_sc, _btnCancel, _btnSave);
            _content.Controls.Add(_btnCancel);
            _content.Controls.Add(_btnSave);
            _error = new StatusLine(_sc);
            _content.Controls.Add(_error);
            _btnCancel.Click += delegate { _discard = true; Close(); };
            _btnSave.Click += delegate { Save(); };

            // ---------- Navigation links ----------
            _nav = new Panel();
            _nav.Paint += delegate (object s, PaintEventArgs e)
            {
                // ausgeklappt über dem Inhalt: feine Trennlinie rechts
                if (_navOpen && !_original.NavPinned)
                    using (Pen pen = new Pen(Theme.Current.CardBorder)) e.Graphics.DrawLine(pen, _nav.Width - 1, 0, _nav.Width - 1, _nav.Height);
            };
            _navMenu = AddNav("", '', delegate
            {
                if (_original.NavPinned) SetNavPinned(false);
                else { _navOpen = !_navOpen; LayoutAll(); }
            });
            _tips.SetToolTip(_navMenu, L.T("Navigation aus- bzw. einklappen"));
            _navPin = AddNav("", '', delegate { SetNavPinned(!_original.NavPinned); });
            _navPin.IconOnly = true;
            string[] names = { L.T("Raster"), L.T("Bedienung"), L.T("Layouts"), L.T("Schnellzonen"), L.T("Darstellung"), L.T("Ausnahmen"), L.T("Allgemein") };
            char[] glyphs = { '', MenuHelper.Keyboard, '\uECA5', '', '', '\uE733', '' };
            _navItems = new NavButton[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _navItems[i] = AddNav(names[i], glyphs[i], delegate { SelectPage(index); CloseNav(); });
            }
            _navItems[0].Selected = true;
            // unten: Extras (Zahnrad, öffnet ein Menü rechts über dem Knopf), darunter Beenden
            _navMore = AddNav(L.T("Extras"), MenuHelper.Wrench, ShowMoreMenu);
            _navQuit = AddNav(L.T("Beenden"), MenuHelper.Power, QuitProgram);
            _tips.SetToolTip(_navQuit, L.T("WindowGrid ganz beenden (das X schließt nur dieses Fenster)"));
            Controls.Add(_nav); // liegt ausgeklappt über dem Inhalt

            // ---------- Fußzeile (einheitlich in allen Projekten) ----------
            SignatureFooter footer = new SignatureFooter(_sc);
            footer.Dock = DockStyle.Bottom;   // volle Breite, unterhalb des Fensterinhalts
            footer.Height = S(FooterH);
            Controls.Add(footer);

            // ausgeklappt, nicht angepinnt: wieder einklappen, sobald die Maus die Navigation verlässt
            _navTimer = new Timer();
            _navTimer.Interval = 250;
            _navTimer.Tick += delegate
            {
                if (!_navOpen || _original.NavPinned || !Visible) return;
                if (_moreMenu != null && _moreMenu.Visible) return;
                if (!_nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position)) { _navOpen = false; LayoutAll(); }
            };
            _navTimer.Start();

            // nicht angepinnt: Verweilt die Maus ca. 400 ms auf der eingeklappten Navigation, klappt sie aus (wie ☰, über
            // dem Inhalt); kurzes Überfahren löst nichts aus. Einklappen übernimmt _navTimer. Referenz: Dock Pilot, Wake on LAN.
            _navHover = new Timer();
            _navHover.Interval = 400;
            _navHover.Tick += delegate
            {
                _navHover.Stop();
                if (_original.NavPinned || _navOpen || !Visible || !OverNav()) return;
                _navOpen = true;
                LayoutAll();
            };
            HookNavHover(_nav);

            LayoutAll();

            // Live-Vorschau
            EventHandler preview = delegate { UpdatePreview(); };
            _cols.ValueChanged += preview;
            _rows.ValueChanged += preview;
            _gap.ValueChanged += preview;
            _dim.ValueChanged += delegate { _dimValue.Text = _dim.Value + " %"; UpdatePreview(); };
            _sysAccent.CheckedChanged += delegate { _swatch.Enabled = !_sysAccent.Checked; UpdatePreview(); };
            _swatch.ColorChanged += preview;
            _resizeOn.CheckedChanged += delegate { _resizeKey.Enabled = _resizeOn.Checked; };
            _moveOn.CheckedChanged += delegate { _moveKey.Enabled = _moveOn.Checked; };
            _resizeKey.KeyChanged += delegate { CheckKeyConflict(); };
            _moveKey.KeyChanged += delegate { CheckKeyConflict(); };
            _centerOn.CheckedChanged += delegate { _centerKey.Enabled = _centerOn.Checked; };
            _centerKey.KeyChanged += delegate { CheckKeyConflict(); };
        }

        // ------------------------------------------------------------------ Navigation und Seiten

        private NavButton AddNav(string text, char glyph, MethodInvoker click)
        {
            NavButton b = new NavButton(text, glyph, _sc);
            b.Click += delegate { click(); };
            _nav.Controls.Add(b);
            return b;
        }

        private bool OverNav() { return _nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position); }

        private void HookNavHover(Control c)
        {
            c.MouseEnter += delegate { if (!_original.NavPinned && !_navOpen && !_navHover.Enabled) _navHover.Start(); };
            c.MouseLeave += delegate { if (!OverNav()) _navHover.Stop(); }; // Wechsel zwischen den Einträgen zählt nicht als Verlassen
            foreach (Control child in c.Controls) HookNavHover(child);
        }

        internal int CurrentPage { get { return _page; } }

        /// <summary>Seite anzeigen: 0 Raster, 1 Bedienung, 2 Layouts, 3 Schnellzonen, 4 Darstellung, 5 Ausnahmen, 6 Allgemein.</summary>
        public void SelectPage(int index)
        {
            if (index < 0 || index >= _pages.Length) return;
            // Schnellzonen und Layouts hängen zusammen (Verknüpfungen): beim Wechsel abgleichen
            if (_page == 3 && index != 3) _zones.Read(_edit.Zones);
            if (index == 3 && _page != 3) { _edit.ApplyLayoutLinks(); _zones.Load(_edit.Zones, _edit.Layouts); }
            if (index == 2) _layoutsEd.Refresh();
            _page = index;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = i == index;
                _navItems[i].Selected = i == index;
            }
        }

        /// <summary>Ausgeklappte (nicht angepinnte) Navigation nach einer Auswahl wieder einklappen.</summary>
        private void CloseNav()
        {
            if (!_original.NavPinned && _navOpen) { _navOpen = false; LayoutAll(); }
        }

        private void SetNavPinned(bool pinned)
        {
            _original.NavPinned = pinned;
            _edit.NavPinned = pinned;
            if (!Demo.Active) { try { _original.Save(); } catch { } } // gilt sofort, unabhängig von "Speichern"
            _navOpen = pinned;
            LayoutAll();
        }

        /// <summary>Kleinste Größe des Inhalts (wie bis 1.103 fest): hängt von der angepinnten Navigation und der Hinweisleiste ab.</summary>
        private Size MinClient()
        {
            int navW = S(_original.NavPinned ? NavFull : NavCompact);
            int barH = _barShown ? S(64) : 0;
            int contentH = barH + S(4) + S(PageH) + S(18) + S(36) + S(18);
            return new Size(navW + S(ContentW), S(HeaderH) + contentH + S(FooterH));
        }

        /// <summary>Alles anordnen: Navigation (angepinnt schiebt sie den Inhalt), Hinweisleiste, Seiten, Knöpfe, Fenstergröße.
        /// Zusätzlicher Platz (größer gezogen oder maximiert): die Seiten werden höher (Listen zeigen mehr Einträge), die
        /// Karten behalten ihre Breite und stehen mittig.</summary>
        private void LayoutAll()
        {
            if (_nav == null || _content == null) return;
            bool pinned = _original.NavPinned;
            bool open = pinned || _navOpen;
            bool maximized = WindowState == FormWindowState.Maximized;
            Size min = MinClient();
            int ew = _extraW, eh = _extraH;
            if (maximized)
            {
                ew = Math.Max(0, ClientSize.Width - min.Width);
                eh = Math.Max(0, ClientSize.Height - min.Height);
            }
            int navW = S(pinned ? NavFull : NavCompact);
            int barH = _barShown ? S(64) : 0;
            int pagesTop = barH + S(4);
            int pageH = S(PageH) + eh;
            int by = pagesTop + pageH + S(18);
            int contentH = by + S(36) + S(18);
            int contentW = S(ContentW) + ew;
            int ox = ew / 2; // Spalte mit den Karten (ContentW) mittig im Inhaltsbereich

            _content.Bounds = new Rectangle(navW, S(HeaderH), contentW, contentH);
            _bar.Visible = _barShown;
            _bar.Location = new Point(ox + S(28), 0);
            foreach (Panel page in _pages) page.Bounds = new Rectangle(ox, pagesTop, S(ContentW), pageH);
            int right = ox + S(ContentW) - S(28);
            _btnSave.Bounds = new Rectangle(right - _footW, by, _footW, S(36));
            _btnCancel.Bounds = new Rectangle(right - _footW - S(10) - _footW, by, _footW, S(36));
            _error.Bounds = new Rectangle(ox + S(28), by, _btnCancel.Left - S(12) - ox - S(28), S(36));

            if (!maximized) SetClient(new Size(min.Width + ew, min.Height + eh), min);

            _nav.Bounds = new Rectangle(0, S(HeaderH), S(open ? NavFull : NavCompact), contentH);
            _nav.BringToFront();
            _navPin.Visible = open;
            _navPin.Glyph = pinned ? '' : '';
            _tips.SetToolTip(_navPin, pinned ? L.T("Navigation lösen (einklappbar)") : L.T("Navigation anpinnen"));
            LayoutNav();
            _nav.Invalidate(true);
        }

        private void LayoutNav()
        {
            int x = S(10), w = _nav.Width - S(20), h = S(40);
            int y = S(4);
            _navMenu.SetBounds(x, y, S(48), h);
            _navPin.SetBounds(_nav.Width - S(10) - S(36), y + (h - S(36)) / 2, S(36), S(36));
            y += h + S(10);
            foreach (NavButton b in _navItems)
            {
                b.SetBounds(x, y, w, h);
                y += h + S(4);
            }
            int bottom = _nav.Height - S(14);
            _navQuit.SetBounds(x, bottom - h, w, h);
            bottom -= h + S(4);
            _navMore.SetBounds(x, bottom - h, w, h);
        }

        /// <summary>Fenstergröße setzen (Navigation, Hinweisleiste, Wiederherstellen) und die Mindestgröße anpassen; das Fenster
        /// bleibt auf dem Bildschirm.</summary>
        private void SetClient(Size size, Size min)
        {
            _layingOut = true;
            try
            {
                MinimumSize = Size.Empty;
                if (ClientSize != size) ClientSize = size;
                MinimumSize = new Size(Width - ClientSize.Width + min.Width, Height - ClientSize.Height + min.Height);
            }
            finally { _layingOut = false; }
            if (IsHandleCreated)
            {
                Rectangle work = Screen.FromControl(this).WorkingArea;
                if (Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
                if (Right > work.Right) Left = Math.Max(work.Left, work.Right - Width);
            }
        }

        /// <summary>Wert der Einstellung („Auto“ oder Code) als Text im Auswahlmenü.</summary>
        private static string LanguageLabel(string setting)
        {
            return setting == L.AutoSetting
                ? L.F("Automatisch ({0})", L.AutoLanguage.Name)
                : L.Resolve(setting).Name;
        }

        private void UpdateLanguageButton()
        {
            _language.Text = LanguageLabel(_edit.Language);
            _language.AccessibleName = L.T("Sprache") + ": " + _language.Text;
        }

        private void ShowLanguageMenu()
        {
            if (_languageMenu != null) _languageMenu.Dispose();
            MenuTheme theme = MenuTheme.Current(Theme.IsDark);
            float radius = 8f * _sc;
            ContextMenuStrip menu = CreateSettingsMenu(theme, radius);
            menu.MinimumSize = new Size(_language.Width, 0);
            menu.Opened += delegate { MenuHelper.RoundCorners(menu, radius); };
            _languageMenu = menu;

            GlyphMenuItem current = null;
            // „Automatisch“ oben, darunter die vorhandenen Sprachen in fester Reihenfolge mit eigenen Namen
            List<string> options = new List<string> { L.AutoSetting };
            foreach (L.Language l in L.Languages) options.Add(l.Code);
            foreach (string option in options)
            {
                string selection = option;
                GlyphMenuItem item = MoreItem(menu, theme, LanguageLabel(selection), '\0', delegate
                {
                    _edit.Language = selection;
                    UpdateLanguageButton();
                });
                item.Checked = selection == _edit.Language;
                if (item.Checked) current = item;
                menu.Items.Add(item);
            }
            menu.Items.Add(new MenuSpacer((int)(4 * _sc))); // Menü ohne Kopf: 4 × Skalierung (Vorgabe vom 10.12.2026)
            _language.Focus();
            MenuHelper.ShowOnScreen(menu, _language, new Point(_language.Width, _language.Height + S(4)), ToolStripDropDownDirection.BelowLeft);
            if (current != null) current.Select();
        }

        private ContextMenuStrip CreateSettingsMenu(MenuTheme theme, float borderRadius = 0)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new ModernRenderer(theme, _sc, borderRadius);
            var font = new Font("Segoe UI", 9.5f);
            m.Font = font;
            m.Disposed += delegate { font.Dispose(); };
            m.ShowCheckMargin = false;
            m.ShowItemToolTips = false;
            // Ab Windows 11 zeichnet das System selbst einen Schatten – den alten WinForms-Schatten abschalten
            if (Environment.OSVersion.Version.Build >= 22000) m.DropShadowEnabled = false;
            m.ShowImageMargin = true;
            m.ImageScalingSize = new Size((int)(36 * _sc), (int)(16 * _sc));
            m.Padding = new Padding(0, (int)(4 * _sc), 0, (int)(4 * _sc));
            return m;
        }

        /// <summary>"Extras": Menü rechts über dem Knopf (Info, Anleitung, Protokoll, Export/Import, Standardwerte).</summary>
        private void ShowMoreMenu()
        {
            if (_moreMenu != null) { _moreMenu.Dispose(); _moreMenu = null; }
            MenuTheme theme = MenuTheme.Current();
            ContextMenuStrip m = CreateSettingsMenu(theme);
            m.Items.Add(MoreItem(m, theme, L.T("Info über WindowGrid"), MenuHelper.Info, delegate { AboutDialog.ShowFor(this); }));
            m.Items.Add(MoreItem(m, theme, L.T("Anleitung öffnen"), MenuHelper.Document, delegate { OpenFile(AppInfo.ManualPath, L.T("Die Anleitung wurde nicht gefunden.")); }));
            m.Items.Add(MoreItem(m, theme, L.T("Fehlerprotokoll öffnen"), MenuHelper.Log, delegate { OpenFile(Log.FilePath, L.T("Es gibt noch kein Fehlerprotokoll.")); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MoreItem(m, theme, L.T("Einstellungen exportieren …"), '', ExportSettings));
            m.Items.Add(MoreItem(m, theme, L.T("Einstellungen importieren …"), MenuHelper.Download, ImportSettings));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MoreItem(m, theme, L.T("Standardwerte"), MenuHelper.Refresh, ResetDefaults));
            m.Items.Add(new MenuSpacer((int)(4 * _sc))); // Menü ohne Kopf: 4 × Skalierung (Vorgabe vom 10.12.2026)

            _moreMenu = m;
            _navMore.Selected = true; // ausgewählt, solange das Menü offen ist
            m.Closed += delegate
            {
                if (!_navMore.IsDisposed) _navMore.Selected = false;
                CloseNav();
            };
            MenuHelper.ShowOnScreen(m, _navMore, new Point(_navMore.Width + S(4), _navMore.Height), ToolStripDropDownDirection.AboveRight);
        }

        private GlyphMenuItem MoreItem(ContextMenuStrip menu, MenuTheme theme, string text, char glyph, MethodInvoker action)
        {
            GlyphMenuItem item = new GlyphMenuItem(text);
            int pad = (int)(5 * _sc);
            int iconW = (int)(36 * _sc);
            item.Padding = new Padding(0, pad, (int)(8 * _sc), pad);
            item.FixedHeight = TextRenderer.MeasureText("Ag", menu.Font).Height + (int)(8 * _sc);
            if (glyph != '\0') item.Glyph = MenuHelper.Glyph(glyph, theme.Text, (int)(16 * _sc));
            // Unsichtbarer Platzhalter: reserviert die volle Breite der Symbolspalte
            item.Image = MenuHelper.Blank(iconW, (int)(16 * _sc));
            item.ImageScaling = ToolStripItemImageScaling.None;
            item.Click += delegate { action(); };
            return item;
        }

        private void OpenFile(string path, string missing)
        {
            try
            {
                if (!File.Exists(path)) { SetStatus(missing, StatusKind.Error); return; }
                Updater.OpenNormal(path); // auch als Administrator nur mit normalen Rechten
            }
            catch (Exception ex) { SetStatus(ex.Message, StatusKind.Error); }
        }

        /// <summary>Alle Seiten auf die Standardwerte setzen; gilt erst nach "Speichern".</summary>
        private void ResetDefaults()
        {
            Settings d = new Settings { Language = _edit.Language };
            _edit.CopyFrom(d);
            SyncRuntimeFields();
            LoadValues(false);
            SetStatus(L.T("Standardwerte geladen – mit „Speichern“ übernehmen"), StatusKind.Info);
        }

        /// <summary>"Beenden": WindowGrid ganz beenden, bei ungespeicherten Änderungen vorher nachfragen.</summary>
        private void QuitProgram()
        {
            if (Demo.Active) return;
            if (HasChanges())
            {
                DialogResult r = MessageBox.Show(this,
                    L.T("Die Änderungen sind noch nicht gespeichert.\n\nWindowGrid trotzdem beenden?"),
                    "WindowGrid", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
            }
            _discard = true;
            if (ExitRequested != null) ExitRequested(this, EventArgs.Empty);
        }

        private Card MakeCard(Control parent, string title, Rectangle bounds)
        {
            Card c = new Card();
            c.Title = title;
            c.UiScale = _sc;
            c.Bounds = bounds;
            parent.Controls.Add(c);
            return c;
        }

        private Label MakeLabel(string text, float size, bool bold, bool sub)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = Theme.UiFont(size * _sc, bold ? FontStyle.Bold : FontStyle.Regular);
            l.Tag = sub ? "sub" : null;
            l.UseMnemonic = false;
            return l;
        }

        private Stepper MakeStepper(int min, int max, string suffix)
        {
            Stepper s = new Stepper();
            s.Minimum = min;
            s.Maximum = max;
            s.Suffix = suffix;
            s.Size = new Size(S(132), S(32));
            return s;
        }

        private ToggleSwitch MakeToggle()
        {
            ToggleSwitch t = new ToggleSwitch();
            t.Size = new Size(S(44), S(22));
            return t;
        }

        private HotkeyBox MakeHotkey()
        {
            HotkeyBox h = new HotkeyBox();
            h.Size = new Size(S(112), S(30));
            return h;
        }

        /// <summary>Tastenfeld links neben den Schalter derselben Zeile setzen.</summary>
        private void PlaceHotkey(Card card, HotkeyBox box, Control toggle)
        {
            box.Location = new Point(toggle.Left - S(16) - box.Width, toggle.Top + (toggle.Height - box.Height) / 2);
            card.Controls.Add(box);
            // Erklärung der Zeile endet vor dem Tastenfeld
            if (_lastInfo != null && _lastInfo.Parent == card) _lastInfo.Width = Math.Max(S(40), box.Left - S(16) - _lastInfo.Left);
        }

        private static string KeyHintText { get { return L.T("Im Raster: Pfeile verschieben, Umschalt+Pfeile ändern die Größe, Größe-Taste doppelt = letzte Auswahl, Esc blendet aus."); } }

        private void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = L.T("Einstellungen exportieren");
                d.Filter = L.T("WindowGrid-Einstellungen (*.ini)|*.ini|Alle Dateien (*.*)|*.*");
                d.FileName = "WindowGrid.ini";
                d.OverwritePrompt = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    // was im Fenster steht (auch noch nicht Gespeichertes)
                    ReadValues();
                    SyncRuntimeFields();
                    _edit.SaveTo(d.FileName);
                    SetStatus(L.T("Exportiert"), StatusKind.Success);
                }
                catch (Exception ex)
                {
                    Log.Write("Export", ex);
                    SetStatus(L.T("Export fehlgeschlagen: ") + ex.Message, StatusKind.Error);
                }
            }
        }

        private void ImportSettings()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = L.T("Einstellungen importieren");
                d.Filter = L.T("WindowGrid-Einstellungen (*.ini)|*.ini|Alle Dateien (*.*)|*.*");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Settings loaded = Settings.LoadFrom(d.FileName);
                if (loaded == null)
                {
                    SetStatus(L.T("Die Datei enthält keine WindowGrid-Einstellungen."), StatusKind.Error);
                    return;
                }
                // Update-Schalter sind PC-bezogen und bleiben lokal (globale Vorgabe)
                bool check = _updateCheck.Checked, install = _autoInstall.Checked;
                _edit.CopyFrom(loaded);
                SyncRuntimeFields();
                _edit.UpdateCheck = check;
                _edit.AutoInstall = install;
                LoadValues(false);
                SetStatus(L.T("Importiert – mit „Speichern“ übernehmen"), StatusKind.Info);
            }
        }

        /// <summary>Werte, die nicht in diesem Fenster eingestellt werden, vom laufenden Programm übernehmen.</summary>
        private void SyncRuntimeFields()
        {
            _edit.LastSelection = _original.LastSelection;
            _edit.SnapBarOriginal = _original.SnapBarOriginal;
            _edit.LastUpdateCheck = _original.LastUpdateCheck;
            _edit.UpdateDeclined = _original.UpdateDeclined;
            _edit.KeepOldTask = _original.KeepOldTask; // Rückfrage zur alten Aufgabe beim Start
            _edit.Paused = _original.Paused;           // wird im Tray-Menü eingestellt
            _edit.FirstRun = _original.FirstRun;
            _edit.NavPinned = _original.NavPinned;     // Stecknadel der Navigation, gilt sofort
            _edit.CopyWindowFrom(_original);           // Fenstergröße, nur lokal und sofort gespeichert
        }

        /// <summary>Steht im Fenster etwas anderes als gespeichert ist?</summary>
        internal bool HasChanges()
        {
            try
            {
                ReadValues();
                SyncRuntimeFields();
                if (_edit.ToIni(false) != _original.ToIni(false)) return true; // ohne Fenstergröße (zählt nicht als Änderung)
                return _autostart.Checked != _autostartLoaded;
            }
            catch { return false; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Schließen über das X mit ungespeicherten Änderungen: nachfragen ("Abbrechen" und Esc verwerfen ohne Rückfrage)
            if (e.CloseReason == CloseReason.UserClosing && !_discard && !Demo.Active && HasChanges())
            {
                DialogResult r = MessageBox.Show(this,
                    L.T("Die Änderungen sind noch nicht gespeichert.\n\nÄnderungen verwerfen?"),
                    "WindowGrid", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        private void CheckKeyConflict()
        {
            bool same = _resizeKey.Key == _moveKey.Key || _resizeKey.Key == _centerKey.Key || _moveKey.Key == _centerKey.Key;
            _keyHint.Text = same
                ? L.T("Zwei Funktionen haben dieselbe Taste – bitte unterschiedliche Tasten wählen.")
                : KeyHintText;
            _keyHint.MaximumSize = new Size(S(676), 0);
        }

        private ModernButton MakeButton(string text, bool primary, Rectangle bounds)
        {
            ModernButton b = new ModernButton();
            b.Text = text;
            b.Primary = primary;
            b.Bounds = bounds;
            Controls.Add(b);
            return b;
        }

        /// <summary>Zeile mit Beschriftung links und Steuerelement rechtsbündig.</summary>
        /// <summary>
        /// Zeile nach der einheitlichen Anordnung (globale Vorgabe): Titel, darunter grau die Erklärung, rechts das
        /// Bedienelement, senkrecht mittig in der Zeile (RowH hoch). Zu lange Erklärungen enden mit "…", ganzer Text im Tooltip.
        /// </summary>
        private Label AddRow(Card card, string text, string info, Control control, int y)
        {
            return AddRow(card, text, info, control, y, 0);
        }

        private Label AddRow(Card card, string text, string info, Control control, int y, int rightReserve)
        {
            int rowH = S(RowH);
            Label l = MakeLabel(text, 13.5f, false, false);
            card.Controls.Add(l);
            l.Location = new Point(S(18), y + S(8));
            control.Location = new Point(card.Width - S(18) - rightReserve - control.Width, y + (rowH - control.Height) / 2);
            card.Controls.Add(control);
            Label e = MakeLabel(info, 12.5f, false, true);
            e.AutoSize = false;
            e.AutoEllipsis = true;
            e.Bounds = new Rectangle(S(18), y + S(30), Math.Max(S(40), control.Left - S(16) - S(18)), S(20));
            _tips.SetToolTip(e, info);
            card.Controls.Add(e);
            _lastInfo = e;
            EventHandler toggle = delegate
            {
                ToggleSwitch t = control as ToggleSwitch;
                if (t != null && t.Enabled) t.Checked = !t.Checked;
                else control.Focus();
            };
            l.Click += toggle;
            e.Click += toggle;
            return l;
        }

        private Label _lastInfo; // Erklärung der zuletzt angelegten Zeile (PlaceHotkey kürzt sie)

        /// <summary>Bildlaufleisten der Seiten im dunklen Modus dunkel (Windows-Design „DarkMode_Explorer“).</summary>
        private void ThemeScrollbars()
        {
            if (_pages == null) return;
            foreach (Panel page in _pages)
            {
                if (page == null || !page.AutoScroll || !page.IsHandleCreated) continue;
                try { SetWindowTheme(page.Handle, Theme.Current.Dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
            }
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        /// <summary>„Automatisch aktualisieren“ wurde seit dem letzten Speichern eingeschaltet (auch nach Aus und wieder Ein).</summary>
        private bool _autoInstallTurnedOn;

        /// <summary>"Automatisch aktualisieren" nur bedienbar, wenn "Automatisch prüfen" an ist.</summary>
        private void SyncAutoInstall()
        {
            if (_autoInstall == null) return;
            _autoInstall.Enabled = _updateCheck.Checked;
            if (_autoInstallLabel != null) _autoInstallLabel.ForeColor = _updateCheck.Checked ? Theme.Current.Text : Theme.Current.SubText;
        }

        // ------------------------------------------------------------------ Werte

        private void LoadValues()
        {
            LoadValues(true);
        }

        private void LoadValues(bool includeAutostart)
        {
            _cols.Value = _edit.Columns;
            _rows.Value = _edit.Rows;
            _gap.Value = _edit.Gap;
            _resizeOn.Checked = _edit.ResizeEnabled;
            _resizeKey.Key = _edit.ResizeKey;
            _resizeKey.Enabled = _edit.ResizeEnabled;
            _moveOn.Checked = _edit.MoveEnabled;
            _moveKey.Key = _edit.MoveKey;
            _moveKey.Enabled = _edit.MoveEnabled;
            _centerOn.Checked = _edit.CenterEnabled;
            _centerKey.Key = _edit.CenterKey;
            _centerKey.Enabled = _edit.CenterEnabled;
            _zoneKeys.Checked = _edit.ZoneHotkeys;
            CheckKeyConflict();
            _dim.Value = _edit.Dim;
            _dimValue.Text = _edit.Dim + " %";
            _sysAccent.Checked = _edit.UseSystemAccent;
            _swatch.Color = _edit.CustomColor;
            _swatch.Enabled = !_edit.UseSystemAccent;
            _showSize.Checked = _edit.ShowSize;
            _showMargins.Checked = _edit.ShowMargins;
            _animate.Checked = _edit.Animate;
            _askElevated.Checked = _edit.AskElevated;
            UpdateLanguageButton();
            if (includeAutostart)
            {
                _autostartLoaded = Demo.Active || Autostart.IsEnabled;
                _autostart.Checked = _autostartLoaded;
            }
            _updateCheck.Checked = _edit.UpdateCheck;
            _autoInstall.Checked = !Demo.Active && _edit.AutoInstall;
            if (includeAutostart) _autoInstallTurnedOn = false; // beim Öffnen geladen, nicht vom Benutzer eingeschaltet
            SyncAutoInstall();
            _zones.Load(_edit.Zones, _edit.Layouts);
            _layoutsEd.Load();
            _monitors.Load(_edit.Monitors, _edit.Columns, _edit.Rows);
            _excluded.Text = _edit.Excluded;
            UpdatePreview();
        }

        private void ReadValues()
        {
            _edit.Columns = _cols.Value;
            _edit.Rows = _rows.Value;
            _edit.Gap = _gap.Value;
            _edit.ResizeEnabled = _resizeOn.Checked;
            _edit.ResizeKey = _resizeKey.Key;
            _edit.MoveEnabled = _moveOn.Checked;
            _edit.MoveKey = _moveKey.Key;
            _edit.CenterEnabled = _centerOn.Checked;
            _edit.CenterKey = _centerKey.Key;
            _edit.ZoneHotkeys = _zoneKeys.Checked;
            _edit.Dim = _dim.Value;
            _edit.UseSystemAccent = _sysAccent.Checked;
            _edit.CustomColor = _swatch.Color;
            _edit.ShowSize = _showSize.Checked;
            _edit.ShowMargins = _showMargins.Checked;
            _edit.Animate = _animate.Checked;
            _edit.AskElevated = _askElevated.Checked;
            if (_page == 3) _zones.Read(_edit.Zones); // auf anderen Seiten ist _edit schon aktuell (SelectPage)
            _edit.ApplyLayoutLinks(); // verknüpfte Schnellzonen bekommen die aktuellen Maße ihrer Layout-Zone
            _monitors.Read(_edit.Monitors);
            _edit.Excluded = _excluded.Text;
            _edit.UpdateCheck = _updateCheck.Checked;
            _edit.AutoInstall = _autoInstall.Checked;
        }

        private Color CurrentAccent
        {
            get { return _sysAccent.Checked ? Theme.SystemAccent : _swatch.Color; }
        }

        private void UpdatePreview()
        {
            if (_preview == null) return;
            _preview.Columns = _cols.Value;
            _preview.Rows = _rows.Value;
            _preview.Gap = _gap.Value;
            _preview.Dim = _dim.Value;
            _preview.Accent = CurrentAccent;
            Theme.Accent = CurrentAccent;
            _preview.Invalidate();
            InvalidateAll(this);
        }

        /// <summary>Schließen ohne Rückfrage (Programmende, Update).</summary>
        public void CloseWithoutAsking()
        {
            _discard = true;
            Close();
        }

        private void Save()
        {
            _saveOk = false;
            SetStatus("", StatusKind.Info);
            // erst prüfen, dann speichern – bei einem Fehler bleibt das Fenster offen
            int[] keys = { _resizeOn.Checked ? _resizeKey.Key : -1, _moveOn.Checked ? _moveKey.Key : -2, _centerOn.Checked ? _centerKey.Key : -3 };
            if (keys[0] == keys[1] || keys[0] == keys[2] || keys[1] == keys[2])
            {
                SetStatus(L.T("Zwei Funktionen haben dieselbe Taste."), StatusKind.Error);
                return;
            }
            ReadValues();
            // Die letzte Auswahl merkt sich WindowGrid laufend – nicht mit dem Stand beim Öffnen überschreiben
            SyncRuntimeFields();
            // bewusst wieder eingeschaltet: eine abgelehnte Version darf wieder von selbst installiert werden
            if (_edit.AutoInstall && _autoInstallTurnedOn) _edit.UpdateDeclined = "";
            // "Mit Windows starten" nur übernehmen, wenn es auf der Seite umgeschaltet wurde; das Tray-Menü schaltet sofort
            // um, und ein späteres Speichern darf das nicht überschreiben (globale Vorgabe)
            bool autoWanted = _autostart.Checked;
            bool autoChanged = autoWanted != _autostartLoaded;
            if (!_edit.Save())
            {
                SetStatus(Settings.LoadProblem != null
                    ? L.T("Nicht gespeichert – die Einstellungsdatei ist nicht lesbar und wird bis zum Neustart nicht geschrieben.")
                    : L.T("Die Einstellungen konnten nicht gespeichert werden."), StatusKind.Error);
                return;
            }
            _original.CopyFrom(_edit);
            _autoInstallTurnedOn = false;

            // Autostart (nur HKCU\...\Run, ohne Adminrechte)
            if (autoChanged && Autostart.IsEnabled != autoWanted && !Autostart.Set(autoWanted))
            {
                // übrige Einstellungen sind gespeichert; das Fenster bleibt offen, damit man es erneut versuchen kann
                if (Saved != null) Saved(this, EventArgs.Empty);
                SetStatus(L.T("Autostart konnte nicht geändert werden."), StatusKind.Error);
                return;
            }

            if (autoChanged) _autostartLoaded = autoWanted;
            if (Saved != null) Saved(this, EventArgs.Empty);
            // globale Vorgabe: Speichern schließt das Fenster nicht, sondern meldet kurz "Gespeichert"
            _saveOk = true;
            SetStatus(L.T("Gespeichert"), StatusKind.Success);
        }

        /// <summary>Das letzte „Speichern“ ist ganz gelungen (auch Autostart).</summary>
        internal bool SaveSucceeded { get { return _saveOk; } }

        /// <summary>Statuszeile links neben den Knöpfen (Regel „Info- und Statuszeilen“): Erfolgsmeldungen verschwinden nach
        /// 5 s, danach steht wieder die Meldung davor (z. B. ein Hinweis); kommt vorher eine neue Meldung, bleibt diese.
        /// Hinweise, Warnungen und Fehler bleiben stehen. Leerer Text blendet die Zeile aus.</summary>
        internal void SetStatus(string text, StatusKind kind)
        {
            if (text == null) text = "";
            if (_statusTimer != null) _statusTimer.Stop();
            if (kind == StatusKind.Success && text.Length > 0)
            {
                if (_error.Kind != StatusKind.Success)
                {
                    _prevStatusText = _error.Text;
                    _prevStatusKind = _error.Kind;
                }
                if (_statusTimer == null)
                {
                    _statusTimer = new Timer();
                    _statusTimer.Interval = 5000;
                    _statusTimer.Tick += delegate
                    {
                        _statusTimer.Stop();
                        if (_error.Kind != StatusKind.Success) return;
                        _error.SetMessage(_prevStatusText, _prevStatusKind);
                        _prevStatusText = "";
                    };
                }
                _statusTimer.Start();
            }
            else
            {
                _prevStatusText = "";
            }
            _error.SetMessage(text, kind);
        }

        /// <summary>Grün für Erfolgsmeldungen (Windows 11: hell #0F7B0F, dunkel #6CCB5F).</summary>
        private static Color OkColor(Palette p)
        {
            return p.Dark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15);
        }

        // ------------------------------------------------------------------ Design

        private void ApplyTheme()
        {
            Palette p = Theme.Current;
            Theme.Accent = CurrentAccent;
            BackColor = p.Back;
            ForeColor = p.Text;
            ApplyTheme(this, p);
            SyncAutoInstall(); // gesperrte Zeile grau
            ThemeScrollbars();
            if (IsHandleCreated) NativeMethods.UseDarkTitleBar(Handle, p.Dark);
            InvalidateAll(this);
        }

        private static void ApplyTheme(Control parent, Palette p)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is StatusLine) { c.BackColor = p.Back; c.Invalidate(); continue; }
                bool onCard = parent is Card;
                if (parent is UpdateBar) continue; // Knöpfe der Hinweisleiste bekommen die Farbe der Leiste (UpdateBar.OnPaint)
                if (!(c is Card)) c.BackColor = onCard ? p.Card : p.Back;
                if (c is Label)
                {
                    string tag = c.Tag as string;
                    c.ForeColor = tag == "error" ? ErrorColor(p) : tag == "ok" ? OkColor(p) : tag == "sub" || tag == "head" ? p.SubText : p.Text;
                    if (tag == "head" && onCard) c.BackColor = Card.HeaderColor(p); // Spaltenkopf (ab 1.91)
                }
                if (c is GridPreview) c.BackColor = p.Card;
                if (c is TextField) continue; // zeichnet sich selbst passend zum Farbschema
                if (c.Controls.Count > 0) ApplyTheme(c, p);
            }
        }

        /// <summary>Rot für Fehlermeldungen (Windows 11: hell #C42B1C, dunkel #FF99A4).</summary>
        private static Color ErrorColor(Palette p)
        {
            return p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
        }

        private static void InvalidateAll(Control c)
        {
            c.Invalidate();
            foreach (Control child in c.Controls) InvalidateAll(child);
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((MethodInvoker)ApplyTheme);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UseDarkTitleBar(Handle, Theme.IsDark);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (Demo.Active) return; // Screenshots: Standardgröße, Demo setzt die Position selbst
            // Bildschirm vom letzten Schließen, sonst der mit dem Mauszeiger; dort mittig (keine genaue Position)
            Screen screen = null;
            foreach (Screen s in Screen.AllScreens)
                if (string.Equals(s.DeviceName, _original.WindowScreen, StringComparison.OrdinalIgnoreCase)) screen = s;
            if (screen == null) screen = Screen.FromPoint(Cursor.Position);
            Rectangle work = screen.WorkingArea;
            // gespeicherte Größe auf den Arbeitsbereich begrenzen (Mindestgröße bleibt)
            Size min = MinClient();
            int frameW = Width - ClientSize.Width, frameH = Height - ClientSize.Height;
            _extraW = Math.Max(0, Math.Min(_extraW, work.Width - frameW - min.Width));
            _extraH = Math.Max(0, Math.Min(_extraH, work.Height - frameH - min.Height));
            LayoutAll();
            StartPosition = FormStartPosition.Manual;
            Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2), work.Top + Math.Max(0, (work.Height - Height) / 2));
            if (_original.WindowMaximized) WindowState = FormWindowState.Maximized;
            _placed = true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_layingOut || _content == null || WindowState == FormWindowState.Minimized) return;
            if (WindowState == FormWindowState.Normal)
            {
                Size min = MinClient();
                _extraW = Math.Max(0, ClientSize.Width - min.Width);
                _extraH = Math.Max(0, ClientSize.Height - min.Height);
            }
            LayoutAll();
            ScheduleWindowSave();
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            ScheduleWindowSave(); // anderer Bildschirm
        }

        private void ScheduleWindowSave()
        {
            if (!_placed || _windowSaveTimer == null) return;
            _windowSaveTimer.Stop();
            _windowSaveTimer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_windowSaveTimer != null) _windowSaveTimer.Stop();
            SaveWindowState(); // auch beim Schließen in den Infobereich und vor dem Update-Neustart
            base.OnFormClosed(e);
        }

        /// <summary>Größe (normale Größe, ohne Hinweisleiste, bei 100 %), „maximiert“ und Bildschirm merken und gleich speichern
        /// (nur lokal, unabhängig von „Speichern“).</summary>
        private void SaveWindowState()
        {
            if (Demo.Active || !_placed || WindowState == FormWindowState.Minimized) return;
            int w = (int)Math.Round(_extraW / _sc), h = (int)Math.Round(_extraH / _sc);
            bool max = WindowState == FormWindowState.Maximized;
            string screen = "";
            try { screen = Screen.FromControl(this).DeviceName; } catch { }
            if (w == _original.WindowExtraWidth && h == _original.WindowExtraHeight && max == _original.WindowMaximized &&
                string.Equals(screen, _original.WindowScreen, StringComparison.OrdinalIgnoreCase)) return;
            _original.WindowExtraWidth = w;
            _original.WindowExtraHeight = h;
            _original.WindowMaximized = max;
            _original.WindowScreen = screen;
            _edit.CopyWindowFrom(_original);
            try { _original.Save(); } catch { }
        }

        /// <summary>„Standardgröße wiederherstellen“: Mindestgröße wie bis 1.103, nicht maximiert, mittig auf dem Bildschirm.</summary>
        private void RestoreDefaultSize()
        {
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
            _extraW = 0;
            _extraH = 0;
            LayoutAll();
            Rectangle work = Screen.FromControl(this).WorkingArea;
            Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2), work.Top + Math.Max(0, (work.Height - Height) / 2));
            SaveWindowState();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _btnSave.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_languageMenu != null && _languageMenu.Visible)
            {
                base.OnKeyDown(e);
                return;
            }
            bool capturing = _resizeKey.Capturing || _moveKey.Capturing || _centerKey.Capturing;
            // Esc = Abbrechen, Enter = Speichern (außer ein Knopf hat den Fokus – der löst selbst aus)
            if (e.KeyCode == Keys.Escape && !capturing) { _discard = true; Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None && !capturing && !(ActiveControl is ModernButton))
            {
                Save();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                Updater.AvailableChanged -= _onUpdateChanged;
                if (_statusTimer != null) _statusTimer.Dispose();
                if (_navTimer != null) _navTimer.Dispose();
                if (_navHover != null) _navHover.Dispose();
                if (_windowSaveTimer != null) _windowSaveTimer.Dispose();
                if (_moreMenu != null) _moreMenu.Dispose();
                if (_languageMenu != null) _languageMenu.Dispose();
                if (_tips != null) _tips.Dispose();
                if (_logo != null && _logo.Image != null) _logo.Image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    /// <summary>Label, das seinen Text ohne Innenabstand zeichnet und misst (TextRenderer mit NoPadding).</summary>
    internal sealed class NoPaddingLabel : Label
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        public NoPaddingLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return TextRenderer.MeasureText(Text, Font, Size.Empty, Flags);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, Point.Empty, ForeColor, BackColor, Flags);
        }

        /// <summary>Rechter Rand der tatsächlich gezeichneten Schrift (Pixel ab links, 0 = nicht ermittelbar).</summary>
        public static int InkRight(Label label)
        {
            Size size = TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, Flags);
            int w = size.Width + size.Height, h = size.Height; // mit Reserve, falls die Messung zu knapp ist
            if (w <= 0 || h <= 0) return 0;
            try
            {
                using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        TextRenderer.DrawText(g, label.Text, label.Font, Point.Empty, Color.Black, Color.White, Flags);
                    }
                    for (int x = w - 1; x >= 0; x--)
                        for (int y = 0; y < h; y++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.R < 160 || c.G < 160 || c.B < 160) return x + 1;
                        }
                }
            }
            catch { }
            return 0;
        }
    }

    /// <summary>
    /// Hinweisleiste "Neue Version verfügbar" mit "Jetzt aktualisieren", "Release-Seite" und "Später"
    /// (Vorlage: Fensterpositionen wiederherstellen).
    /// </summary>
    /// <summary>Art einer Meldung in der Statuszeile (Regel „Info- und Statuszeilen“).</summary>
    internal enum StatusKind { Info, Success, Warning, Error }

    /// <summary>
    /// Info- und Statuszeile (ab 1.105, Regel „Info- und Statuszeilen“, Referenz RDP Pilot 1.79): runde Ecken 4 × Skalierung,
    /// Fläche 8 % und Rand 28 % der Statusfarbe auf der Fensterfarbe, links das Symbol (Erfolg Haken grün, Hinweis Info in
    /// Akzentfarbe, Warnung orange, Fehler rot), Text in der Oberflächenschrift 10,5 pt, senkrecht mittig. Ohne Text leer.
    /// </summary>
    internal sealed class StatusLine : Control
    {
        private readonly float _sc;
        private StatusKind _kind = StatusKind.Info;
        private readonly ToolTip _tip = new ToolTip();

        public StatusLine(float scale)
        {
            _sc = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Font = Theme.UiFont(14f * scale, FontStyle.Regular); // 10,5 pt
            Text = "";
        }

        public StatusKind Kind { get { return _kind; } }

        public void SetMessage(string text, StatusKind kind)
        {
            _kind = kind;
            Text = text ?? "";
            _tip.SetToolTip(this, Text.Length > 0 ? Text : null);
            Invalidate();
        }

        /// <summary>Statusfarbe (Windows 11): Erfolg grün, Hinweis Akzentfarbe, Warnung orange, Fehler rot.</summary>
        internal static Color KindColor(StatusKind kind, Palette p)
        {
            switch (kind)
            {
                case StatusKind.Success: return p.Dark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15);
                case StatusKind.Warning: return p.Dark ? Color.FromArgb(252, 140, 50) : Color.FromArgb(202, 80, 16);
                case StatusKind.Error: return p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
                default: return Theme.Accent;
            }
        }

        private static string Glyph(StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Success: return "\uE930"; // Haken im Kreis
                case StatusKind.Warning: return "\uE7BA"; // Warndreieck
                case StatusKind.Error: return "\uEA39";   // Fehler (Kreuz im Kreis)
                default: return "\uE946";                 // Info
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            e.Graphics.Clear(p.Back);
            if (string.IsNullOrEmpty(Text)) return;
            Color c = KindColor(_kind, p);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(r, 4 * _sc))
            using (SolidBrush fill = new SolidBrush(Theme.Blend(p.Back, c, 0.08f)))
            using (Pen pen = new Pen(Theme.Blend(p.Back, c, 0.28f)))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
            int pad = (int)Math.Round(10 * _sc);
            int iconW = (int)Math.Round(16 * _sc);
            using (Font icon = new Font(Theme.IconFontName, 15f * _sc, FontStyle.Regular, GraphicsUnit.Pixel)) // 11 pt
            {
                Rectangle ir = new Rectangle(pad, 0, iconW, Height);
                TextRenderer.DrawText(e.Graphics, Glyph(_kind), icon, ir, c,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            int tx = pad + iconW + (int)Math.Round(8 * _sc);
            Rectangle tr = new Rectangle(tx, 0, Math.Max(0, Width - tx - pad), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, tr, p.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class UpdateBar : Control
    {
        public readonly ModernButton Install = new ModernButton();
        public readonly ModernButton Page = new ModernButton();
        public readonly ModernButton Later = new ModernButton();
        private readonly float _sc;

        /// <summary>Für die zweizeilige Form bei wenig Platz ("Neue Version x" / "Installiert ist y").</summary>
        public string NewVersion, Installed;

        public UpdateBar(float scale)
        {
            _sc = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            // Knöpfe wie in einer Kartenzeile (32 hoch, mindestens 96, 12 Rand, 10 pt, Symbol links, 10 Abstand)
            Install.Text = L.T("Jetzt aktualisieren");
            Install.Primary = true;
            Install.Glyph = "\uE896"; // Download
            Page.Text = L.T("Release-Seite");
            Page.Glyph = "\uE774";    // Globus
            Later.Text = L.T("Später");
            Later.Glyph = "\uE823";   // Uhr (Vorschlag, nicht in der festen Liste)
            foreach (ModernButton b in new[] { Install, Page, Later })
            {
                b.Kind = ButtonKind.Row;
                b.Size = new Size(b.PreferredWidth(_sc), S(32));
            }
            Controls.Add(Install);
            Controls.Add(Page);
            Controls.Add(Later);
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Width - S(10);
            foreach (ModernButton b in new[] { Later, Page, Install })
            {
                x -= b.Width;
                b.Location = new Point(x, (Height - b.Height) / 2);
                x -= S(10);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = Theme.Current;
            g.Clear(p.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = Theme.Blend(p.Back, Theme.Accent, 0.14f);
            // Knöpfe füllen ihre Ecken mit BackColor: auf die Farbe der Leiste setzen, sonst stehen dort
            // helle bzw. dunkle Ecken in Fensterfarbe
            foreach (ModernButton b in new[] { Install, Page, Later })
                if (b.BackColor != fill) b.BackColor = fill;
            using (GraphicsPath path = Theme.RoundRect(r, 8f * _sc))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(Theme.Blend(p.Back, Theme.Accent, 0.45f)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            int x = S(16);
            if (Theme.IconFontName != null)
            {
                using (Font icon = new Font(Theme.IconFontName, 14f * _sc, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, MenuHelper.Download.ToString(), icon, new Rectangle(x, 0, S(20), Height), Theme.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                x += S(34);
            }
            int right = Install.Left - S(12);
            const TextFormatFlags one = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int room = Math.Max(10, right - x);
            using (Font f = Theme.UiFont(13.5f * _sc, FontStyle.Bold))
            {
                bool fits = TextRenderer.MeasureText(g, Text, f, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width <= room;
                if (fits || string.IsNullOrEmpty(NewVersion))
                    TextRenderer.DrawText(g, Text, f, new Rectangle(x, 0, room, Height), p.Text, one);
                else
                {
                    // wenig Platz: zweizeilig – oben fett "Neue Version x", darunter grau "Installiert ist y"
                    using (Font small = Theme.UiFont(12f * _sc, FontStyle.Regular))
                    {
                        int h1 = TextRenderer.MeasureText(g, "Ag", f, Size.Empty, TextFormatFlags.NoPadding).Height;
                        int h2 = TextRenderer.MeasureText(g, "Ag", small, Size.Empty, TextFormatFlags.NoPadding).Height;
                        int top = (Height - h1 - h2 - S(2)) / 2;
                        TextFormatFlags np = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine |
                                             TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                        TextRenderer.DrawText(g, L.F("Neue Version {0}", NewVersion), f, new Rectangle(x, top, room, h1), p.Text, np);
                        TextRenderer.DrawText(g, L.F("Installiert ist {0}", Installed), small, new Rectangle(x, top + h1 + S(2), room, h2), p.SubText, np);
                    }
                }
            }
        }
    }
}