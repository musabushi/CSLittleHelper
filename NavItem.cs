using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CSLittleHelper;

/// <summary>
/// Icon-and-label item used by the left navigation rail.
/// Section headers are drawn with a larger, muted caption style.
/// </summary>
internal sealed class NavItem : Control
{
    private bool _active;
    private bool _hover;
    private bool _pressed;

    public string Glyph { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Section { get; set; } = string.Empty;

    public bool IsSectionHeader => string.IsNullOrEmpty(Glyph);

    public NavItem(string label, string glyph)
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
             ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
             ControlStyles.SupportsTransparentBackColor, true);
        Text = label;
        Glyph = glyph ?? string.Empty;
        Height = IsSectionHeader ? 32 : Theme.NavItemHeight;
        Width = Theme.NavWidth;
        Margin = IsSectionHeader
            ? new Padding(Theme.SpacingXl, Theme.SpacingSm, Theme.SpacingXl, Theme.SpacingSm)
            : new Padding(Theme.SpacingXl, Theme.SpacingXs, Theme.SpacingXl, Theme.SpacingXs);
        Cursor = IsSectionHeader ? Cursors.Default : Cursors.Hand;
        Font = IsSectionHeader ? Theme.NavItemSectionHeader : Theme.NavItemText;
        ForeColor = IsSectionHeader ? Theme.SidebarMuted : Theme.SidebarText;
        TabStop = !IsSectionHeader;
        BackColor = Color.Transparent;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        if (!IsSectionHeader) { _hover = true; Invalidate(); }
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false; _pressed = false; Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!IsSectionHeader && e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false; Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);

        if (IsSectionHeader)
        {
            var headerRect = new Rectangle(Theme.SpacingMd, 0, Math.Max(10, Width - Theme.SpacingMd * 2), Height);
            TextRenderer.DrawText(g, Text.ToUpperInvariant(), Font, headerRect, Theme.SidebarMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return;
        }

        // Background: active row fills with SidebarActive; hover uses SurfaceHover tint
        if (_active)
        {
            Theme.FillRounded(g, bounds, Theme.RadiusLg, Theme.SidebarActive);
        }
        else if (_hover || _pressed)
        {
            Theme.FillRounded(g, bounds, Theme.RadiusLg, Theme.SidebarHover);
        }

        // Active indicator (left accent bar)
        if (_active)
        {
            var accentRect = new Rectangle(0, (Height - 18) / 2, 4, 18);
            using var path = Theme.RoundedRect(accentRect, 2);
            using var brush = new SolidBrush(Theme.Accent);
            g.FillPath(brush, path);
        }

        var isActive = _active;
        var isHot = _active || _hover || _pressed;
        var iconColor = isActive ? Theme.Accent : isHot ? Theme.Accent : Theme.SidebarText;
        var textColor = isActive ? Theme.SidebarTextActive : isHot ? Theme.AccentHover : Theme.SidebarText;

        // Icon - larger, centered vertically
        var iconRect = new Rectangle(Theme.SpacingMd, 0, 28, Height);
        TextRenderer.DrawText(g, Glyph, Theme.IconMedium, iconRect, iconColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
            TextFormatFlags.NoPadding);

        // Text - with proper padding so it never touches edges
        var textX = Theme.SpacingMd + 34; // icon width + padding
        var textRect = new Rectangle(textX, 0, Math.Max(10, Width - textX - Theme.SpacingMd), Height);
        var textFont = isActive ? Theme.BodyStrong : Theme.NavItemText;
        TextRenderer.DrawText(g, Text, textFont, textRect, textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        // Focus indicator
        if (Focused && ShowFocusCues)
        {
            var focusRect = Rectangle.Inflate(bounds, -3, -3);
            using var path = Theme.RoundedRect(focusRect, Math.Max(Theme.RadiusXs, Theme.RadiusMd - 3));
            using var pen = new Pen(Color.FromArgb(150, Theme.Accent)) { DashStyle = DashStyle.Dot };
            g.DrawPath(pen, path);
        }
    }
}
