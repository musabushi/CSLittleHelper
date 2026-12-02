using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CSLittleHelper;

/// <summary>
/// Icon-and-label item used by the left navigation rail.
/// Section headers are drawn with a smaller, muted caption style.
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
        Height = IsSectionHeader ? 20 : Theme.NavItemHeight;
        Width = Theme.NavWidth;
        Margin = IsSectionHeader
            ? new Padding(8, 10, 8, 2)
            : new Padding(8, 0, 8, 2);
        Cursor = IsSectionHeader ? Cursors.Default : Cursors.Hand;
        Font = IsSectionHeader ? Theme.CaptionStrong : Theme.BodyMedium;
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
            if (_active == value)
            {
                return;
            }

            _active = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        if (!IsSectionHeader)
        {
            _hover = true;
            Invalidate();
        }

        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!IsSectionHeader && e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsSectionHeader && e.KeyCode is Keys.Enter or Keys.Space)
        {
            _pressed = true;
            Invalidate();
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (!IsSectionHeader && e.KeyCode is Keys.Enter or Keys.Space)
        {
            _pressed = false;
            Invalidate();
        }

        base.OnKeyUp(e);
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

        // Background
        if (_active)
        {
            Theme.FillRounded(g, bounds, Theme.RadiusMd, Theme.SidebarActive);
        }
        else if (_hover || _pressed)
        {
            Theme.FillRounded(g, bounds, Theme.RadiusMd, Theme.SidebarHover);
        }

        // Scania Red active indicator
        if (_active)
        {
            var accentRect = new Rectangle(0, (Height - 18) / 2, 3, 18);
            using var path = Theme.RoundedRect(accentRect, 2);
            using var brush = new SolidBrush(Theme.ScaniaRed);
            g.FillPath(brush, path);
        }

        var isActive = _active;
        var isHot = _active || _hover || _pressed;
        var iconColor = isActive ? Theme.SidebarTextActive : isHot ? Theme.SidebarTextActive : Theme.SidebarText;
        var textColor = isActive ? Theme.SidebarTextActive : isHot ? Theme.SidebarTextActive : Theme.SidebarText;

        // Icon
        var iconRect = new Rectangle(Theme.SpacingMd, 0, 22, Height);
        TextRenderer.DrawText(g, Glyph, Theme.IconSmall, iconRect, iconColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

        // Text
        var textX = Theme.SpacingMd + 26;
        var textRect = new Rectangle(textX, 0, Math.Max(10, Width - textX - Theme.SpacingMd), Height);
        var textFont = isActive ? Theme.BodyStrong : Theme.BodyMedium;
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
