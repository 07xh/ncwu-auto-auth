// NCWU 校园网自动认证 — 圆角自绘 WinForms 控件、滑动分段条、极简导航与轻提示
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CampusAuth
{
    class GlassCard : Panel
    {
        public float CornerRadius { get; set; }
        public bool DrawBottomSeparator { get; set; }

        public GlassCard()
        {
            CornerRadius = 14f;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.CardBg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            UiTheme.UseQuality(e.Graphics);
            Color parentBg = Parent == null ? UiTheme.AppBg : Parent.BackColor;
            e.Graphics.Clear(parentBg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            using (var bg = new SolidBrush(UiTheme.CardBg))
            using (var border = new Pen(UiTheme.CardBorder, UiTheme.Sf(1f)))
            using (var path = UiTheme.RoundRect(r, UiTheme.Sf(CornerRadius)))
            {
                e.Graphics.FillPath(bg, path);
                e.Graphics.DrawPath(border, path);
            }
            if (DrawBottomSeparator)
            {
                using (var p = new Pen(UiTheme.Hairline, UiTheme.Sf(1f)))
                    e.Graphics.DrawLine(p, UiTheme.S(16), Height - 1, Width - UiTheme.S(16), Height - 1);
            }
        }
    }

    enum PillButtonStyle
    {
        Secondary,
        Primary,
        Quiet,
        DangerText,
        Danger,
        Paused,
        Success
    }

    class PillButton : Button
    {
        PillButtonStyle _style = PillButtonStyle.Secondary;
        float _hover;
        bool _hovered;
        bool _pressed;
        bool _loading;
        float _spinAngle;

        public PillButtonStyle ButtonStyle
        {
            get { return _style; }
            set { _style = value; Invalidate(); }
        }

        public bool IsLoading
        {
            get { return _loading; }
            set { _loading = value; Invalidate(); }
        }

        public float SpinAngle
        {
            get { return _spinAngle; }
            set { _spinAngle = value; if (_loading) Invalidate(); }
        }

        public float HoverProgress
        {
            get { return _hover; }
            set { _hover = value; Invalidate(); }
        }

        public bool IsHovered { get { return _hovered; } }

        public PillButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            Size = UiTheme.SizeS(92, 32);
        }

        public event EventHandler HoverChanged;

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hovered = true;
            if (HoverChanged != null) HoverChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hovered = false;
            _pressed = false;
            if (HoverChanged != null) HoverChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.AppBg : Parent.BackColor;
            g.Clear(parentBg);

            float inset = _pressed ? UiTheme.Sf(1.0f) : 0.5f;
            RectangleF rect = new RectangleF(inset, inset, Width - inset * 2f - 1f, Height - inset * 2f - 1f);
            float radius = Math.Min(rect.Height / 2f, UiTheme.Sf(16f));

            Color fill = UiTheme.CardBg;
            Color border = UiTheme.CardBorder;
            Color fg = UiTheme.Ink;
            bool drawBorder = true;

            switch (_style)
            {
                case PillButtonStyle.Primary:
                    fill = _pressed ? UiTheme.BluePress : UiTheme.Blend(UiTheme.Blue, UiTheme.BlueHover, _hover);
                    border = Color.FromArgb(40, 0, 82, 179);
                    fg = Color.White;
                    break;
                case PillButtonStyle.Success:
                    fill = UiTheme.Green;
                    border = Color.FromArgb(40, 25, 130, 50);
                    fg = Color.White;
                    break;
                case PillButtonStyle.Paused:
                    fill = UiTheme.Blend(UiTheme.AmberSoft, Color.FromArgb(255, 232, 198), _hover);
                    border = Color.FromArgb(238, 196, 130);
                    fg = UiTheme.AmberInk;
                    break;
                case PillButtonStyle.Quiet:
                    fill = _pressed ? UiTheme.ControlPress : UiTheme.Blend(parentBg, UiTheme.ControlHover, _hover);
                    drawBorder = false;
                    fg = UiTheme.Blend(UiTheme.InkSecondary, UiTheme.Ink, _hover);
                    break;
                case PillButtonStyle.DangerText:
                    fill = _pressed ? UiTheme.RedSoft : UiTheme.Blend(parentBg, UiTheme.RedSoft, _hover);
                    drawBorder = false;
                    fg = UiTheme.RedInk;
                    break;
                case PillButtonStyle.Danger:
                    fill = _pressed ? UiTheme.RedInk : UiTheme.Blend(UiTheme.Red, UiTheme.RedInk, _hover * 0.45f);
                    border = Color.FromArgb(40, 160, 20, 20);
                    fg = Color.White;
                    break;
                default:
                    fill = _pressed ? UiTheme.ControlPress : UiTheme.Blend(UiTheme.CardBg, UiTheme.ControlHover, _hover);
                    border = UiTheme.CardBorder;
                    fg = UiTheme.Ink;
                    break;
            }

            if (!Enabled)
            {
                fill = UiTheme.Blend(parentBg, fill, 0.55f);
                fg = (_style == PillButtonStyle.Primary || _style == PillButtonStyle.Danger || _style == PillButtonStyle.Success)
                    ? UiTheme.Blend(fill, Color.White, 0.88f)
                    : UiTheme.InkMuted;
                border = UiTheme.Hairline;
            }

            using (var path = UiTheme.RoundRect(rect, radius))
            using (var b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
                if (drawBorder)
                {
                    using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);
                }
            }

            if (_loading)
            {
                float d = UiTheme.Sf(12f);
                float sx = rect.X + UiTheme.Sf(12f);
                float sy = rect.Y + (rect.Height - d) / 2f;
                using (var track = new Pen(Color.FromArgb(90, fg), UiTheme.Sf(2f)))
                using (var arc = new Pen(fg, UiTheme.Sf(2f)))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    g.DrawEllipse(track, sx, sy, d, d);
                    g.DrawArc(arc, sx, sy, d, d, _spinAngle, 110f);
                }
                RectangleF textRect = new RectangleF(sx + d + UiTheme.Sf(6f), rect.Y, Math.Max(1, rect.Right - sx - d - UiTheme.Sf(14f)), rect.Height);
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(textRect), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    class AppleToggle : CheckBox
    {
        float _thumb;

        public float ThumbProgress
        {
            get { return _thumb; }
            set { _thumb = value; Invalidate(); }
        }

        public float TargetProgress
        {
            get { return Checked ? 1f : 0f; }
        }

        public AppleToggle()
        {
            AutoSize = false;
            Size = UiTheme.SizeS(42, 24);
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void Snap()
        {
            _thumb = Checked ? 1f : 0f;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.CardBg : Parent.BackColor;
            g.Clear(parentBg);

            float pad = 1f;
            float trackW = Math.Max(20f, Width - pad * 2f);
            float trackH = Math.Max(12f, Height - pad * 2f);
            RectangleF track = new RectangleF(pad, pad, trackW, trackH);
            Color trackColor = UiTheme.Blend(UiTheme.ControlTrack, UiTheme.Green, _thumb);
            if (!Enabled) trackColor = UiTheme.Blend(parentBg, trackColor, 0.55f);

            using (var path = UiTheme.RoundRect(track, trackH / 2f))
            using (var brush = new SolidBrush(trackColor))
            {
                g.FillPath(brush, path);
            }

            float inset = UiTheme.Sf(2f);
            float knobSize = Math.Max(8f, trackH - inset * 2f);
            float kx = track.X + inset + (trackW - knobSize - inset * 2f) * _thumb;
            float ky = track.Y + inset;
            using (var shadow = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
            using (var knob = new SolidBrush(Color.White))
            {
                g.FillEllipse(shadow, kx, ky + UiTheme.Sf(1f), knobSize, knobSize);
                g.FillEllipse(knob, kx, ky, knobSize, knobSize);
            }
        }
    }

    class AppleNavButton : Button
    {
        public int IconKind { get; set; }
        public bool IsSelected { get; set; }
        public bool ShowDot { get; set; }
        bool _hovered;
        Font _boldFont;

        public AppleNavButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Size = UiTheme.SizeS(192, 36);
            Font = UiTheme.MakeFont(9.5F, FontStyle.Regular);
            _boldFont = UiTheme.MakeFont(9.5F, FontStyle.Bold);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _boldFont != null) { _boldFont.Dispose(); _boldFont = null; }
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.SidebarBg : Parent.BackColor;
            g.Clear(parentBg);

            if (IsSelected)
            {
                using (var path = UiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), UiTheme.Sf(9f)))
                using (var b = new SolidBrush(UiTheme.SidebarPill))
                    g.FillPath(b, path);
            }
            else if (_hovered)
            {
                using (var path = UiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), UiTheme.Sf(9f)))
                using (var b = new SolidBrush(Color.FromArgb(14, 0, 0, 0)))
                    g.FillPath(b, path);
            }

            Color iconColor = IsSelected ? UiTheme.Blue : (_hovered ? UiTheme.InkSecondary : UiTheme.InkMuted);
            float iconSize = UiTheme.Sf(16f);
            RectangleF iconBox = new RectangleF(UiTheme.Sf(12f), (Height - iconSize) / 2f, iconSize, iconSize);
            if (IconKind == 0) UiTheme.DrawWifiGlyph(g, iconBox, iconColor, UiTheme.Sf(1.7f));
            else if (IconKind == 1) UiTheme.DrawClockGlyph(g, iconBox, iconColor, UiTheme.Sf(1.6f));
            else UiTheme.DrawGearGlyph(g, iconBox, iconColor, UiTheme.Sf(1.5f));

            Color textColor = IsSelected ? UiTheme.Ink : (_hovered ? UiTheme.Ink : UiTheme.InkSecondary);
            Font f = IsSelected && _boldFont != null ? _boldFont : Font;
            Rectangle tr = new Rectangle(UiTheme.S(38), 0, Width - UiTheme.S(56), Height);
            TextRenderer.DrawText(g, Text, f, tr, textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);

            if (ShowDot)
            {
                float ds = UiTheme.Sf(6f);
                using (var b = new SolidBrush(UiTheme.Amber))
                    g.FillEllipse(b, Width - UiTheme.Sf(18f), (Height - ds) / 2f, ds, ds);
            }
        }
    }

    class AppleSegmentedBar : Control
    {
        readonly List<string> _items = new List<string>();
        int _selectedIndex;
        float _thumbPos;
        int _hoverIndex = -1;
        Font _boldFont;

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (_items.Count == 0) return;
                int clamped = Math.Max(0, Math.Min(_items.Count - 1, value));
                if (_selectedIndex == clamped) return;
                _selectedIndex = clamped;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public float ThumbPosition
        {
            get { return _thumbPos; }
            set { _thumbPos = value; Invalidate(); }
        }

        public AppleSegmentedBar(string[] items)
        {
            if (items != null) _items.AddRange(items);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = UiTheme.MakeFont(8.5F, FontStyle.Regular);
            _boldFont = UiTheme.MakeFont(8.5F, FontStyle.Bold);
            Height = UiTheme.S(30);
            Width = Math.Max(UiTheme.S(120), _items.Count * UiTheme.S(58));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _boldFont != null) { _boldFont.Dispose(); _boldFont = null; }
            base.Dispose(disposing);
        }

        public void Snap()
        {
            _thumbPos = _selectedIndex;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_items.Count == 0) return;
            float segW = (Width - 4f) / _items.Count;
            int idx = (int)Math.Floor((e.X - 2f) / segW);
            idx = Math.Max(0, Math.Min(_items.Count - 1, idx));
            if (_hoverIndex != idx) { _hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _items.Count == 0) return;
            float segW = (Width - 4f) / _items.Count;
            int idx = (int)Math.Floor((e.X - 2f) / segW);
            SelectedIndex = idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.CardBg : Parent.BackColor;
            g.Clear(parentBg);

            using (var trackPath = UiTheme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), UiTheme.Sf(9f)))
            using (var trackBrush = new SolidBrush(Color.FromArgb(236, 238, 243)))
                g.FillPath(trackBrush, trackPath);

            if (_items.Count == 0) return;
            float pad = UiTheme.Sf(2f);
            float segW = (Width - pad * 2f) / _items.Count;
            float tx = pad + _thumbPos * segW;
            RectangleF thumbRect = new RectangleF(tx, pad, segW, Height - pad * 2f);
            using (var tp = UiTheme.RoundRect(thumbRect, UiTheme.Sf(7f)))
            using (var sp = UiTheme.RoundRect(new RectangleF(tx, pad + UiTheme.Sf(1f), segW, Height - pad * 2f), UiTheme.Sf(7f)))
            using (var shadow = new SolidBrush(Color.FromArgb(18, 0, 0, 0)))
            using (var tb = new SolidBrush(Color.White))
            {
                g.FillPath(shadow, sp);
                g.FillPath(tb, tp);
            }

            Font bold = _boldFont ?? Font;
            for (int i = 0; i < _items.Count; i++)
            {
                Rectangle r = new Rectangle((int)Math.Round(pad + i * segW), 0, (int)Math.Round(segW), Height);
                bool act = i == _selectedIndex;
                Color fg = act ? UiTheme.Ink : (_hoverIndex == i ? UiTheme.Ink : UiTheme.InkSecondary);
                TextRenderer.DrawText(g, _items[i], act ? bold : Font, r, fg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    class AppleInputBox : Panel
    {
        public readonly TextBox Inner = new TextBox();
        bool _focused;
        Button _eye;

        public string Value
        {
            get { return Inner.Text; }
            set { Inner.Text = value; }
        }

        public AppleInputBox(bool isPassword)
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = UiTheme.SizeS(220, 32);
            BackColor = UiTheme.CardBg;

            Inner.BorderStyle = BorderStyle.None;
            Inner.BackColor = Color.White;
            Inner.ForeColor = UiTheme.Ink;
            Inner.Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            Inner.UseSystemPasswordChar = isPassword;
            Inner.GotFocus += delegate { _focused = true; Invalidate(); };
            Inner.LostFocus += delegate { _focused = false; Invalidate(); };
            Controls.Add(Inner);

            if (isPassword)
            {
                _eye = new Button
                {
                    Text = "显",
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.White,
                    ForeColor = UiTheme.InkMuted,
                    Font = UiTheme.MakeFont(7.8F, FontStyle.Regular),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                    Size = UiTheme.SizeS(28, 22)
                };
                _eye.FlatAppearance.BorderSize = 0;
                _eye.FlatAppearance.MouseOverBackColor = UiTheme.ControlHover;
                _eye.Click += delegate
                {
                    Inner.UseSystemPasswordChar = !Inner.UseSystemPasswordChar;
                    _eye.Text = Inner.UseSystemPasswordChar ? "显" : "隐";
                };
                Controls.Add(_eye);
            }
            LayoutInner();
        }

        void LayoutInner()
        {
            int leftPad = UiTheme.S(10);
            int rightPad = _eye == null ? UiTheme.S(10) : UiTheme.S(36);
            Inner.Location = new Point(leftPad, Math.Max(UiTheme.S(3), (Height - Inner.Height) / 2));
            Inner.Width = Math.Max(UiTheme.S(40), Width - leftPad - rightPad);
            if (_eye != null) _eye.Location = new Point(Width - _eye.Width - UiTheme.S(4), (Height - _eye.Height) / 2);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutInner();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.CardBg : Parent.BackColor;
            g.Clear(parentBg);

            RectangleF r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (var path = UiTheme.RoundRect(r, UiTheme.Sf(9f)))
            using (var bg = new SolidBrush(Color.White))
            using (var border = new Pen(_focused ? UiTheme.Blue : UiTheme.CardBorder, _focused ? UiTheme.Sf(1.5f) : UiTheme.Sf(1f)))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
        }
    }

    class LogEntry
    {
        public string Time;
        public string Level;
        public string Message;
    }

    class AppleLogView : Control
    {
        readonly List<LogEntry> _all = new List<LogEntry>();
        readonly List<LogEntry> _filtered = new List<LogEntry>();
        readonly VScrollBar _scroll = new VScrollBar();
        string _filter = "all";
        int RowHeight { get { return UiTheme.S(32); } }

        public AppleLogView()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            _scroll.Dock = DockStyle.Right;
            _scroll.Visible = false;
            _scroll.Scroll += delegate { Invalidate(); };
            Controls.Add(_scroll);
        }

        public void SetFilter(string level)
        {
            _filter = level ?? "all";
            Rebuild();
        }

        public void Append(string time, string level, string message)
        {
            if (_all.Count > 250) _all.RemoveAt(_all.Count - 1);
            _all.Insert(0, new LogEntry { Time = time, Level = level ?? "info", Message = message ?? "" });
            Rebuild();
        }

        public void ClearAll()
        {
            _all.Clear();
            Rebuild();
        }

        public string ExportText()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var item in _filtered)
                sb.AppendLine(item.Time + "  " + item.Message);
            return sb.ToString();
        }

        void Rebuild()
        {
            _filtered.Clear();
            foreach (var item in _all)
                if (_filter == "all" || item.Level == _filter) _filtered.Add(item);
            UpdateScroll();
            Invalidate();
        }

        void UpdateScroll()
        {
            int visibleRows = Math.Max(1, Height / RowHeight);
            if (_filtered.Count > visibleRows)
            {
                _scroll.Visible = true;
                _scroll.Minimum = 0;
                _scroll.LargeChange = visibleRows;
                _scroll.Maximum = _filtered.Count - 1;
                if (_scroll.Value > _filtered.Count - visibleRows)
                    _scroll.Value = Math.Max(0, _filtered.Count - visibleRows);
            }
            else
            {
                _scroll.Visible = false;
                _scroll.Value = 0;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScroll();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_scroll.Visible) return;
            int next = _scroll.Value - (e.Delta > 0 ? 2 : -2);
            int max = Math.Max(0, _filtered.Count - Math.Max(1, Height / RowHeight));
            _scroll.Value = Math.Max(0, Math.Min(max, next));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            g.Clear(UiTheme.CardBg);

            int contentW = Width - (_scroll.Visible ? _scroll.Width : 0);
            if (_filtered.Count == 0)
            {
                TextRenderer.DrawText(g, "暂无记录", Font, new Rectangle(0, 0, contentW, Height),
                    UiTheme.InkMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }

            int start = _scroll.Visible ? _scroll.Value : 0;
            int y = 0;
            int rh = RowHeight;
            float dotSize = UiTheme.Sf(6f);
            using (var sep = new Pen(UiTheme.Hairline, UiTheme.Sf(1f)))
            {
                for (int i = start; i < _filtered.Count && y < Height; i++)
                {
                    var item = _filtered[i];
                    Color dot = UiTheme.InkMuted;
                    if (item.Level == "success") dot = UiTheme.Green;
                    else if (item.Level == "warn") dot = UiTheme.Amber;
                    else if (item.Level == "error") dot = UiTheme.Red;

                    using (var b = new SolidBrush(dot))
                        g.FillEllipse(b, UiTheme.Sf(16f), y + (rh - dotSize) / 2f, dotSize, dotSize);

                    TextRenderer.DrawText(g, item.Time, Font, new Rectangle(UiTheme.S(30), y, UiTheme.S(64), rh),
                        UiTheme.InkMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(g, item.Message, Font, new Rectangle(UiTheme.S(98), y, Math.Max(10, contentW - UiTheme.S(112)), rh),
                        UiTheme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                    y += rh;
                    if (i < _filtered.Count - 1)
                        g.DrawLine(sep, UiTheme.S(16), y - 1, contentW - UiTheme.S(16), y - 1);
                }
            }
        }
    }

    class StatusBadgeIcon : Control
    {
        string _state = "unknown";
        float _spinAngle;

        public string State
        {
            get { return _state; }
            set { _state = value ?? "unknown"; Invalidate(); }
        }

        public float SpinAngle
        {
            get { return _spinAngle; }
            set { _spinAngle = value; if (_state == "busy") Invalidate(); }
        }

        public StatusBadgeIcon()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = UiTheme.SizeS(44, 44);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.CardBg : Parent.BackColor;
            g.Clear(parentBg);

            Color bg = UiTheme.AmberSoft;
            Color fg = UiTheme.AmberInk;
            if (_state == "online") { bg = UiTheme.GreenSoft; fg = UiTheme.GreenInk; }
            else if (_state == "offline") { bg = UiTheme.RedSoft; fg = UiTheme.RedInk; }
            else if (_state == "busy") { bg = UiTheme.BlueSoft; fg = UiTheme.Blue; }

            using (var b = new SolidBrush(bg))
                g.FillEllipse(b, 1f, 1f, Width - 2f, Height - 2f);

            float pad = UiTheme.Sf(12f);
            RectangleF inner = new RectangleF(pad, pad, Width - pad * 2f, Height - pad * 2f);
            if (_state == "online") UiTheme.DrawCheckGlyph(g, inner, fg, UiTheme.Sf(2.4f));
            else if (_state == "offline") UiTheme.DrawCrossGlyph(g, inner, fg, UiTheme.Sf(2.2f));
            else if (_state == "busy")
            {
                using (var track = new Pen(Color.FromArgb(60, fg), UiTheme.Sf(2.4f)))
                using (var arc = new Pen(fg, UiTheme.Sf(2.4f)))
                {
                    arc.StartCap = LineCap.Round;
                    arc.EndCap = LineCap.Round;
                    g.DrawEllipse(track, inner);
                    g.DrawArc(arc, inner, _spinAngle, 120f);
                }
            }
            else UiTheme.DrawWarnGlyph(g, inner, fg, UiTheme.Sf(2.1f));
        }
    }

    class ToastBanner : Control
    {
        string _level = "info";
        public ToastBanner()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.MakeFont(9F, FontStyle.Regular);
            Height = UiTheme.S(36);
            Visible = false;
        }

        public void Configure(string level, string text)
        {
            _level = level ?? "info";
            Text = text ?? "";
            Size measured = TextRenderer.MeasureText(Text, Font);
            Width = Math.Max(UiTheme.S(140), Math.Min(UiTheme.S(420), measured.Width + UiTheme.S(46)));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiTheme.UseQuality(g);
            Color parentBg = Parent == null ? UiTheme.AppBg : Parent.BackColor;
            g.Clear(parentBg);

            RectangleF r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (var path = UiTheme.RoundRect(r, UiTheme.Sf(17f)))
            using (var bg = new SolidBrush(Color.White))
            using (var border = new Pen(UiTheme.CardBorder, UiTheme.Sf(1f)))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }

            Color dot = UiTheme.Blue;
            if (_level == "success") dot = UiTheme.Green;
            else if (_level == "warn") dot = UiTheme.Amber;
            else if (_level == "error") dot = UiTheme.Red;
            float ds = UiTheme.Sf(8f);
            using (var b = new SolidBrush(dot))
                g.FillEllipse(b, UiTheme.Sf(14f), (Height - ds) / 2f, ds, ds);

            TextRenderer.DrawText(g, Text, Font, new Rectangle(UiTheme.S(28), 0, Width - UiTheme.S(38), Height),
                UiTheme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    static class AppleDialog
    {
        public static DialogResult Show(IWin32Window owner, string title, string message, string confirmText, bool danger, bool singleButton)
        {
            using (var form = new Form())
            {
                form.Text = title;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.CenterParent;
                form.BackColor = Color.White;
                form.ClientSize = UiTheme.SizeS(390, 186);
                form.AutoScaleMode = AutoScaleMode.None;
                form.Font = UiTheme.MakeFont(9F, FontStyle.Regular);

                var lblTitle = new Label
                {
                    Text = title,
                    Font = UiTheme.MakeFont(11.5F, FontStyle.Bold),
                    ForeColor = UiTheme.Ink,
                    Location = UiTheme.PointS(24, 22),
                    Size = UiTheme.SizeS(342, 26),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                var lblMsg = new Label
                {
                    Text = message,
                    Font = UiTheme.MakeFont(9F, FontStyle.Regular),
                    ForeColor = UiTheme.InkSecondary,
                    Location = UiTheme.PointS(24, 54),
                    Size = UiTheme.SizeS(342, 68),
                    TextAlign = ContentAlignment.TopCenter
                };
                form.Controls.Add(lblTitle);
                form.Controls.Add(lblMsg);

                if (singleButton)
                {
                    var ok = new PillButton
                    {
                        Text = confirmText,
                        ButtonStyle = PillButtonStyle.Primary,
                        DialogResult = DialogResult.OK,
                        Location = UiTheme.PointS(125, 134),
                        Size = UiTheme.SizeS(140, 32)
                    };
                    form.Controls.Add(ok);
                    form.AcceptButton = ok;
                }
                else
                {
                    var cancel = new PillButton
                    {
                        Text = "取消",
                        ButtonStyle = PillButtonStyle.Secondary,
                        DialogResult = DialogResult.Cancel,
                        Location = UiTheme.PointS(44, 134),
                        Size = UiTheme.SizeS(142, 32)
                    };
                    var confirm = new PillButton
                    {
                        Text = confirmText,
                        ButtonStyle = danger ? PillButtonStyle.Danger : PillButtonStyle.Primary,
                        DialogResult = DialogResult.Yes,
                        Location = UiTheme.PointS(204, 134),
                        Size = UiTheme.SizeS(142, 32)
                    };
                    form.Controls.Add(cancel);
                    form.Controls.Add(confirm);
                    form.AcceptButton = confirm;
                    form.CancelButton = cancel;
                }
                return form.ShowDialog(owner);
            }
        }
    }
}
