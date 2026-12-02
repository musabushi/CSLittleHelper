using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// A rounded surface used for cards, toolbars and the navigation rail.
/// The panel paints its own background so rounded corners blend with the page.
/// </summary>
internal sealed class CardPanel : Panel
{
    private int _radius = Theme.CardRadius;
    private Color _fillColor = Theme.Surface;
    private Color _borderColor = Theme.Border;
    private bool _drawBorder = true;
    private int _elevation = 0;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius
    {
        get => _radius;
        set { _radius = value;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor
    {
        get => _fillColor;
        set { _fillColor = value;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor
    {
        get => _borderColor;
        set { _borderColor = value;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DrawBorder
    {
        get => _drawBorder;
        set { _drawBorder = value;
            Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Elevation
    {
        get => _elevation;
        set { _elevation = Math.Max(0, Math.Min(4, value));
            Invalidate(); }
    }

    // Legacy property for backward compatibility
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Obsolete("Use Elevation instead")]
    public bool Shadow
    {
        get => _elevation > 0;
        set { _elevation = value ? Theme.ElevationMd : Theme.ElevationNone;
            Invalidate(); }
    }

    public CardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Margin = new Padding(0);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var brush = new SolidBrush(Theme.ResolveBackdrop(this));
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // Fill background
        Theme.FillRounded(e.Graphics, bounds, Radius, FillColor);

        // Soft multi-layer drop shadow for elevation
        if (_elevation > 0 && bounds.Height > 12)
        {
            var shadowColor = Color.FromArgb(40, 0, 0, 0);
            for (int i = _elevation; i >= 1; i--)
            {
                var offset = i * 2;
                var shadowBounds = new Rectangle(
                    bounds.X + offset,
                    bounds.Y + offset,
                    bounds.Width - offset * 2,
                    bounds.Height - offset * 2);
                using var shadowPath = new GraphicsPath();
                shadowPath.AddLine(shadowBounds.X, shadowBounds.Y, shadowBounds.Right, shadowBounds.Y);
                shadowPath.AddLine(shadowBounds.Right, shadowBounds.Y, shadowBounds.Right, shadowBounds.Bottom);
                shadowPath.AddLine(shadowBounds.Right, shadowBounds.Bottom, shadowBounds.X, shadowBounds.Bottom);
                shadowPath.AddLine(shadowBounds.X, shadowBounds.Bottom, shadowBounds.X, shadowBounds.Y);
                using var shadowBrush = new SolidBrush(Color.FromArgb(30 - i * 4, 0, 0, 0));
                e.Graphics.FillPath(shadowBrush, shadowPath);
            }
        }

        // Draw border
        if (DrawBorder)
        {
            Theme.DrawRounded(e.Graphics, bounds, Radius, BorderColor);
        }
    }
}
