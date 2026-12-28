// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Basis für selbst gezeichnete Steuerelemente.</summary>
    internal abstract class ModernControl : Control
    {
        protected bool Hover;
        protected bool Pressed;

        protected ModernControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Cursor = Cursors.Hand;
        }

        protected float UiFactor
        {
            get { return Height / (float)BaseHeight; }
        }

        protected abstract int BaseHeight { get; }

        protected Graphics Prepare(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            return g;
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>Ein-/Aus-Schalter im Windows-11-Stil.</summary>
    internal sealed class ToggleSwitch : ModernControl
    {
        private bool _checked;
        private float _pos;
        private readonly Timer _anim;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            _anim = new Timer();
            _anim.Interval = 12;
            _anim.Tick += delegate
            {
                float target = _checked ? 1f : 0f;
                _pos += (target - _pos) * 0.35f;
                if (Math.Abs(target - _pos) < 0.02f) { _pos = target; _anim.Stop(); }
                Invalidate();
            };
            TabStop = true;
        }

        protected override int BaseHeight { get { return 22; } }

        [DefaultValue(false)]
        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                if (IsHandleCreated && Visible) _anim.Start();
                else _pos = value ? 1f : 0f;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            Focus();
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF track = new RectangleF(1f * sc, 1f * sc, Width - 2f * sc - 1, Height - 2f * sc - 1);
            float r = track.Height / 2f;
            Color accent = Enabled ? Theme.Accent : p.ToggleOff;

            using (GraphicsPath path = Theme.RoundRect(track, r))
            {
                Color offFill = Hover ? p.Hover : p.Input;
                Color fill = Theme.Blend(offFill, accent, _pos);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                if (_pos < 0.99f)
                {
                    using (Pen pen = new Pen(Theme.WithAlpha(p.ToggleOff, (int)(255 * (1 - _pos))), Math.Max(1f, sc)))
                        g.DrawPath(pen, path);
                }
            }

            float knobOff = track.Height * 0.5f;
            float knobOn = track.Height * 0.64f;
            if (Pressed) { knobOff *= 1.1f; knobOn *= 1.05f; }
            float knob = knobOff + (knobOn - knobOff) * _pos;
            float minX = track.X + track.Height / 2f;
            float maxX = track.Right - track.Height / 2f;
            float cx = minX + (maxX - minX) * _pos;
            float cy = track.Y + track.Height / 2f;
            Color knobColor = Theme.Blend(p.ToggleOff, Theme.ContrastText(accent), _pos);
            using (SolidBrush b = new SolidBrush(knobColor))
                g.FillEllipse(b, cx - knob / 2f, cy - knob / 2f, knob, knob);

            if (Focused && ShowFocusCues)
            {
                using (GraphicsPath path = Theme.RoundRect(RectangleF.Inflate(track, -0.5f, -0.5f), r))
                using (Pen pen = new Pen(Theme.WithAlpha(p.Text, 90), 1f) { DashStyle = DashStyle.Dot })
                    g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Textfeld im Stil der übrigen Eingaben: abgerundeter Rahmen, Innenabstand, Akzent bei Fokus.</summary>
    internal sealed class TextField : ModernControl
    {
        private readonly TextBox _box;

        public TextField()
        {
            Cursor = Cursors.IBeam;
            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.GotFocus += delegate { Invalidate(); };
            _box.LostFocus += delegate { Invalidate(); };
            Controls.Add(_box);
        }

        protected override int BaseHeight { get { return 32; } }

        public override string Text
        {
            get { return _box.Text; }
            set { _box.Text = value; }
        }

        public int MaxLength
        {
            get { return _box.MaxLength; }
            set { _box.MaxLength = value; }
        }

        public override Font Font
        {
            get { return base.Font; }
            set { base.Font = value; _box.Font = value; LayoutBox(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _box.Focus();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _box.Focus();
        }

        private void LayoutBox()
        {
            int padX = (int)Math.Round(10f * UiFactor);
            int h = _box.PreferredHeight;
            _box.Bounds = new Rectangle(padX, Math.Max(1, (Height - h) / 2), Math.Max(10, Width - padX * 2), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            if (_box.BackColor != p.Input) _box.BackColor = p.Input;
            if (_box.ForeColor != p.Text) _box.ForeColor = p.Text;
            bool focus = _box.Focused;
            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(box, 5f * sc))
            {
                using (SolidBrush b = new SolidBrush(p.Input)) g.FillPath(b, path);
                using (Pen pen = new Pen(focus ? Theme.Accent : p.InputBorder, focus ? 1.5f * sc : 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>
    /// Zahleneingabe mit − und + (Mausrad und Pfeiltasten funktionieren auch). Ab 1.101 lassen sich die Ziffern auch direkt
    /// tippen: Enter, Tab oder ein Klick woanders übernimmt (auf Minimum/Maximum begrenzt), Esc verwirft die Eingabe.
    /// Ab 1.121 sichtbar: Ein Klick auf die Zahl oder Tab markiert sie, die erste Ziffer ersetzt sie; unter der Maus ist
    /// die Mitte leicht hervorgehoben.
    /// </summary>
    internal sealed class Stepper : ModernControl
    {
        private int _value;
        private string _typed; // gerade getippte Ziffern (null = keine Eingabe)
        private int _min;
        private int _max = 100;
        private bool _selected; // Zahl markiert: die erste Ziffer ersetzt sie (nur mit Fokus sichtbar)
        private int _hoverPart; // -1 minus, 0 mitte, 1 plus
        private readonly Timer _repeat;
        private int _repeatDir;
        public event EventHandler ValueChanged;

        public Stepper()
        {
            _repeat = new Timer();
            _repeat.Tick += delegate
            {
                _repeat.Interval = 60;
                Value += _repeatDir;
            };
            TabStop = true;
        }

        protected override int BaseHeight { get { return 32; } }

        public int Minimum { get { return _min; } set { _min = value; Value = _value; } }
        public int Maximum { get { return _max; } set { _max = value; Value = _value; } }
        public string Suffix { get; set; }

        public int Value
        {
            get { return _value; }
            set
            {
                if (_typed != null) { _typed = null; Invalidate(); } // von außen gesetzt: laufende Eingabe verwerfen
                int v = Math.Max(_min, Math.Min(_max, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private int PartAt(int x)
        {
            int btn = Height;
            if (x < btn) return -1;
            if (x > Width - btn) return 1;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int p = PartAt(e.X);
            if (p != _hoverPart) { _hoverPart = p; Invalidate(); }
            Cursor = p == 0 ? Cursors.IBeam : Cursors.Hand;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverPart = 0;
            _repeat.Stop();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left)
            {
                int p = PartAt(e.X);
                _selected = p == 0;
                Invalidate();
                if (p != 0)
                {
                    Commit();
                    _repeatDir = p;
                    Value += p;
                    _repeat.Interval = 400;
                    _repeat.Start();
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _repeat.Stop();
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Commit();
            Value += e.Delta > 0 ? 1 : -1;
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        /// <summary>Getippte Ziffern übernehmen (begrenzt auf Minimum/Maximum).</summary>
        public void Commit()
        {
            if (_typed == null) return;
            string t = _typed;
            _typed = null;
            int v;
            if (t.Length > 0 && int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out v)) Value = v;
            Invalidate();
        }

        private void CancelTyping()
        {
            if (_typed == null) return;
            _typed = null;
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // während der Eingabe: Enter übernimmt, Esc verwirft – erst der nächste Druck speichert bzw. schließt das Fenster
            if (_typed != null && keyData == Keys.Enter) { Commit(); return true; }
            if (_typed != null && keyData == Keys.Escape) { CancelTyping(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (e.KeyChar >= '0' && e.KeyChar <= '9')
            {
                int digits = Math.Max(1, Math.Max(_max, Math.Abs(_min)).ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
                string t = _typed ?? "";
                if (t.Length < digits) _typed = t + e.KeyChar;
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyChar == '\b')
            {
                // markiert: ganze Zahl löschen, sonst die letzte Ziffer
                if (_typed == null) _typed = _selected ? "" : _value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _typed = _typed.Length > 0 ? _typed.Substring(0, _typed.Length - 1) : "";
                Invalidate();
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            // mit Tab angesprungen: Zahl markieren; bei einem Klick entscheidet OnMouseDown (nicht bei − und +)
            if (MouseButtons == MouseButtons.None) _selected = true;
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Commit();
            _selected = false;
            base.OnLostFocus(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Left || e.KeyCode == Keys.Right ||
                e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown) Commit();
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Right) { Value++; e.Handled = true; }
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Left) { Value--; e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Value += 10; e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Value -= 10; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float r = 5f * sc;
            using (GraphicsPath path = Theme.RoundRect(box, r))
            {
                using (SolidBrush b = new SolidBrush(p.Input)) g.FillPath(b, path);
                Color border = Focused ? Theme.Accent : p.InputBorder;
                using (Pen pen = new Pen(border, Focused ? 1.5f * sc : 1f)) g.DrawPath(pen, path);
            }

            float btn = Height;
            DrawButton(g, new RectangleF(3f * sc, 3f * sc, btn - 6f * sc, Height - 6f * sc), false, _hoverPart == -1 && Hover, _value <= _min, p, sc);
            DrawButton(g, new RectangleF(Width - btn + 3f * sc, 3f * sc, btn - 6f * sc, Height - 6f * sc), true, _hoverPart == 1 && Hover, _value >= _max, p, sc);

            if (Hover && Enabled && _hoverPart == 0 && _typed == null)
            {
                // unter der Maus: die Zahl ist ein Eingabefeld
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(btn, 3f * sc, Width - 2 * btn, Height - 6f * sc), 4f * sc))
                using (SolidBrush b = new SolidBrush(p.Hover)) g.FillPath(b, path);
            }

            string digits = _typed ?? _value.ToString();
            string text = digits + (string.IsNullOrEmpty(Suffix) ? "" : " " + Suffix);
            using (Font f = Theme.UiFont(14f * sc, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(p.Text))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                RectangleF area = new RectangleF(btn, 0, Width - 2 * btn, Height);
                if (_selected && _typed == null && Focused && Enabled)
                {
                    // Zahl markiert (ohne Einheit)
                    float tw = g.MeasureString(digits, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float full = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float h = f.GetHeight(g);
                    RectangleF mark = new RectangleF(area.X + (area.Width - full) / 2f - 3f * sc, (Height - h) / 2f, tw + 6f * sc, h);
                    using (GraphicsPath path = Theme.RoundRect(mark, 3f * sc))
                    using (SolidBrush m = new SolidBrush(Theme.WithAlpha(Theme.Accent, 90))) g.FillPath(m, path);
                }
                g.DrawString(text, f, b, area, sf);
                if (_typed != null)
                {
                    // Eingabe läuft: Schreibmarke hinter den getippten Ziffern
                    float tw = _typed.Length > 0 ? g.MeasureString(_typed, f, PointF.Empty, StringFormat.GenericTypographic).Width : 0f;
                    float full = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float x = area.X + (area.Width - full) / 2f + tw + 1.5f * sc;
                    float h = f.GetHeight(g);
                    using (Pen caret = new Pen(Theme.Accent, 1.5f * sc))
                        g.DrawLine(caret, x, Height / 2f - h / 2f + 2f * sc, x, Height / 2f + h / 2f - 2f * sc);
                }
            }
        }

        private static void DrawButton(Graphics g, RectangleF r, bool plus, bool hover, bool disabled, Palette p, float sc)
        {
            if (hover && !disabled)
            {
                using (GraphicsPath path = Theme.RoundRect(r, 4f * sc))
                using (SolidBrush b = new SolidBrush(p.Hover)) g.FillPath(b, path);
            }
            Color c = disabled ? Theme.WithAlpha(p.SubText, 90) : p.Text;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, len = 5f * sc;
            using (Pen pen = new Pen(c, 1.6f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, cx - len, cy, cx + len, cy);
                if (plus) g.DrawLine(pen, cx, cy - len, cx, cy + len);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _repeat.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Schieberegler.</summary>
    internal sealed class Slider : ModernControl
    {
        private int _value;
        private int _min;
        private int _max = 100;
        private bool _drag;
        public event EventHandler ValueChanged;

        public Slider() { TabStop = true; }

        protected override int BaseHeight { get { return 24; } }

        public int Minimum { get { return _min; } set { _min = value; Invalidate(); } }
        public int Maximum { get { return _max; } set { _max = value; Invalidate(); } }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(_min, Math.Min(_max, value));
                if (v == _value) return;
                _value = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private float TrackLeft { get { return Height / 2f; } }
        private float TrackRight { get { return Width - Height / 2f; } }

        private void SetFromX(int x)
        {
            float t = (x - TrackLeft) / Math.Max(1f, TrackRight - TrackLeft);
            t = Math.Max(0f, Math.Min(1f, t));
            Value = (int)Math.Round(_min + t * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left) { _drag = true; SetFromX(e.X); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag) SetFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _drag = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Value += e.Delta > 0 ? 5 : -5;
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value++; e.Handled = true; }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value--; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            float cy = Height / 2f;
            float th = 4f * sc;
            float t = _max > _min ? (_value - _min) / (float)(_max - _min) : 0f;
            float x = TrackLeft + (TrackRight - TrackLeft) * t;

            using (GraphicsPath path = Theme.RoundRect(new RectangleF(TrackLeft, cy - th / 2f, TrackRight - TrackLeft, th), th / 2f))
            using (SolidBrush b = new SolidBrush(p.InputBorder)) g.FillPath(b, path);
            if (x > TrackLeft + 0.5f)
            {
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(TrackLeft, cy - th / 2f, x - TrackLeft, th), th / 2f))
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            }

            float outer = 20f * sc;
            float inner = (Hover || _drag ? 12f : 10f) * sc;
            if (_drag) inner = 9f * sc;
            using (SolidBrush b = new SolidBrush(p.Input)) g.FillEllipse(b, x - outer / 2f, cy - outer / 2f, outer, outer);
            using (Pen pen = new Pen(p.InputBorder, 1f)) g.DrawEllipse(pen, x - outer / 2f, cy - outer / 2f, outer, outer);
            using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, x - inner / 2f, cy - inner / 2f, inner, inner);
        }
    }

    /// <summary>Feld zum Zuweisen einer Taste: anklicken, dann gewünschte Taste drücken (Esc bricht ab).</summary>
    internal sealed class HotkeyBox : ModernControl
    {
        private int _key = 0x20;
        private bool _capturing;
        public event EventHandler KeyChanged;

        public HotkeyBox() { TabStop = true; }

        protected override int BaseHeight { get { return 32; } }

        public int Key
        {
            get { return _key; }
            set { _key = value; Invalidate(); }
        }

        public bool Capturing
        {
            get { return _capturing; }
        }

        private void StartCapture()
        {
            if (!Enabled) return;
            Focus();
            _capturing = true;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            if (_capturing) { _capturing = false; Invalidate(); }
            else StartCapture();
            base.OnClick(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _capturing = false;
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled) _capturing = false;
            base.OnEnabledChanged(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (_capturing)
            {
                if (code == Keys.Escape)
                {
                    _capturing = false;
                    Invalidate();
                    return true;
                }
                int vk = (int)code;
                if (vk > 6)
                {
                    _key = vk;
                    _capturing = false;
                    Invalidate();
                    if (KeyChanged != null) KeyChanged(this, EventArgs.Empty);
                }
                return true;
            }
            if (Focused && (code == Keys.Enter || code == Keys.Space) && (keyData & Keys.Modifiers) == Keys.None)
            {
                StartCapture();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(box, 5f * sc))
            {
                Color fill = !Enabled ? p.Card : (Hover && !_capturing ? p.Hover : p.Input);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                Color border = _capturing ? Theme.Accent : (Focused ? Theme.Blend(p.InputBorder, Theme.Accent, 0.5f) : p.InputBorder);
                using (Pen pen = new Pen(border, _capturing ? 2f * sc : 1f)) g.DrawPath(pen, path);
            }

            string text = _capturing ? L.T("Taste drücken …") : KeyNames.Get(_key);
            Color tc = !Enabled ? Theme.WithAlpha(p.SubText, 120) : (_capturing ? Theme.Accent : p.Text);
            using (Font f = Theme.UiFont(13.5f * sc, _capturing ? FontStyle.Regular : FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(tc))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, f, b, new RectangleF(6f * sc, 0, Width - 12f * sc, Height), sf);
        }
    }

    /// <summary>Flache Schaltfläche, optional in Akzentfarbe.</summary>
    /// <summary>Knopfarten nach „Einstellungsseiten › Knopfgröße und Aussehen“ (ab 1.107).</summary>
    internal enum ButtonKind
    {
        /// <summary>Knopfpaar unter Karten und in Dialogen, Rückfragen: 120 × 36, 10,5 pt halbfett, 16 Rand.</summary>
        Footer,
        /// <summary>Knopf in einer Kartenzeile, Hinweisleiste, Info-Fenster: 32 hoch, mindestens 96, 12 Rand, 10 pt.</summary>
        Row,
        /// <summary>Symbolknopf ohne Text (Tooltip mit dem Namen): quadratisch, Symbol 16 × 16 in der Mitte.</summary>
        Icon
    }

    /// <summary>
    /// Zeichnen und Maße der Knöpfe (Regel „Knopfgröße und Aussehen“ vom 21.12.2026, Referenz Monitor Dimmer 2.108 und
    /// RDP Pilot 1.81): Ecken 4, Segoe UI Variable Text halbfett, Primärknopf in der Akzentfarbe mit weißem Text,
    /// Sekundärknopf weiß (dunkel: Kartenfarbe) mit dünnem Rand; Symbol aus Segoe Fluent Icons 12 pt in einem Feld
    /// 16 × 16, senkrecht genau auf der Knopfmitte, 8 Abstand zum Text, Symbol und Text zusammen waagerecht mittig.
    /// </summary>
    internal static class ButtonStyle
    {
        public const int FooterHeight = 36, RowHeight = 32, FooterMinWidth = 120, RowMinWidth = 96;

        public static float FontPixels(ButtonKind kind)
        {
            return kind == ButtonKind.Row ? 13.33f : 14f; // 10 pt bzw. 10,5 pt
        }

        public static Font TextFont(ButtonKind kind, float sc)
        {
            return Theme.UiFont(FontPixels(kind) * sc, FontStyle.Bold); // Bold = halbfett (Semibold), siehe Theme.UiFont
        }

        /// <summary>Breite nach Text: Rand je Seite (Footer 16, Row 12), Symbol 16 + 8, mindestens minWidth (bei 100 %).</summary>
        public static int PreferredWidth(string text, string glyph, ButtonKind kind, float sc, int minWidth, bool dropDown)
        {
            if (kind == ButtonKind.Icon) return (int)Math.Round(RowHeight * sc);
            float pad = kind == ButtonKind.Row ? 12f : 16f;
            int tw = 0;
            if (!string.IsNullOrEmpty(text))
                using (Font f = TextFont(kind, sc))
                    tw = TextRenderer.MeasureText(text, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            float w = tw + 2 * pad * sc;
            if (!string.IsNullOrEmpty(glyph)) w += (16f + (tw > 0 ? 8f : 0f)) * sc;
            if (dropDown) w += 22f * sc;
            return Math.Max((int)Math.Round(minWidth * sc), (int)Math.Ceiling(w));
        }

        public static void Paint(Graphics g, Size size, string text, string glyph, ButtonKind kind, float sc, bool primary,
                                 bool enabled, bool hover, bool pressed, bool focusRing, bool dropDown, bool danger, Palette p)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF r = new RectangleF(0.5f, 0.5f, size.Width - 1.5f, size.Height - 1.5f);
            Color fill, border, fore;
            if (primary)
            {
                Color baseColor = danger ? Color.FromArgb(196, 43, 28) : Theme.Accent;
                fill = !enabled ? Theme.Blend(p.Back, baseColor, 0.45f)
                     : pressed ? Theme.Blend(baseColor, p.Dark ? Color.Black : Color.White, 0.18f)
                     : hover ? Theme.Blend(baseColor, p.Dark ? Color.White : Color.Black, 0.10f)
                     : baseColor;
                border = fill;
                fore = Color.White;
            }
            else
            {
                Color card = p.Dark ? p.Card : Color.White;
                fill = !enabled ? card
                     : pressed ? Theme.Blend(card, p.Dark ? Color.White : Color.Black, 0.08f)
                     : hover ? Theme.Blend(card, p.Dark ? Color.White : Color.Black, 0.04f)
                     : card;
                border = p.InputBorder;
                fore = !enabled ? p.SubText : danger ? (p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28)) : p.Text;
            }
            using (GraphicsPath path = Theme.RoundRect(r, 4f * sc))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen pen = new Pen(focusRing ? p.Text : border, 1f)) g.DrawPath(pen, path);
            }

            const TextFormatFlags one = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int gs = (int)Math.Round(16f * sc);
            bool hasGlyph = !string.IsNullOrEmpty(glyph);
            using (Font gf = new Font(Theme.IconFontName, 16f * sc, FontStyle.Regular, GraphicsUnit.Pixel)) // 12 pt
            using (Font f = TextFont(kind, sc))
            {
                if (dropDown)
                {
                    // Auswahlknopf: Text links, kleiner Pfeil rechts
                    int pad = (int)Math.Round(12f * sc);
                    TextRenderer.DrawText(g, text ?? "", f, new Rectangle(pad, 0, Math.Max(0, size.Width - pad - (int)Math.Round(30f * sc)), size.Height), fore,
                        one | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    float x = size.Width - 14f * sc, y = size.Height / 2f;
                    using (Pen pen = new Pen(fore, 1.5f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new PointF(x - 4f * sc, y - 2f * sc), new PointF(x, y + 2f * sc), new PointF(x + 4f * sc, y - 2f * sc) });
                    return;
                }
                int tw = string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(g, text, f, Size.Empty, one).Width;
                int gap = hasGlyph && tw > 0 ? (int)Math.Round(8f * sc) : 0;
                int total = (hasGlyph ? gs : 0) + gap + tw;
                int x0 = (size.Width - total) / 2;
                if (hasGlyph)
                {
                    Rectangle gr = new Rectangle(x0, (size.Height - gs) / 2, gs, gs); // Feld 16 × 16 auf der Knopfmitte
                    TextRenderer.DrawText(g, glyph, gf, gr, fore, one | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                if (tw > 0)
                {
                    int tx = x0 + (hasGlyph ? gs : 0) + gap;
                    TextRenderer.DrawText(g, text, f, new Rectangle(tx, 0, Math.Min(tw + 2, Math.Max(0, size.Width - tx)), size.Height), fore,
                        one | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            }
        }
    }

    internal sealed class ModernButton : ModernControl
    {
        public bool Primary { get; set; }
        public bool HasDropDown { get; set; }
        /// <summary>Gefährliche Aktion (z. B. Löschen in einer Rückfrage): rot.</summary>
        public bool Danger { get; set; }

        /// <summary>Knopfart (Größe, Schrift, Rand); Standard: Knopfpaar unter Karten (120 × 36).</summary>
        public ButtonKind Kind { get; set; }

        /// <summary>Optionales Symbol aus "Segoe Fluent Icons" (z. B. "\uE74E" Speichern), links vom Text bzw. allein.</summary>
        public string Glyph { get; set; }

        public ModernButton() { TabStop = true; Kind = ButtonKind.Footer; }

        protected override int BaseHeight
        {
            get
            {
                return Kind == ButtonKind.Footer ? ButtonStyle.FooterHeight : ButtonStyle.RowHeight;
            }
        }

        /// <summary>Skalierung, falls die Höhe von der Regelhöhe abweicht (z. B. Symbolknopf in Feldhöhe); sonst 0.</summary>
        public float UiScale { get; set; }

        private float Sc { get { return UiScale > 0 ? UiScale : UiFactor; } }

        /// <summary>Breite nach Text und Symbol, mindestens 120 (Footer) bzw. 96 (Row) bei 100 %.</summary>
        public int PreferredWidth(float scale)
        {
            int min = Kind == ButtonKind.Row ? ButtonStyle.RowMinWidth : ButtonStyle.FooterMinWidth;
            return ButtonStyle.PreferredWidth(Text, Glyph, Kind, scale, min, HasDropDown);
        }

        /// <summary>Knopfpaar gleich breit: die breiteste bevorzugte Breite für alle (mindestens 120).</summary>
        public static int SameWidth(float scale, params ModernButton[] buttons)
        {
            int w = 0;
            foreach (ModernButton b in buttons) w = Math.Max(w, b.PreferredWidth(scale));
            foreach (ModernButton b in buttons) b.Width = w;
            return w;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HasDropDown && (keyData == (Keys.Alt | Keys.Down) || keyData == Keys.F4))
            {
                OnClick(EventArgs.Empty);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            ButtonStyle.Paint(g, Size, Kind == ButtonKind.Icon ? null : Text, Glyph, Kind, Sc, Primary, Enabled, Hover, Pressed,
                Focused && ShowFocusCues, HasDropDown, Danger, Theme.Current);
        }
    }

    /// <summary>Kleine Pille mit der Versionsnummer – Klick öffnet das Info-Fenster.</summary>
    internal sealed class VersionPill : ModernControl
    {
        public VersionPill() { TabStop = true; }

        protected override int BaseHeight { get { return 21; } }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color accent = Theme.Accent;
            Color textColor = p.Dark ? Theme.Blend(accent, Color.White, 0.45f) : Theme.Blend(accent, Color.Black, 0.25f);
            using (GraphicsPath path = Theme.RoundRect(r, r.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Theme.WithAlpha(accent, Hover ? 55 : 28))) g.FillPath(b, path);
                using (Pen pen = new Pen(Theme.WithAlpha(accent, Hover ? 140 : 70), 1f)) g.DrawPath(pen, path);
            }
            // Text waagrecht und senkrecht mittig, mit TextRenderer ohne Innenabstand (wie gemessen)
            using (Font f = Theme.UiFont(10.5f * sc, FontStyle.Regular))
                TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height), textColor,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Farbfeld, öffnet beim Klick die Farbauswahl.</summary>
    internal sealed class ColorSwatch : ModernControl
    {
        private Color _color = Color.Teal;
        public event EventHandler ColorChanged;

        public ColorSwatch() { TabStop = true; }

        protected override int BaseHeight { get { return 28; } }

        public Color Color
        {
            get { return _color; }
            set { _color = value; Invalidate(); if (ColorChanged != null) ColorChanged(this, EventArgs.Empty); }
        }

        protected override void OnClick(EventArgs e)
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = _color;
                dlg.FullOpen = true;
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Color = dlg.Color;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(r, 5f * sc))
            {
                using (SolidBrush b = new SolidBrush(Hover ? p.Hover : p.Input)) g.FillPath(b, path);
                using (Pen pen = new Pen(p.InputBorder, 1f)) g.DrawPath(pen, path);
            }
            RectangleF sw = new RectangleF(4f * sc, 4f * sc, Height - 8f * sc, Height - 8f * sc);
            Color c = Enabled ? _color : Theme.Blend(_color, p.Input, 0.6f);
            using (GraphicsPath path = Theme.RoundRect(sw, 3f * sc))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, path);

            string hex = "#" + _color.R.ToString("X2") + _color.G.ToString("X2") + _color.B.ToString("X2");
            using (Font f = Theme.UiFont(12.5f * sc, FontStyle.Regular))
            using (SolidBrush b = new SolidBrush(Enabled ? p.Text : p.SubText))
            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
                g.DrawString(hex, f, b, new RectangleF(sw.Right + 6f * sc, 0, Width, Height), sf);
        }
    }

    /// <summary>Abgerundete "Karte" als Gruppierung.</summary>
    internal sealed class Card : Panel
    {
        public string Title { get; set; }
        public float UiScale = 1f;

        /// <summary>
        /// Höhe eines grauen Spaltenkopfs oben in der Karte (Pixel, 0 = keiner). Ab 1.91 nach der globalen Vorgabe
        /// „Listen in Karten“ (08.12.2026, Referenz Sync Pilot 1.140): Kopf und Liste in einer Karte mit gemeinsamem Rahmen.
        /// </summary>
        public int HeaderHeight;

        /// <summary>
        /// Feine Trennlinien oben an Zeilen (y in Pixeln), mit RowLineInset Einzug links und rechts (ab 1.91, Ergänzung
        /// „Listen in Karten“ vom 10.12.2026: nicht direkt unter dem Kopf, also erst ab der zweiten Zeile eintragen).
        /// </summary>
        public readonly System.Collections.Generic.List<int> RowLines = new System.Collections.Generic.List<int>();
        public int RowLineInset;

        /// <summary>Farbe des Spaltenkopfs: Mitte zwischen Karten- und Fensterfarbe.</summary>
        public static Color HeaderColor(Palette p)
        {
            return Theme.Blend(p.Card, p.Back, 0.5f);
        }

        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(p.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(r, 8f * UiScale))
            {
                using (SolidBrush b = new SolidBrush(p.Card)) g.FillPath(b, path);
                if (HeaderHeight > 0)
                {
                    // Spaltenkopf oben in der Karte, mit denselben runden Ecken (nur oben, über die Form der Karte)
                    Region old = g.Clip;
                    g.SetClip(new Rectangle(0, 0, Width, HeaderHeight), CombineMode.Intersect);
                    using (SolidBrush b = new SolidBrush(HeaderColor(p))) g.FillPath(b, path);
                    g.Clip = old;
                }
                using (Pen pen = new Pen(p.CardBorder, 1f)) g.DrawPath(pen, path);
            }
            if (RowLines.Count > 0)
            {
                g.SmoothingMode = SmoothingMode.None;
                using (Pen line = new Pen(p.CardBorder, 1f))
                    foreach (int y in RowLines) g.DrawLine(line, RowLineInset, y, Width - 1 - RowLineInset, y);
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            if (!string.IsNullOrEmpty(Title))
            {
                using (Font f = Theme.UiFont(14.5f * UiScale, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(p.Text))
                    g.DrawString(Title, f, b, 18f * UiScale, 14f * UiScale);
            }
        }
    }

    /// <summary>Kleine Vorschau eines Monitors mit Raster und Beispiel-Fenstern.</summary>
    internal sealed class GridPreview : Control
    {
        public int Columns = Settings.DefaultColumns;
        public int Rows = Settings.DefaultRows;
        public int Gap = Settings.DefaultGap;
        public int Dim = 35;
        public Color Accent = Color.Teal;
        public float UiScale = 1f;

        public GridPreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float sc = UiScale;

            // Monitor
            RectangleF screen = new RectangleF(1, 1, Width - 3, Height - 3);
            using (GraphicsPath path = Theme.RoundRect(screen, 8f * sc))
            {
                using (LinearGradientBrush wall = new LinearGradientBrush(screen, Color.FromArgb(44, 62, 92), Color.FromArgb(118, 72, 112), 35f))
                    g.FillPath(wall, path);
                Region old = g.Clip;
                g.SetClip(path);

                // Angedeutete Fenster auf dem Desktop
                using (SolidBrush w = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                {
                    g.FillRectangle(w, screen.X + screen.Width * 0.08f, screen.Y + screen.Height * 0.12f, screen.Width * 0.45f, screen.Height * 0.5f);
                    g.FillRectangle(w, screen.X + screen.Width * 0.42f, screen.Y + screen.Height * 0.3f, screen.Width * 0.5f, screen.Height * 0.55f);
                }

                // Abdunkelung
                using (SolidBrush dim = new SolidBrush(Color.FromArgb((int)(Dim * 2.55), 8, 10, 14)))
                    g.FillPath(dim, path);

                // Taskleiste
                float tb = 10f * sc;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 28, 28, 32)))
                    g.FillRectangle(b, screen.X, screen.Bottom - tb, screen.Width, tb);

                RectangleF work = new RectangleF(screen.X, screen.Y, screen.Width, screen.Height - tb);
                float factor = work.Width / 1920f; // Abstand maßstäblich zu einem Full-HD-Monitor
                float gap = Gap * factor * 1.6f;
                RectangleF outer = RectangleF.Inflate(work, -gap / 2f, -gap / 2f);
                int cols = Math.Max(1, Columns), rows = Math.Max(1, Rows);
                float cw = outer.Width / cols, ch = outer.Height / rows;

                if (Math.Min(cw, ch) < 7f * sc)
                {
                    using (Pen pen = new Pen(Color.FromArgb(45, 255, 255, 255), 1f))
                    {
                        for (int i = 0; i <= cols; i++) g.DrawLine(pen, outer.X + i * cw, outer.Y, outer.X + i * cw, outer.Bottom);
                        for (int j = 0; j <= rows; j++) g.DrawLine(pen, outer.X, outer.Y + j * ch, outer.Right, outer.Y + j * ch);
                    }
                }
                else
                {
                    float inset = Math.Max(gap / 2f, 1.2f * sc);
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                    using (Pen border = new Pen(Color.FromArgb(55, 255, 255, 255), 1f))
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            for (int r = 0; r < rows; r++)
                            {
                                RectangleF cell = new RectangleF(outer.X + c * cw + inset, outer.Y + r * ch + inset, cw - 2 * inset, ch - 2 * inset);
                                if (cell.Width < 1 || cell.Height < 1) continue;
                                using (GraphicsPath cp = Theme.RoundRect(cell, Math.Min(3f * sc, Math.Min(cell.Width, cell.Height) / 4f)))
                                {
                                    g.FillPath(fill, cp);
                                    g.DrawPath(border, cp);
                                }
                            }
                        }
                    }
                }

                // Beispielauswahl: linke Hälfte, volle Höhe
                int selCols = Math.Max(1, cols / 2);
                RectangleF sel = new RectangleF(outer.X + gap / 2f, outer.Y + gap / 2f, selCols * cw - gap, outer.Height - gap);
                if (gap < 1f) sel = RectangleF.Inflate(sel, -1.5f * sc, -1.5f * sc);
                using (GraphicsPath sp = Theme.RoundRect(sel, 4f * sc))
                {
                    using (SolidBrush b = new SolidBrush(Theme.WithAlpha(Accent, 115))) g.FillPath(b, sp);
                    using (Pen pen = new Pen(Theme.Blend(Accent, Color.White, 0.25f), 1.6f * sc)) g.DrawPath(pen, sp);
                }

                g.Clip = old;
            }
            using (GraphicsPath path = Theme.RoundRect(screen, 8f * sc))
            using (Pen pen = new Pen(p.CardBorder, 1f))
                g.DrawPath(pen, path);
        }
    }

    /// <summary>Fußzeile wie in allen Projekten: links Copyright, rechts GS-Logo mit Name und Website (anklickbar).</summary>
    internal sealed class SignatureFooter : Control
    {
        public const string Url = "https://www.westmc002.de";
        private const string Name1 = "Günther Schoder";
        private const string Name2 = "www.westmc002.de";
        private static Image _logo;
        private static bool _logoLoaded;
        private readonly float k;
        private Rectangle _link;
        private bool _hover;

        public SignatureFooter(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>GS-Logo: eingebettet in der EXE, sonst Resources\GS-Logo.png (fehlt beides, steht nur der Text da).</summary>
        public static Image Logo
        {
            get
            {
                if (_logoLoaded) return _logo;
                _logoLoaded = true;
                try
                {
                    using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("GS-Logo.png"))
                    {
                        if (s != null)
                        {
                            using (Image img = Image.FromStream(s)) _logo = new Bitmap(img);
                            return _logo;
                        }
                    }
                    string p = Path.Combine(Application.StartupPath, "Resources", "GS-Logo.png");
                    if (SafeIo.IsLocalUnredirected(p) && File.Exists(p))
                    {
                        using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image img = Image.FromStream(fs))
                            _logo = new Bitmap(img);
                    }
                }
                catch { _logo = null; }
                return _logo;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Flache Zeile in Fensterfarbe: kein eigener Hintergrund, kein Rahmen, keine runden Ecken

            Color muted = p.SubText;
            int pad = (int)(28 * k);
            int right = Width - pad;
            using (Font f1 = new Font("Segoe UI Semibold", 9.5f))
            using (Font f2 = new Font("Segoe UI", 9f, _hover ? FontStyle.Underline : FontStyle.Regular))
            using (Font f3 = new Font("Segoe UI", 9f))
            {
                TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                Size s1 = TextRenderer.MeasureText(g, Name1, f1, Size.Empty, flags);
                Size s2 = TextRenderer.MeasureText(g, Name2, f2, Size.Empty, flags);
                int tw = Math.Max(s1.Width, s2.Width);
                // Zeilen überlappen, damit der Textblock nicht höher wirkt als das Logo (Schrifthöhe enthält
                // oben/unten Leerraum für Ober- und Unterlängen). Abgestuft nach globaler Vorgabe:
                // 100 % 1 px, 125 % 2 px, ab 150 % 3 × Skalierung
                int gap = k >= 1.5 ? -(int)Math.Round(3 * k) : (k >= 1.25 ? -2 : -1);
                int th = s1.Height + gap + s2.Height;
                int top = (Height - th) / 2;
                int tx = right - tw;
                TextRenderer.DrawText(g, Name1, f1, new Point(tx, top), p.Text, flags);
                TextRenderer.DrawText(g, Name2, f2, new Point(tx, top + s1.Height + gap), _hover ? Theme.Accent : muted, flags);
                _link = new Rectangle(tx, top, tw, th);

                Image logo = Logo;
                if (logo != null)
                {
                    int lh = (int)(26 * k);
                    int lw = logo.Width * lh / Math.Max(1, logo.Height);
                    Rectangle r = new Rectangle(tx - (int)(10 * k) - lw, (Height - lh) / 2, lw, lh);
                    g.DrawImage(logo, r);
                    _link = Rectangle.Union(_link, r);
                }

                string left = "© " + DateTime.Now.Year + " · WindowGrid";
                Size s3 = TextRenderer.MeasureText(g, left, f3, Size.Empty, flags);
                TextRenderer.DrawText(g, left, f3, new Point(pad, (Height - s3.Height) / 2), muted, flags);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = _link.Contains(e.Location);
            if (h != _hover) { _hover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover) { _hover = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _link.Contains(e.Location))
            {
                try { Updater.OpenNormal(Url); } // auch als Administrator nur mit normalen Rechten
                catch { }
            }
            base.OnMouseClick(e);
        }
    }
}