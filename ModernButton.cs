using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CSLittleHelper;

internal enum ButtonKind
{
    Primary,
    Secondary,
    Outline,
    Ghost,
    Danger,
}

/// <summary>
/// A flat, modern command button with crisp states and an optional leading
/// glyph. All painting is custom so the button matches the Scania design
/// language exactly, independent of the Krypton palette.
/// </summary>
internal sealed class ModernButton : Button
{
    private bool _hover;
    private bool _pressed;
    private string _glyph = string.Empty;
    private ButtonKind _kind = ButtonKind.Secondary;
    private bool _autoSizeToContent = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonKind Kind
    {
        get => _kind;
        set { _kind = value;
            Radius = value == ButtonKind.Primary ? Theme.RadiusFull :
                     value == ButtonKind.Danger ? Theme.RadiusSm : Theme.RadiusLg;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Glyph
    {
        get => _glyph;
        set
        {
            _glyph = value ?? string.Empty;
            ResizeToContent();
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; } = Theme.RadiusLg;

    /// <summary>When false the caller controls the width (used in toolbars).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AutoSizeToContent
    {
        get => _autoSizeToContent;
        set
        {
            _autoSizeToContent = value;
            if (value)
            {
                ResizeToContent();
            }
        }
    }

    public ModernButton()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;
        Font = Theme.BodyMedium;
        Cursor = Cursors.Hand;
        Height = Theme.ButtonHeight;
        Padding = new Padding(16, 0, 16, 0);
        Margin = new Padding(0, 0, Theme.SpacingSm, 0);
        TabStop = true;

        // Apple DESIGN.md: primary buttons are full pill capsules (9999px radius)
        // Danger/dark utility buttons use sm radius (8px)
        Radius = _kind == ButtonKind.Primary ? Theme.RadiusFull :
                 _kind == ButtonKind.Danger ? Theme.RadiusSm : Theme.RadiusLg;
    }

    [AllowNull]
    public override string Text
    {
        get => base.Text;
        set
        {
            base.Text = value;
            ResizeToContent();
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ResizeToContent();
    }

    protected override void OnPaddingChanged(EventArgs e)
    {
        base.OnPaddingChanged(e);
        ResizeToContent();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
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
        if (e.Button == MouseButtons.Left)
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

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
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

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // The button paints its own surface in OnPaint so rounded corners
        // blend with whatever card it sits on.
    }

    private void ResizeToContent()
    {
        if (!_autoSizeToContent)
        {
            return;
        }

        if (!IsHandleCreated && string.IsNullOrEmpty(Text) && string.IsNullOrEmpty(Glyph))
        {
            return;
        }

        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var textWidth = string.IsNullOrEmpty(Text)
            ? 0
            : TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), flags).Width;

        var glyphWidth = 0;
        if (!string.IsNullOrEmpty(Glyph))
        {
            glyphWidth = TextRenderer.MeasureText(Glyph, Theme.IconSmall, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding).Width + Theme.SpacingSm;
        }

        Width = Math.Max(84, textWidth + Padding.Horizontal + glyphWidth + Theme.SpacingSm);
        Height = Theme.ButtonHeight;
        Invalidate();
    }

    private (Color Fill, Color Fill2, Color Border, Color Fore) Palette()
    {
        if (!Enabled)
        {
            return Kind switch
            {
                ButtonKind.Primary => (Theme.SurfaceSunken, Theme.SurfaceSunken, Theme.Border, Theme.TextMuted),
                ButtonKind.Ghost => (Color.Transparent, Color.Transparent, Color.Empty, Theme.TextMuted),
                ButtonKind.Outline => (Color.Transparent, Color.Transparent, Theme.Border, Theme.TextMuted),
                _ => (Theme.SurfaceAlt, Theme.SurfaceAlt, Theme.Border, Theme.TextMuted),
            };
        }

        return Kind switch
        {
            ButtonKind.Primary => _pressed
                ? (Theme.AccentPressed, Theme.AccentPressed, Color.Empty, Color.White)
                : _hover
                    ? (Theme.AccentHover, Theme.AccentHover, Color.Empty, Color.White)
                    : (Theme.Accent, Theme.Accent, Color.Empty, Color.White),
            ButtonKind.Secondary => _pressed
                ? (Theme.SurfaceAlt, Theme.SurfaceAlt, Theme.BorderStrong, Theme.Text)
                : _hover
                    ? (Theme.SurfaceAlt, Theme.SurfaceAlt, Theme.BorderHover, Theme.Text)
                    : (Theme.Surface, Theme.Surface, Theme.BorderStrong, Theme.Text),
            ButtonKind.Outline => _pressed
                ? (Theme.AccentLight, Theme.AccentLight, Theme.AccentPressed, Theme.AccentPressed)
                : _hover
                    ? (Theme.AccentSoft, Theme.AccentSoft, Theme.Accent, Theme.Accent)
                    : (Color.Transparent, Color.Transparent, Theme.BorderStrong, Theme.TextSecondary),
            ButtonKind.Ghost => _pressed
                ? (Theme.SurfaceAlt, Theme.SurfaceAlt, Color.Empty, Theme.Text)
                : _hover
                    ? (Theme.SurfaceAlt, Theme.SurfaceAlt, Color.Empty, Theme.Text)
                    : (Color.Transparent, Color.Transparent, Color.Empty, Theme.TextSecondary),
            ButtonKind.Danger => _pressed
                ? (Theme.DangerSoft, Theme.DangerSoft, Theme.Danger, Theme.Danger)
                : _hover
                    ? (Theme.DangerHover, Theme.DangerHover, Theme.Danger, Theme.Danger)
                    : (Theme.Surface, Theme.Surface, Theme.DangerBorder, Theme.DangerText),
            _ => (Theme.Surface, Theme.Surface, Theme.Border, Theme.Text),
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Paint the real backdrop first: the button's own corners are rounded,
        // so the pixels outside the shape must come from the surface behind it
        // rather than from whatever the window happened to hold.
        using (var backdrop = new SolidBrush(Theme.ResolveBackdrop(this)))
        {
            g.FillRectangle(backdrop, ClientRectangle);
        }

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var (fill, fill2, border, fore) = Palette();

        // Pressed state nudges the surface down by one pixel for feedback.
        if (_pressed && Kind != ButtonKind.Ghost && Kind != ButtonKind.Outline)
        {
            bounds.Offset(0, 1);
            bounds.Height -= 1;
        }

        if (fill != Color.Transparent)
        {
            using var path = Theme.RoundedRect(bounds, Radius);
            if (fill != fill2)
            {
                using var brush = new LinearGradientBrush(bounds, fill, fill2, LinearGradientMode.Vertical);
                g.FillPath(brush, path);
            }
            else
            {
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
            }

            // Crisp top highlight keeps the primary button from looking flat.
            if (Kind == ButtonKind.Primary && Enabled)
            {
                using var highlight = new Pen(Color.FromArgb(48, Color.White));
                var inset = Math.Max(6, Radius);
                g.DrawLine(highlight, bounds.X + inset, bounds.Y + 1, bounds.Right - inset, bounds.Y + 1);
            }
        }

        if (border != Color.Empty)
        {
            Theme.DrawRounded(g, bounds, Radius, border, 1f);
        }

        if (Focused && ShowFocusCues && Enabled)
        {
            var focusBounds = Rectangle.Inflate(bounds, -1, -1);
            using var path = Theme.RoundedRect(focusBounds, Math.Max(2, Radius - 1));
            using var pen = new Pen(Color.FromArgb(120, Theme.Accent), 2f);
            g.DrawPath(pen, path);
        }

        // ---- Content -------------------------------------------------------
        var textFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
                        TextFormatFlags.VerticalCenter;

        var textWidth = string.IsNullOrEmpty(Text)
            ? 0
            : TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), textFlags).Width;

        var glyphWidth = string.IsNullOrEmpty(Glyph)
            ? 0
            : TextRenderer.MeasureText(Glyph, Theme.IconSmall, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding).Width + Theme.SpacingSm;

        var totalWidth = textWidth + glyphWidth;
        var startX = Math.Max(Theme.SpacingSm, (Width - totalWidth) / 2);

        if (!string.IsNullOrEmpty(Glyph))
        {
            var glyphRect = new Rectangle(startX, bounds.Y, glyphWidth - Theme.SpacingSm, bounds.Height);
            TextRenderer.DrawText(g, Glyph, Theme.IconSmall, glyphRect, fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            startX += glyphWidth;
        }

        if (!string.IsNullOrEmpty(Text))
        {
            var textRect = new Rectangle(startX, bounds.Y, Math.Max(0, Width - startX - Theme.SpacingSm), bounds.Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fore, textFlags);
        }
    }
}
