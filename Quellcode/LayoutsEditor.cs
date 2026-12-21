// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>
    /// Seite „Layouts“ der Einstellungen (ab 1.101, Idee von Vaso73): Zonen mit gemeinsamen Trennlinien, Schnellzonen damit
    /// verknüpfen. Arbeitet direkt auf den bearbeiteten Einstellungen; gespeichert wird wie überall mit „Speichern“.
    /// </summary>
    internal sealed class LayoutsEditor
    {
        private readonly float _sc;
        private readonly Settings _edit;
        private int _current = -1;
        private bool _loading;

        private readonly ModernButton _pick, _new, _delete, _quick, _splitCol, _splitRow, _remove;
        private readonly TextField _name;
        private readonly LayoutCanvas _canvas;
        private readonly QuickOverview _overview;
        private readonly Label _info, _empty;
        private ContextMenuStrip _menu;

        /// <summary>Höhe der Karte in logischen Einheiten (passt mit Kopfzeile 56 genau auf die Seite).</summary>
        public const int CardHeight = 476;

        public LayoutsEditor(Panel page, Settings edit, float scale, ToolTip tips, int cardX, int cardW)
        {
            _sc = scale;
            _edit = edit;

            // über der Karte: Erklärung links, „Neu“ und „Löschen“ rechts (wie „Standardzonen“ auf der Seite Schnellzonen)
            Label sub = PageUi.MakeLabel(L.T("Trennlinie ziehen, um benachbarte Zonen gemeinsam zu ändern. Zone anklicken, um sie auszuwählen."), 12.5f, false, true, _sc);
            // Knöpfe wie in einer Kartenzeile (32 hoch, mindestens 96, Symbol links; Knopfgröße und Aussehen ab 1.107)
            _delete = MakeButton(page, L.T("Löschen"), Rectangle.Empty);
            _delete.Glyph = "\uE74D"; // Papierkorb
            _new = MakeButton(page, L.T("Neu"), Rectangle.Empty);
            _new.Glyph = "\uE710";    // Plus
            int dw = _delete.PreferredWidth(_sc), nw = _new.PreferredWidth(_sc);
            _delete.Bounds = new Rectangle(cardX + cardW - dw, S(2), dw, S(32));
            _new.Bounds = new Rectangle(_delete.Left - S(10) - nw, S(2), nw, S(32));
            sub.MaximumSize = new Size(Math.Max(S(200), _new.Left - S(24) - S(30)), 0);
            sub.Location = new Point(S(30), 0);
            page.Controls.Add(sub);
            _new.Click += delegate { NewLayout(); };
            _delete.Click += delegate { DeleteLayout(); };

            Card card = new Card();
            card.UiScale = _sc;
            card.Bounds = new Rectangle(cardX, S(56), cardW, S(CardHeight));
            page.Controls.Add(card);

            int pad = S(16), y = pad, innerW = cardW - 2 * pad;
            Font font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);

            // Zeile 1: Layout-Auswahl und Name
            int w1 = TextRenderer.MeasureText(L.T("Layout"), font).Width + S(12);
            Label l1 = MakeText(card, L.T("Layout"), new Rectangle(pad, y, w1, S(32)));
            _pick = MakeButton(card, "", new Rectangle(l1.Right, y, S(230), S(32)));
            _pick.HasDropDown = true;
            _pick.AccessibleRole = AccessibleRole.ButtonDropDown;
            _pick.Click += delegate { ShowLayoutMenu(); };
            int w2 = TextRenderer.MeasureText(L.T("Name"), font).Width + S(12);
            Label l2 = MakeText(card, L.T("Name"), new Rectangle(_pick.Right + S(24), y, w2, S(32)));
            _name = new TextField();
            _name.Font = font;
            _name.MaxLength = 40;
            _name.Bounds = new Rectangle(l2.Right, y, S(230), S(32));
            card.Controls.Add(_name);
            Control box = _name.Controls.Count > 0 ? _name.Controls[0] : null;
            if (box != null) box.TextChanged += delegate { NameChanged(); };
            y += S(32) + S(12);

            // Vorschau mit ziehbaren Trennlinien, rechts daneben die Übersicht der Schnellzonen 1–9;
            // darunter Maße, Zone teilen/entfernen und Schnellzone
            int canvasH = S(CardHeight) - y - S(8 + 22 + 8 + 32) - pad;
            int overviewW = S(200);
            _overview = new QuickOverview(this, _sc);
            _overview.Bounds = new Rectangle(cardW - pad - overviewW, y, overviewW, canvasH);
            card.Controls.Add(_overview);
            if (tips != null) tips.SetToolTip(_overview, L.T("Klick auf eine verknüpfte Schnellzone zeigt ihre Zone im Layout."));
            _canvas = new LayoutCanvas(this, _sc);
            _canvas.Bounds = new Rectangle(pad, y, _overview.Left - S(16) - pad, canvasH);
            card.Controls.Add(_canvas);
            _empty = MakeText(card, L.T("Noch kein Layout. Mit „Neu“ eines anlegen."), _canvas.Bounds);
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Tag = "sub";
            y = _canvas.Bottom + S(8);

            _info = MakeText(card, "", new Rectangle(pad, y, _canvas.Width, S(22)));
            _info.Tag = "sub";
            y += S(22) + S(8);

            int x = pad;
            _splitCol = MakeButton(card, L.T("Spalte teilen"), Rectangle.Empty);
            _splitCol.Glyph = "\uE784"; // senkrechte Striche (Vorschlag, nicht in der festen Liste)
            _splitRow = MakeButton(card, L.T("Zeile teilen"), Rectangle.Empty);
            _splitRow.Glyph = "\uE76F"; // waagerechte Striche (Vorschlag, nicht in der festen Liste)
            _remove = MakeButton(card, L.T("Zone entfernen"), Rectangle.Empty);
            _remove.Glyph = "\uE74D";   // Papierkorb (Entfernen)
            _splitCol.Click += delegate { SplitColumn(); };
            _splitRow.Click += delegate { SplitRow(); };
            _remove.Click += delegate { RemoveZone(); };
            // Schnellzone rechtsbündig in derselben Zeile
            // Auswahl der Schnellzone schmaler (zeigt nur 1–9 bzw. „keine“), damit Teilen/Entfernen mit Text Platz haben
            _quick = MakeButton(card, "", new Rectangle(cardW - pad - S(112), y, S(112), S(32)));
            _quick.HasDropDown = true;
            _quick.AccessibleRole = AccessibleRole.ButtonDropDown;
            _quick.Click += delegate { ShowQuickMenu(); };
            int w3 = TextRenderer.MeasureText(L.T("Schnellzone"), font).Width + S(12);
            MakeText(card, L.T("Schnellzone"), new Rectangle(_quick.Left - w3, y, w3, S(32)));
            // Teilen/Entfernen nach Text breit; reicht der Platz bis „Schnellzone“ nicht (z. B. längere Übersetzung),
            // nur die Symbole zeigen, der Name steht dann im Tooltip
            ModernButton[] zoneButtons = { _splitCol, _splitRow, _remove };
            int room = _quick.Left - w3 - S(12) - pad, need = 2 * S(10);
            foreach (ModernButton b in zoneButtons) need += b.PreferredWidth(_sc);
            bool iconsOnly = need > room;
            foreach (ModernButton b in zoneButtons)
            {
                if (iconsOnly)
                {
                    if (tips != null) tips.SetToolTip(b, b.Text);
                    b.AccessibleName = b.Text;
                    b.Kind = ButtonKind.Icon;
                }
                int bw = iconsOnly ? S(32) : b.PreferredWidth(_sc);
                b.Bounds = new Rectangle(x, y, bw, S(32));
                x += bw + S(10);
            }

            _canvas.SelectionChanged += delegate { UpdateControls(); };
            _canvas.LayoutChanged += delegate { UpdateControls(); };
            page.Disposed += delegate { if (_menu != null) _menu.Dispose(); };
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        /// <summary>Nach dem Laden der Einstellungen (Öffnen, Standardwerte, Import) das erste Layout anzeigen.</summary>
        public void Load()
        {
            ShowLayout(_edit.Layouts.Count > 0 ? 0 : -1);
        }

        /// <summary>Beim Wechsel auf die Seite: Namen der Schnellzonen können sich geändert haben.</summary>
        public void Refresh()
        {
            if (_current >= _edit.Layouts.Count) ShowLayout(_edit.Layouts.Count > 0 ? 0 : -1);
            else UpdateControls();
        }

        internal Settings Edit { get { return _edit; } }
        internal int CurrentIndex { get { return _current; } }
        internal int SelectedZone { get { return Current != null ? _canvas.Selected : -1; } }

        /// <summary>Klick in der Übersicht: Layout und Zone der verknüpften Schnellzone anzeigen.</summary>
        internal void ShowQuickZone(int quick)
        {
            QuickZone z = _edit.Zones[quick];
            if (z.LinkLayout < 0 || z.LinkLayout >= _edit.Layouts.Count) return;
            if (z.LinkLayout != _current) ShowLayout(z.LinkLayout);
            _canvas.Selected = z.LinkZone;
            UpdateControls();
        }

        internal ZoneLayout Current { get { return _current >= 0 && _current < _edit.Layouts.Count ? _edit.Layouts[_current] : null; } }

        /// <summary>Schnellzonen-Nummern (1–9), die mit dieser Zone des aktuellen Layouts verknüpft sind.</summary>
        internal string LinkedText(int zone)
        {
            string s = "";
            for (int i = 0; i < 9 && i < _edit.Zones.Length; i++)
                if (_edit.Zones[i].LinkLayout == _current && _edit.Zones[i].LinkZone == zone) s += (s.Length > 0 ? ", " : "") + (i + 1);
            return s;
        }

        // ------------------------------------------------------------------ Aufbau

        private static Label MakeText(Control parent, string text, Rectangle bounds)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = Theme.UiFont(13.5f * (parent is Card ? ((Card)parent).UiScale : 1f), FontStyle.Regular);
            l.UseMnemonic = false;
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.Bounds = bounds;
            parent.Controls.Add(l);
            return l;
        }

        private static ModernButton MakeButton(Control parent, string text, Rectangle bounds)
        {
            ModernButton b = new ModernButton();
            b.Kind = ButtonKind.Row;
            b.Text = text;
            if (!bounds.IsEmpty) b.Bounds = bounds;
            parent.Controls.Add(b);
            return b;
        }

        private void ShowLayout(int index)
        {
            _current = index;
            _canvas.Selected = Current != null && Current.ZoneCount > 0 ? 0 : -1;
            _loading = true;
            _name.Text = Current != null ? Current.DisplayName : "";
            _loading = false;
            UpdateControls();
        }

        private void UpdateControls()
        {
            ZoneLayout l = Current;
            bool has = l != null;
            _pick.Text = has ? l.DisplayName : L.T("Keine");
            _pick.Enabled = _edit.Layouts.Count > 0;
            _delete.Enabled = has;
            _new.Enabled = _edit.Layouts.Count < ZoneLayout.MaxLayouts;
            _name.Enabled = has;
            _canvas.Visible = has;
            _empty.Visible = !has;

            int zone = has ? _canvas.Selected : -1;
            int c = -1, r = -1;
            bool sel = has && l.Locate(zone, out c, out r);
            if (sel)
            {
                int left, top, right, bottom;
                l.ZoneBounds(zone, out left, out top, out right, out bottom);
                _info.Text = L.F("Zone {0}: links {1} %, oben {2} %, rechts {3} %, unten {4} %", zone + 1, left, top, right, bottom);
            }
            else _info.Text = "";
            _quick.Enabled = sel;
            string linked = sel ? LinkedText(zone) : "";
            _quick.Text = linked.Length > 0 ? linked : L.T("Keine");
            _splitCol.Enabled = sel && l.ColumnCount < ZoneLayout.MaxColumns && l.Cols[c + 1] - l.Cols[c] >= 2 * ZoneLayout.MinSize;
            _splitRow.Enabled = sel && l.Rows[c].Count - 1 < ZoneLayout.MaxRows && l.Rows[c][r + 1] - l.Rows[c][r] >= 2 * ZoneLayout.MinSize;
            _remove.Enabled = sel && l.ZoneCount > 1;
            _canvas.Invalidate();
            _overview.Invalidate();
        }

        private void NameChanged()
        {
            if (_loading || Current == null) return;
            string name = _name.Text.Trim().Replace("|", "/");
            if (name == Current.DisplayName) return; // Standardname in der eingestellten Sprache: deutschen Schlüssel behalten
            Current.Name = name.Length > 0 ? name : L.F("Layout {0}", _current + 1);
            _pick.Text = Current.DisplayName;
            _overview.Invalidate();
        }

        // ------------------------------------------------------------------ Menüs

        private ContextMenuStrip CreateMenu(Control owner)
        {
            if (_menu != null) _menu.Dispose();
            MenuTheme theme = MenuTheme.Current(Theme.IsDark);
            float radius = 8f * _sc;
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new ModernRenderer(theme, _sc, radius);
            Font font = new Font("Segoe UI", 9.5f);
            m.Font = font;
            m.Disposed += delegate { font.Dispose(); };
            m.ShowCheckMargin = false;
            m.ShowItemToolTips = false;
            if (Environment.OSVersion.Version.Build >= 22000) m.DropShadowEnabled = false;
            m.ShowImageMargin = true;
            m.ImageScalingSize = new Size((int)(36 * _sc), (int)(16 * _sc));
            m.Padding = new Padding(0, (int)(4 * _sc), 0, (int)(4 * _sc));
            m.MinimumSize = new Size(owner.Width, 0);
            m.Opened += delegate { MenuHelper.RoundCorners(m, radius); };
            _menu = m;
            return m;
        }

        private GlyphMenuItem MenuItem(ContextMenuStrip menu, string text, bool check, MethodInvoker action)
        {
            GlyphMenuItem item = new GlyphMenuItem(text);
            int pad = (int)(5 * _sc);
            item.Padding = new Padding(0, pad, (int)(8 * _sc), pad);
            item.FixedHeight = TextRenderer.MeasureText("Ag", menu.Font).Height + (int)(8 * _sc);
            item.Image = MenuHelper.Blank((int)(36 * _sc), (int)(16 * _sc));
            item.ImageScaling = ToolStripItemImageScaling.None;
            item.Checked = check;
            item.Click += delegate { action(); };
            menu.Items.Add(item);
            return item;
        }

        private void ShowMenu(ContextMenuStrip menu, Control owner, GlyphMenuItem current)
        {
            menu.Items.Add(new MenuSpacer((int)(4 * _sc))); // Menü ohne Kopf: 4 × Skalierung
            owner.Focus();
            MenuHelper.ShowOnScreen(menu, owner, new Point(owner.Width, owner.Height + S(4)), ToolStripDropDownDirection.BelowLeft);
            if (current != null) current.Select();
        }

        private void ShowLayoutMenu()
        {
            ContextMenuStrip menu = CreateMenu(_pick);
            GlyphMenuItem current = null;
            for (int i = 0; i < _edit.Layouts.Count; i++)
            {
                int index = i;
                GlyphMenuItem item = MenuItem(menu, _edit.Layouts[i].DisplayName, i == _current, delegate { ShowLayout(index); });
                if (item.Checked) current = item;
            }
            ShowMenu(menu, _pick, current);
        }

        private void ShowQuickMenu()
        {
            int zone = _canvas.Selected;
            if (Current == null || zone < 0) return;
            ContextMenuStrip menu = CreateMenu(_quick);
            bool none = LinkedText(zone).Length == 0;
            GlyphMenuItem current = MenuItem(menu, L.T("Keine"), none, delegate { Unlink(zone); });
            if (!none) current = null;
            for (int i = 0; i < 9 && i < _edit.Zones.Length; i++)
            {
                int q = i;
                QuickZone z = _edit.Zones[i];
                bool linked = z.LinkLayout == _current && z.LinkZone == zone;
                GlyphMenuItem item = MenuItem(menu, (i + 1) + " – " + z.DisplayName(i), linked, delegate { ToggleLink(q, zone); });
                if (linked && current == null) current = item;
            }
            ShowMenu(menu, _quick, current);
        }

        // ------------------------------------------------------------------ Verknüpfungen

        /// <summary>Verknüpfung aufheben; die Schnellzone behält die aktuellen Maße ihrer Zone.</summary>
        private void Release(QuickZone z)
        {
            if (z.LinkLayout >= 0 && z.LinkLayout < _edit.Layouts.Count && z.LinkZone >= 0 && z.LinkZone < _edit.Layouts[z.LinkLayout].ZoneCount)
            {
                int l, t, r, b;
                _edit.Layouts[z.LinkLayout].ZoneBounds(z.LinkZone, out l, out t, out r, out b);
                z.Left = l; z.Top = t; z.Right = r; z.Bottom = b;
            }
            z.LinkLayout = z.LinkZone = -1;
        }

        private void Unlink(int zone)
        {
            foreach (QuickZone z in _edit.Zones)
                if (z.LinkLayout == _current && z.LinkZone == zone) Release(z);
            UpdateControls();
        }

        /// <summary>Schnellzone mit der Zone verknüpfen; war sie es schon, wird die Verknüpfung aufgehoben.</summary>
        private void ToggleLink(int quick, int zone)
        {
            QuickZone z = _edit.Zones[quick];
            if (z.LinkLayout == _current && z.LinkZone == zone) Release(z);
            else
            {
                // eine Schnellzone hat höchstens eine Verknüpfung: eine bisherige geht hiermit auf die neue Zone über
                z.LinkLayout = _current;
                z.LinkZone = zone;
            }
            UpdateControls();
        }

        /// <summary>
        /// Nach einer Änderung der Zonenzahl: Verknüpfungen über den Mittelpunkt der bisherigen Zone neu zuordnen
        /// (eine entfernte Zone gibt ihre Verknüpfung an die Zone weiter, die ihren Platz übernimmt).
        /// </summary>
        private void Remap(ZoneLayout before, ZoneLayout after)
        {
            foreach (QuickZone q in _edit.Zones)
            {
                if (q.LinkLayout != _current) continue;
                int l, t, r, b;
                before.ZoneBounds(q.LinkZone, out l, out t, out r, out b);
                int z = after.ZoneAt((l + r) / 2f, (t + b) / 2f);
                if (z >= 0) q.LinkZone = z;
                else { q.Left = l; q.Top = t; q.Right = r; q.Bottom = b; q.LinkLayout = q.LinkZone = -1; }
            }
        }

        // ------------------------------------------------------------------ Layouts

        private void NewLayout()
        {
            if (_edit.Layouts.Count >= ZoneLayout.MaxLayouts) return;
            _edit.Layouts.Add(ZoneLayout.Create(L.F("Layout {0}", _edit.Layouts.Count + 1), 0, 50, 100));
            ShowLayout(_edit.Layouts.Count - 1);
            _name.Focus();
        }

        private void DeleteLayout()
        {
            if (Current == null) return;
            if (MessageBox.Show(_canvas.FindForm(), L.F("Layout „{0}“ löschen?\n\nVerknüpfte Schnellzonen behalten ihre aktuellen Werte.", Current.DisplayName), AppInfo.Name, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            foreach (QuickZone z in _edit.Zones)
            {
                if (z.LinkLayout == _current) Release(z);                  // verknüpfte Schnellzonen behalten ihre Werte
                else if (z.LinkLayout > _current) z.LinkLayout--;          // spätere Layouts rücken nach
            }
            _edit.Layouts.RemoveAt(_current);
            ShowLayout(Math.Min(_current, _edit.Layouts.Count - 1));
        }

        private void SplitColumn()
        {
            ZoneLayout l = Current;
            int c, r;
            if (l == null || !l.Locate(_canvas.Selected, out c, out r) || !_splitCol.Enabled) return;
            ZoneLayout before = l.Clone();
            l.Cols.Insert(c + 1, (l.Cols[c] + l.Cols[c + 1]) / 2);
            l.Rows.Insert(c + 1, new List<int>(l.Rows[c])); // rechte Hälfte übernimmt die Zeilen
            Remap(before, l);
            _canvas.Selected = l.IndexOf(c, r);
            UpdateControls();
        }

        private void SplitRow()
        {
            ZoneLayout l = Current;
            int c, r;
            if (l == null || !l.Locate(_canvas.Selected, out c, out r) || !_splitRow.Enabled) return;
            ZoneLayout before = l.Clone();
            List<int> rows = l.Rows[c];
            rows.Insert(r + 1, (rows[r] + rows[r + 1]) / 2);
            Remap(before, l);
            _canvas.Selected = l.IndexOf(c, r);
            UpdateControls();
        }

        private void RemoveZone()
        {
            ZoneLayout l = Current;
            int c, r;
            if (l == null || l.ZoneCount <= 1 || !l.Locate(_canvas.Selected, out c, out r)) return;
            ZoneLayout before = l.Clone();
            List<int> rows = l.Rows[c];
            if (rows.Count > 2)
            {
                // mit der Zone darunter zusammenlegen (die unterste mit der darüber)
                rows.RemoveAt(r + 1 < rows.Count - 1 ? r + 1 : r);
                r = Math.Min(r, rows.Count - 2);
            }
            else
            {
                // einzige Zone der Spalte: Spalte entfernen, die rechte Nachbarspalte (bzw. linke) wird breiter
                l.Cols.RemoveAt(c + 1 < l.Cols.Count - 1 ? c + 1 : c);
                l.Rows.RemoveAt(c);
                if (c >= l.ColumnCount) c = l.ColumnCount - 1;
                r = 0;
            }
            Remap(before, l);
            _canvas.Selected = l.IndexOf(c, r);
            UpdateControls();
        }
    }

    /// <summary>
    /// Übersicht der Schnellzonen 1–9 neben der Vorschau: Name und woher die Werte kommen (Layout und Zone oder eigene
    /// Werte). Zeilen der gewählten Zone sind hervorgehoben; Klick auf eine verknüpfte Zeile zeigt deren Zone.
    /// </summary>
    internal sealed class QuickOverview : Control
    {
        private readonly LayoutsEditor _owner;
        private readonly float _sc;
        private int _hover = -1;

        public QuickOverview(LayoutsEditor owner, float scale)
        {
            _owner = owner;
            _sc = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        private int HeaderH { get { return (int)(26 * _sc); } }
        private int RowH { get { return Math.Max(1, (Height - HeaderH) / 9); } }

        private int RowAt(Point pt)
        {
            if (pt.Y < HeaderH) return -1;
            int r = (pt.Y - HeaderH) / RowH;
            return r >= 0 && r < 9 ? r : -1;
        }

        private bool Linked(int row)
        {
            Settings e = _owner.Edit;
            return row >= 0 && row < e.Zones.Length && e.Zones[row].LinkLayout >= 0 && e.Zones[row].LinkLayout < e.Layouts.Count;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int r = RowAt(e.Location);
            if (!Linked(r)) r = -1;
            Cursor = r >= 0 ? Cursors.Hand : Cursors.Default;
            if (r != _hover) { _hover = r; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover >= 0) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int r = RowAt(e.Location);
            if (e.Button == MouseButtons.Left && Linked(r)) _owner.ShowQuickZone(r);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = Theme.Current;
            g.Clear(BackColor); // Kartenfarbe (ApplyTheme)
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Settings edit = _owner.Edit;
            int rowH = RowH, pad = (int)(8 * _sc);

            using (Font head = Theme.UiFont(12.5f * _sc, FontStyle.Bold))
            using (Font name = Theme.UiFont(12.5f * _sc, FontStyle.Regular))
            using (Font nr = Theme.UiFont(12.5f * _sc, FontStyle.Bold))
            using (Font small = Theme.UiFont(11f * _sc, FontStyle.Regular))
            {
                TextRenderer.DrawText(g, L.T("Schnellzonen"), head, new Rectangle(pad, 0, Width - pad, HeaderH), p.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                int nrW = (int)(20 * _sc);
                for (int i = 0; i < 9 && i < edit.Zones.Length; i++)
                {
                    QuickZone z = edit.Zones[i];
                    Rectangle row = new Rectangle(0, HeaderH + i * rowH, Width - 1, rowH);
                    bool linked = Linked(i);
                    bool current = linked && z.LinkLayout == _owner.CurrentIndex && z.LinkZone == _owner.SelectedZone;
                    if (current || i == _hover)
                    {
                        Color fill = current ? Theme.Blend(p.Input, Theme.Accent, p.Dark ? 0.35f : 0.22f) : Theme.Blend(BackColor, p.Text, 0.06f);
                        using (GraphicsPath path = Theme.RoundRect(new RectangleF(row.X + 0.5f, row.Y + 1.5f, row.Width - 1, row.Height - 3), 4f * _sc))
                        using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                    }
                    int line = name.Height;
                    int top = row.Y + (rowH - line - small.Height) / 2;
                    TextRenderer.DrawText(g, (i + 1).ToString(), nr, new Rectangle(pad, top, nrW, line), p.Text,
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, z.DisplayName(i), name, new Rectangle(pad + nrW, top, Width - pad * 2 - nrW, line), p.Text,
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    string from = linked
                        ? L.F("{0}, Zone {1}", edit.Layouts[z.LinkLayout].DisplayName, z.LinkZone + 1)
                        : L.T("eigene Werte");
                    TextRenderer.DrawText(g, from, small, new Rectangle(pad + nrW, top + line, Width - pad * 2 - nrW, small.Height + 2),
                        linked ? p.SubText : Theme.Blend(BackColor, p.SubText, 0.7f), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                }
            }
        }
    }

    /// <summary>
    /// Vorschau eines Layouts: Zonen anklicken wählt sie aus, senkrechte Trennlinien verschieben ganze Spalten,
    /// waagrechte die Zeilen einer Spalte (in 1-%-Schritten, mindestens 5 % je Zone).
    /// </summary>
    internal sealed class LayoutCanvas : Control
    {
        private readonly LayoutsEditor _owner;
        private readonly float _sc;
        private int _dragCol = -1;              // Index in Cols (senkrechte Trennlinie)
        private int _dragRowCol = -1, _dragRow = -1; // Spalte und Index in Rows[col] (waagrechte Trennlinie)
        public int Selected = -1;

        public event EventHandler SelectionChanged;
        public event EventHandler LayoutChanged;

        public LayoutCanvas(LayoutsEditor owner, float scale)
        {
            _owner = owner;
            _sc = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }

        private float K { get { return _sc; } }

        private RectangleF Area
        {
            get
            {
                float pad = 6f * K;
                return new RectangleF(pad, pad, Width - 2 * pad, Height - 2 * pad);
            }
        }

        private float X(int percent) { RectangleF a = Area; return a.Left + a.Width * percent / 100f; }
        private float Y(int percent) { RectangleF a = Area; return a.Top + a.Height * percent / 100f; }

        private int PercentX(int x) { RectangleF a = Area; return (int)Math.Round((x - a.Left) * 100f / a.Width); }
        private int PercentY(int y) { RectangleF a = Area; return (int)Math.Round((y - a.Top) * 100f / a.Height); }

        /// <summary>Trennlinie unter der Maus: true und die Indizes, sonst false.</summary>
        private bool HitDivider(Point pt, out int col, out int rowCol, out int row)
        {
            col = rowCol = row = -1;
            ZoneLayout l = _owner.Current;
            if (l == null) return false;
            float tol = 5f * K;
            for (int c = 1; c < l.Cols.Count - 1; c++)
                if (Math.Abs(pt.X - X(l.Cols[c])) <= tol) { col = c; return true; }
            for (int c = 0; c < l.ColumnCount; c++)
            {
                if (pt.X < X(l.Cols[c]) || pt.X > X(l.Cols[c + 1])) continue;
                List<int> rows = l.Rows[c];
                for (int r = 1; r < rows.Count - 1; r++)
                    if (Math.Abs(pt.Y - Y(rows[r])) <= tol) { rowCol = c; row = r; return true; }
            }
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int col, rowCol, row;
            if (HitDivider(e.Location, out col, out rowCol, out row))
            {
                _dragCol = col; _dragRowCol = rowCol; _dragRow = row;
                Capture = true;
                return;
            }
            ZoneLayout l = _owner.Current;
            if (l == null) return;
            RectangleF a = Area;
            int z = l.ZoneAt((e.X - a.Left) * 100f / a.Width, (e.Y - a.Top) * 100f / a.Height);
            if (z >= 0 && z != Selected)
            {
                Selected = z;
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            ZoneLayout l = _owner.Current;
            if (l == null) return;
            if (_dragCol > 0)
            {
                int v = Math.Max(l.Cols[_dragCol - 1] + ZoneLayout.MinSize, Math.Min(l.Cols[_dragCol + 1] - ZoneLayout.MinSize, PercentX(e.X)));
                if (v != l.Cols[_dragCol]) { l.Cols[_dragCol] = v; Changed(); }
                return;
            }
            if (_dragRow > 0)
            {
                List<int> rows = l.Rows[_dragRowCol];
                int v = Math.Max(rows[_dragRow - 1] + ZoneLayout.MinSize, Math.Min(rows[_dragRow + 1] - ZoneLayout.MinSize, PercentY(e.Y)));
                if (v != rows[_dragRow]) { rows[_dragRow] = v; Changed(); }
                return;
            }
            int col, rowCol, row;
            Cursor = HitDivider(e.Location, out col, out rowCol, out row) ? (col > 0 ? Cursors.VSplit : Cursors.HSplit) : Cursors.Hand;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragCol = _dragRowCol = _dragRow = -1;
            Capture = false;
        }

        private void Changed()
        {
            Invalidate();
            if (LayoutChanged != null) LayoutChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = Theme.Current;
            g.Clear(BackColor); // Kartenfarbe (ApplyTheme)
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float k = K;

            // Bildschirm
            using (GraphicsPath screen = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 6f * k))
            {
                using (SolidBrush b = new SolidBrush(p.Back)) g.FillPath(b, screen);
                using (Pen pen = new Pen(p.CardBorder)) g.DrawPath(pen, screen);
            }

            ZoneLayout l = _owner.Current;
            if (l == null) return;
            float gap = 2.5f * k;
            using (Font big = Theme.UiFont(18f * k, FontStyle.Bold))
            using (Font small = Theme.UiFont(11.5f * k, FontStyle.Regular))
            {
                for (int z = 0; z < l.ZoneCount; z++)
                {
                    int left, top, right, bottom;
                    l.ZoneBounds(z, out left, out top, out right, out bottom);
                    RectangleF r = RectangleF.FromLTRB(X(left) + gap, Y(top) + gap, X(right) - gap, Y(bottom) - gap);
                    bool sel = z == Selected;
                    Color fill = sel ? Theme.Blend(p.Input, Theme.Accent, p.Dark ? 0.35f : 0.22f) : p.Input;
                    using (GraphicsPath path = Theme.RoundRect(r, 4f * k))
                    {
                        using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                        using (Pen pen = new Pen(sel ? Theme.Accent : p.InputBorder, sel ? 2f * k : 1f)) g.DrawPath(pen, path);
                    }
                    Rectangle box = Rectangle.Round(r);
                    string links = _owner.LinkedText(z);
                    Size ns = TextRenderer.MeasureText((z + 1).ToString(), big);
                    int textTop = box.Top + (box.Height - ns.Height - (links.Length > 0 ? small.Height : 0)) / 2;
                    TextRenderer.DrawText(g, (z + 1).ToString(), big, new Rectangle(box.Left, textTop, box.Width, ns.Height), p.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    if (links.Length > 0)
                        TextRenderer.DrawText(g, "⌨ " + links, small, new Rectangle(box.Left, textTop + ns.Height, box.Width, small.Height + 2),
                            sel ? p.Text : p.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }
            }
        }
    }
}