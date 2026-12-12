// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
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
        private Label _error; // Zeile links neben den Knöpfen: rote Fehler bzw. kurz grün "Gespeichert"
        private Timer _statusTimer;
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

        public SettingsForm(Settings settings, Icon icon)
        {
            _original = settings;
            _edit = settings.Clone();

            using (Graphics g = CreateGraphics()) _sc = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = Ui.Get(TextId.SettingsTitle);
            Icon = icon;
            // Normaler Fensterrahmen wie in Monitor Dimmer / Fensterpositionen (Icon sitzt dann
            // mit gleichem Abstand in der Titelleiste); Größe wird in OnLoad festgesetzt.
            FormBorderStyle = FormBorderStyle.Sizable;
            SizeGripStyle = SizeGripStyle.Hide;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
            KeyPreview = true;
            DoubleBuffered = true;
            _navOpen = _original.NavPinned;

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
                _bar.Text = Ui.Get(TextId.UpdateAvailableInstalled, AppInfo.ShortVersion(r.Version), AppInfo.DisplayVersion);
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

            Label subtitle = MakeLabel(Ui.Get(TextId.AppDescription), 13.5f, false, true);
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
                    if (busy) _bar.Text = Ui.Get(TextId.DownloadingVersion, AppInfo.ShortVersion(Updater.Available.Version));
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
            Card grid = MakeCard(_pages[0], Ui.Get(TextId.Grid), new Rectangle(cardX, 0, cardW, r0 + 3 * rh + S(10)));
            _cols = MakeStepper(1, 100, null);
            _rows = MakeStepper(1, 100, null);
            _gap = MakeStepper(0, 64, "px");
            // Werte in der linken Hälfte, rechts daneben die Vorschau
            int half = cardW - S(348);
            AddRow(grid, Ui.Get(TextId.Columns), Ui.Get(TextId.ColumnsInfo), _cols, r0, half);
            AddRow(grid, Ui.Get(TextId.Rows), Ui.Get(TextId.RowsInfo), _rows, r0 + rh, half);
            AddRow(grid, Ui.Get(TextId.Gap), Ui.Get(TextId.GapInfo), _gap, r0 + 2 * rh, half);
            _preview = new GridPreview();
            _preview.UiScale = _sc;
            _preview.Bounds = new Rectangle(S(366), r0 + S(8), S(328), grid.Height - r0 - S(26));
            grid.Controls.Add(_preview);

            Card monitors = MakeCard(_pages[0], Ui.Get(TextId.MonitorGrid), new Rectangle(cardX, grid.Bottom + S(16), cardW, S(MonitorsEditor.CardHeight)));
            Label monitorsSub = MakeLabel(Ui.Get(TextId.MonitorGridHint), 12.5f, false, true);
            monitorsSub.Location = new Point(S(18), S(46));
            monitors.Controls.Add(monitorsSub);
            _monitors = new MonitorsEditor(monitors, _sc);
            _pages[0].AutoScroll = true; // erst ab fünf Monitoren nötig
            _pages[0].HandleCreated += delegate { ThemeScrollbars(); };

            // ================= Seite 2: Bedienung =================
            Card input = MakeCard(_pages[1], Ui.Get(TextId.Controls), new Rectangle(cardX, 0, cardW, S(300)));
            Label hint = MakeLabel(Ui.Get(TextId.DragHint), 12.5f, false, true);
            hint.Location = new Point(S(18), S(44));
            input.Controls.Add(hint);
            int i0 = S(72);
            _resizeOn = MakeToggle();
            _moveOn = MakeToggle();
            _resizeKey = MakeHotkey();
            _moveKey = MakeHotkey();
            AddRow(input, Ui.Get(TextId.Resize), Ui.Get(TextId.ResizeInfo), _resizeOn, i0);
            PlaceHotkey(input, _resizeKey, _resizeOn);
            AddRow(input, Ui.Get(TextId.Move), Ui.Get(TextId.MoveInfo), _moveOn, i0 + rh);
            PlaceHotkey(input, _moveKey, _moveOn);
            _centerOn = MakeToggle();
            _centerKey = MakeHotkey();
            AddRow(input, Ui.Get(TextId.Center), Ui.Get(TextId.CenterInfo), _centerOn, i0 + 2 * rh);
            PlaceHotkey(input, _centerKey, _centerOn);
            _zoneKeys = MakeToggle();
            Label zoneKeysLabel = AddRow(input, Ui.Get(TextId.ZoneShortcuts), Ui.Get(TextId.ZoneShortcutsInfo), _zoneKeys, i0 + 3 * rh);
            _tips.SetToolTip(zoneKeysLabel,
                Ui.Get(TextId.ZoneShortcutsHint));
            // ab 1.101: Rückfrage „mit Administratorrechten neu starten“ abschaltbar (kommt nur noch beim Aufruf des Rasters)
            _askElevated = MakeToggle();
            AddRow(input, Ui.Get(TextId.AskElevated), Ui.Get(TextId.AskElevatedInfo), _askElevated, i0 + 4 * rh);
            _keyHint = MakeLabel(KeyHintText, 12.5f, false, true);
            _keyHint.Location = new Point(S(18), i0 + 5 * rh + S(6));
            input.Controls.Add(_keyHint);
            input.Height = _keyHint.Bottom + S(18);

            // ================= Seite 4: Schnellzonen =================
            Label zonesSub = MakeLabel(
                Ui.Get(TextId.ZonesHint), 12.5f, false, true);
            zonesSub.MaximumSize = new Size(S(554), 0);
            zonesSub.Location = new Point(S(30), 0);
            _pages[3].Controls.Add(zonesSub);
            ModernButton zoneDefaults = new ModernButton();
            zoneDefaults.Text = Ui.Get(TextId.DefaultZones);
            zoneDefaults.Bounds = new Rectangle(cardX + cardW - S(140), S(2), S(140), S(30));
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
            Card look = MakeCard(_pages[4], Ui.Get(TextId.Appearance), new Rectangle(cardX, 0, cardW, r0 + 6 * rh + S(10)));
            _dim = new Slider();
            _dim.Minimum = 0;
            _dim.Maximum = 80;
            _dim.Size = new Size(S(150), S(24));
            _dimValue = MakeLabel("35 %", 13f, false, true);
            _dimValue.AutoSize = false;
            _dimValue.TextAlign = ContentAlignment.MiddleRight;
            _dimValue.Size = new Size(S(44), S(24));
            AddRow(look, Ui.Get(TextId.Dimming), Ui.Get(TextId.DimmingInfo), _dim, r0, S(52));
            _dimValue.Location = new Point(cardW - S(18) - _dimValue.Width, r0 + (rh - _dimValue.Height) / 2);
            look.Controls.Add(_dimValue);

            _sysAccent = MakeToggle();
            AddRow(look, Ui.Get(TextId.AccentColor), Ui.Get(TextId.AccentColorInfo), _sysAccent, r0 + rh);
            _swatch = new ColorSwatch();
            _swatch.Size = new Size(S(112), S(28));
            AddRow(look, Ui.Get(TextId.CustomColor), Ui.Get(TextId.CustomColorInfo), _swatch, r0 + 2 * rh);
            _showSize = MakeToggle();
            AddRow(look, Ui.Get(TextId.ShowSize), Ui.Get(TextId.ShowSizeInfo), _showSize, r0 + 3 * rh);
            _showMargins = MakeToggle();
            AddRow(look, Ui.Get(TextId.ShowMargins), Ui.Get(TextId.ShowMarginsInfo), _showMargins, r0 + 4 * rh);
            _animate = MakeToggle();
            AddRow(look, Ui.Get(TextId.Animate), Ui.Get(TextId.AnimateInfo), _animate, r0 + 5 * rh);

            // ================= Seite 6: Ausnahmen (Fachkarte) =================
            Card exclude = MakeCard(_pages[5], Ui.Get(TextId.Exceptions), new Rectangle(cardX, 0, cardW, S(280)));
            _excluded = new ExcludeEditor(exclude, _sc);
            exclude.Height = S(_excluded.CardHeight);
            _pages[5].AutoScroll = true; // viele laufende Programme
            _pages[5].HandleCreated += delegate { ThemeScrollbars(); };

            // ================= Seite 7: Allgemein =================
            // feste Reihenfolge der Karten (globale Vorgabe): Allgemein, Start und Hintergrund, Updates
            Card general = MakeCard(_pages[6], Ui.Get(TextId.General), new Rectangle(cardX, 0, cardW, r0 + 2 * rh + S(10)));
            _language = new ModernButton
            {
                HasDropDown = true,
                AccessibleRole = AccessibleRole.ButtonDropDown,
                Size = new Size(S(172), S(30))
            };
            _language.Click += delegate { ShowLanguageMenu(); };
            AddRow(general, Ui.Get(TextId.Language), Ui.Get(TextId.LanguageInfo), _language, r0);
            ModernButton snapButton = new ModernButton();
            snapButton.Text = Ui.Get(TextId.Open);
            snapButton.Size = new Size(S(100), S(30));
            Label snapLabel = AddRow(general, Ui.Get(TextId.SnapLayouts), Ui.Get(TextId.SnapLayoutsInfo), snapButton, r0 + rh);
            snapButton.Click += delegate { SnapBar.OpenWindowsSettings(); };
            _tips.SetToolTip(snapLabel,
                Ui.Get(TextId.SnapSettingsHint));
            _tips.SetToolTip(snapButton, Ui.Get(TextId.SnapSettings));

            // kein Autostart mit Administratorrechten (globale Vorgabe)
            Card startup = MakeCard(_pages[6], Ui.Get(TextId.StartupCard), new Rectangle(cardX, general.Bottom + S(16), cardW, r0 + rh + S(10)));
            _autostart = MakeToggle();
            AddRow(startup, Ui.Get(TextId.StartWithWindows), Ui.Get(TextId.StartWithWindowsInfo), _autostart, r0);

            // "Automatisch prüfen" und "Automatisch aktualisieren" (nicht mehr im Info-Fenster, globale Vorgabe)
            Card updates = MakeCard(_pages[6], Ui.Get(TextId.Updates), new Rectangle(cardX, startup.Bottom + S(16), cardW, r0 + 2 * rh + S(10)));
            _updateCheck = MakeToggle();
            AddRow(updates, Ui.Get(TextId.CheckAutomatically), Ui.Get(TextId.CheckAutomaticallyInfo), _updateCheck, r0);
            _autoInstall = MakeToggle();
            Label autoInstallLabel = AddRow(updates, Ui.Get(TextId.UpdateAutomatically), Ui.Get(TextId.UpdateAutomaticallyInfo), _autoInstall, r0 + rh);
            _tips.SetToolTip(autoInstallLabel, Ui.Get(TextId.AutoUpdateHint));
            _tips.SetToolTip(_autoInstall, Ui.Get(TextId.AutoUpdateHint));
            // "Automatisch aktualisieren" nur bedienbar, wenn "Automatisch prüfen" an ist
            _autoInstallLabel = autoInstallLabel;
            _updateCheck.CheckedChanged += delegate { SyncAutoInstall(); };

            // ---------- Schaltflächen unter den Seiten (gelten für alle Seiten zusammen) ----------
            // "Abbrechen" links, "Speichern" (primär) ganz rechts, 10 Abstand; links davon die Statuszeile
            _btnCancel = MakeButton(Ui.Get(TextId.Cancel), false, new Rectangle(0, 0, S(120), S(34)));
            _btnSave = MakeButton(Ui.Get(TextId.Save), true, new Rectangle(0, 0, S(120), S(34)));
            _content.Controls.Add(_btnCancel);
            _content.Controls.Add(_btnSave);
            _error = MakeLabel("", 12.5f, false, false);
            _error.AutoSize = false;
            _error.AutoEllipsis = true;
            _error.TextAlign = ContentAlignment.MiddleLeft;
            _error.Tag = "error";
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
            _tips.SetToolTip(_navMenu, Ui.Get(TextId.ToggleNavigation));
            _navPin = AddNav("", '', delegate { SetNavPinned(!_original.NavPinned); });
            _navPin.IconOnly = true;
            string[] names = { Ui.Get(TextId.Grid), Ui.Get(TextId.Controls), Ui.Get(TextId.LayoutsTitle), Ui.Get(TextId.QuickZones), Ui.Get(TextId.Appearance), Ui.Get(TextId.Exceptions), Ui.Get(TextId.General) };
            char[] glyphs = { '', MenuHelper.Keyboard, '\uECA5', '', '', '\uE733', '' };
            _navItems = new NavButton[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _navItems[i] = AddNav(names[i], glyphs[i], delegate { SelectPage(index); CloseNav(); });
            }
            _navItems[0].Selected = true;
            // unten: Extras (Zahnrad, öffnet ein Menü rechts über dem Knopf), darunter Beenden
            _navMore = AddNav(Ui.Get(TextId.Extras), MenuHelper.Wrench, ShowMoreMenu);
            _navQuit = AddNav(Ui.Get(TextId.Exit), MenuHelper.Power, QuitProgram);
            _tips.SetToolTip(_navQuit, Ui.Get(TextId.ExitHint));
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

        /// <summary>Alles anordnen: Navigation (angepinnt schiebt sie den Inhalt), Hinweisleiste, Seiten, Knöpfe, Fenstergröße.</summary>
        private void LayoutAll()
        {
            if (_nav == null || _content == null) return;
            bool pinned = _original.NavPinned;
            bool open = pinned || _navOpen;
            int navW = S(pinned ? NavFull : NavCompact);
            int barH = _barShown ? S(64) : 0;
            int pagesTop = barH + S(4);
            int by = pagesTop + S(PageH) + S(18);
            int contentH = by + S(34) + S(18);

            _content.Bounds = new Rectangle(navW, S(HeaderH), S(ContentW), contentH);
            _bar.Visible = _barShown;
            foreach (Panel page in _pages) page.Bounds = new Rectangle(0, pagesTop, S(ContentW), S(PageH));
            int right = S(ContentW) - S(28);
            _btnSave.Bounds = new Rectangle(right - S(120), by, S(120), S(34));
            _btnCancel.Bounds = new Rectangle(right - S(120) - S(10) - S(120), by, S(120), S(34));
            _error.Bounds = new Rectangle(S(28), by, _btnCancel.Left - S(12) - S(28), S(34));

            SetClient(new Size(navW + S(ContentW), S(HeaderH) + contentH + S(FooterH)));

            _nav.Bounds = new Rectangle(0, S(HeaderH), S(open ? NavFull : NavCompact), contentH);
            _nav.BringToFront();
            _navPin.Visible = open;
            _navPin.Glyph = pinned ? '' : '';
            _tips.SetToolTip(_navPin, pinned ? Ui.Get(TextId.UnpinNavigation) : Ui.Get(TextId.PinNavigation));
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

        /// <summary>Fenstergröße ändern, obwohl sie sonst fest ist; das Fenster bleibt auf dem Bildschirm.</summary>
        private void SetClient(Size size)
        {
            if (ClientSize == size) return;
            bool fixedSize = MinimumSize != Size.Empty;
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            ClientSize = size;
            if (fixedSize) { MinimumSize = Size; MaximumSize = Size; }
            if (IsHandleCreated)
            {
                Rectangle work = Screen.FromControl(this).WorkingArea;
                if (Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
                if (Right > work.Right) Left = Math.Max(work.Left, work.Right - Width);
            }
        }

        /// <summary>Sprache im Auswahlmenü: Automatisch (mit der erkannten Sprache) oder der Name der Sprache.</summary>
        private static string LanguageLabel(UiLanguage language)
        {
            return language == UiLanguage.Auto
                ? Ui.Get(TextId.WindowsLanguage, LanguageName(Ui.ResolveLanguage(language)))
                : LanguageName(language);
        }

        private static string LanguageName(UiLanguage language)
        {
            switch (language)
            {
                case UiLanguage.EN: return "English";
                case UiLanguage.SK: return "Slovenčina";
                default: return "Deutsch";
            }
        }

        private void UpdateLanguageButton()
        {
            _language.Text = LanguageLabel(_edit.Language);
            _language.AccessibleName = Ui.Get(TextId.Language) + ": " + _language.Text;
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
            foreach (UiLanguage option in new[] { UiLanguage.Auto, UiLanguage.DE, UiLanguage.EN, UiLanguage.SK })
            {
                UiLanguage selection = option;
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
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.About), MenuHelper.Info, delegate { AboutDialog.ShowFor(this); }));
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.OpenManual), MenuHelper.Document, delegate { OpenFile(AppInfo.ManualPath, Ui.Get(TextId.MissingManual)); }));
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.OpenErrorLog), MenuHelper.Log, delegate { OpenFile(Log.FilePath, Ui.Get(TextId.MissingErrorLog)); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.ExportSettingsMenu), '', ExportSettings));
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.ImportSettingsMenu), MenuHelper.Download, ImportSettings));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MoreItem(m, theme, Ui.Get(TextId.Defaults), MenuHelper.Refresh, ResetDefaults));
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
                if (!File.Exists(path)) { SetStatus(missing, false); return; }
                System.Diagnostics.Process.Start(path);
            }
            catch (Exception ex) { SetStatus(ex.Message, false); }
        }

        /// <summary>Alle Seiten auf die Standardwerte setzen; gilt erst nach "Speichern".</summary>
        private void ResetDefaults()
        {
            Settings d = new Settings { Language = _edit.Language };
            _edit.CopyFrom(d);
            SyncRuntimeFields();
            LoadValues(false);
            SetStatus(Ui.Get(TextId.DefaultsLoaded), true);
        }

        /// <summary>"Beenden": WindowGrid ganz beenden, bei ungespeicherten Änderungen vorher nachfragen.</summary>
        private void QuitProgram()
        {
            if (Demo.Active) return;
            if (HasChanges())
            {
                DialogResult r = MessageBox.Show(this,
                    Ui.Get(TextId.ConfirmExit),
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

        private static string KeyHintText { get { return Ui.Get(TextId.GridKeyboardHint); } }

        private void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = Ui.Get(TextId.ExportSettings);
                d.Filter = Ui.Get(TextId.SettingsFileFilter);
                d.FileName = "WindowGrid.ini";
                d.OverwritePrompt = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    // was im Fenster steht (auch noch nicht Gespeichertes)
                    ReadValues();
                    SyncRuntimeFields();
                    _edit.SaveTo(d.FileName);
                    SetStatus(Ui.Get(TextId.Exported), true);
                }
                catch (Exception ex)
                {
                    Log.Write("Export", ex);
                    SetStatus(Ui.Get(TextId.ExportFailed) + ex.Message, false);
                }
            }
        }

        private void ImportSettings()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = Ui.Get(TextId.ImportSettings);
                d.Filter = Ui.Get(TextId.SettingsFileFilter);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Settings loaded = Settings.LoadFrom(d.FileName);
                if (loaded == null)
                {
                    SetStatus(Ui.Get(TextId.InvalidSettingsFile), false);
                    return;
                }
                // Update-Schalter sind PC-bezogen und bleiben lokal (globale Vorgabe)
                bool check = _updateCheck.Checked, install = _autoInstall.Checked;
                _edit.CopyFrom(loaded);
                SyncRuntimeFields();
                _edit.UpdateCheck = check;
                _edit.AutoInstall = install;
                LoadValues(false);
                SetStatus(Ui.Get(TextId.Imported), true);
            }
        }

        /// <summary>Werte, die nicht in diesem Fenster eingestellt werden, vom laufenden Programm übernehmen.</summary>
        private void SyncRuntimeFields()
        {
            _edit.LastSelection = _original.LastSelection;
            _edit.SnapBarOriginal = _original.SnapBarOriginal;
            _edit.LastUpdateCheck = _original.LastUpdateCheck;
            _edit.KeepOldTask = _original.KeepOldTask; // Rückfrage zur alten Aufgabe beim Start
            _edit.Paused = _original.Paused;           // wird im Tray-Menü eingestellt
            _edit.FirstRun = _original.FirstRun;
            _edit.NavPinned = _original.NavPinned;     // Stecknadel der Navigation, gilt sofort
        }

        /// <summary>Steht im Fenster etwas anderes als gespeichert ist?</summary>
        internal bool HasChanges()
        {
            try
            {
                ReadValues();
                SyncRuntimeFields();
                if (_edit.ToIni() != _original.ToIni()) return true;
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
                    Ui.Get(TextId.DiscardChanges),
                    "WindowGrid", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        private void CheckKeyConflict()
        {
            bool same = _resizeKey.Key == _moveKey.Key || _resizeKey.Key == _centerKey.Key || _moveKey.Key == _centerKey.Key;
            _keyHint.Text = same
                ? Ui.Get(TextId.ChooseDifferentKeys)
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
            SetStatus("", false);
            // erst prüfen, dann speichern – bei einem Fehler bleibt das Fenster offen
            int[] keys = { _resizeOn.Checked ? _resizeKey.Key : -1, _moveOn.Checked ? _moveKey.Key : -2, _centerOn.Checked ? _centerKey.Key : -3 };
            if (keys[0] == keys[1] || keys[0] == keys[2] || keys[1] == keys[2])
            {
                SetStatus(Ui.Get(TextId.DuplicateKeys), false);
                return;
            }
            ReadValues();
            // Die letzte Auswahl merkt sich WindowGrid laufend – nicht mit dem Stand beim Öffnen überschreiben
            SyncRuntimeFields();
            // "Mit Windows starten" nur übernehmen, wenn es auf der Seite umgeschaltet wurde; das Tray-Menü schaltet sofort
            // um, und ein späteres Speichern darf das nicht überschreiben (globale Vorgabe)
            bool autoWanted = _autostart.Checked;
            bool autoChanged = autoWanted != _autostartLoaded;
            if (!_edit.Save())
            {
                SetStatus(Ui.Get(TextId.SaveFailed), false);
                return;
            }
            _original.CopyFrom(_edit);

            // Autostart (nur HKCU\...\Run, ohne Adminrechte)
            if (autoChanged && Autostart.IsEnabled != autoWanted && !Autostart.Set(autoWanted))
            {
                // übrige Einstellungen sind gespeichert; das Fenster bleibt offen, damit man es erneut versuchen kann
                if (Saved != null) Saved(this, EventArgs.Empty);
                SetStatus(Ui.Get(TextId.AutostartFailed), false);
                return;
            }

            if (autoChanged) _autostartLoaded = autoWanted;
            if (Saved != null) Saved(this, EventArgs.Empty);
            // globale Vorgabe: Speichern schließt das Fenster nicht, sondern meldet kurz grün "Gespeichert"
            SetStatus(Ui.Get(TextId.Saved), true);
        }

        /// <summary>Text der Statuszeile links neben den Knöpfen: Fehler rot (bleibt), Erfolg grün (verschwindet nach 4 s).</summary>
        internal bool SaveSucceeded { get { return (_error.Tag as string) == "ok"; } }

        internal void SetStatus(string text, bool ok)
        {
            if (_statusTimer != null) _statusTimer.Stop();
            _error.Tag = ok ? "ok" : "error";
            Palette p = Theme.Current;
            _error.ForeColor = ok ? OkColor(p) : ErrorColor(p);
            _error.Text = text;
            if (ok && text.Length > 0)
            {
                if (_statusTimer == null)
                {
                    _statusTimer = new Timer();
                    _statusTimer.Interval = 4000;
                    _statusTimer.Tick += delegate { _statusTimer.Stop(); if ((_error.Tag as string) == "ok") _error.Text = ""; };
                }
                _statusTimer.Start();
            }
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

        // Feste Größe: am Rand keine Pfeile zum Größe-Ändern anzeigen (Randbereiche als Client-Bereich melden)
        private const int WM_NCHITTEST = 0x0084, HTCLIENT = 1, HTLEFT = 10, HTBOTTOMRIGHT = 17;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST)
            {
                int hit = m.Result.ToInt32();
                if (hit >= HTLEFT && hit <= HTBOTTOMRIGHT) m.Result = (IntPtr)HTCLIENT;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Feste Größe trotz normalem Rahmen
            MinimumSize = Size;
            MaximumSize = Size;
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
            Install.Text = Ui.Get(TextId.UpdateNow);
            Install.Primary = true;
            Page.Text = Ui.Get(TextId.ReleasePage);
            Later.Text = Ui.Get(TextId.Later);
            Install.Size = new Size(S(150), S(32));
            Page.Size = new Size(S(116), S(32));
            Later.Size = new Size(S(80), S(32));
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
                x -= S(8);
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
                        TextRenderer.DrawText(g, Ui.Get(TextId.NewVersion, NewVersion), f, new Rectangle(x, top, room, h1), p.Text, np);
                        TextRenderer.DrawText(g, Ui.Get(TextId.InstalledVersion, Installed), small, new Rectangle(x, top + h1 + S(2), room, h2), p.SubText, np);
                    }
                }
            }
        }
    }
}