using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Diagnostics.CodeAnalysis;

namespace CSLittleHelper;

/// <summary>
/// A compact status capsule used for account and computer health badges.
/// </summary>
internal sealed class Pill : Control
{
    private Color _fillColor = Theme.SuccessSoft;
    private Color _textColor = Theme.Success;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor
    {
        get => _fillColor;
        set { _fillColor = value;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TextColor
    {
        get => _textColor;
        set { _textColor = value;
            Invalidate(); }
    }

    public Pill()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Theme.CaptionStrong;
        Height = 30;
        Margin = new Padding(0);
        TabStop = false;
        Width = 90;
    }

    public void SetTone(AlertTone tone)
    {
        var (fill, _, fore) = Theme.Tone(tone);
        FillColor = fill;
        TextColor = fore;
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

    private void ResizeToContent()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return;
        }

        var width = TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 28;
        Width = Math.Max(64, width);
        Height = 30;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRounded(e.Graphics, bounds, Height / 2, FillColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, TextColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}
