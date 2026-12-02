using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Two-or-more segment toggle used for the directory choice. Keeps the
/// underlying radio buttons as the source of truth so existing logic is reused.
/// </summary>
internal sealed class SegmentedControl : Control
{
    private readonly string[] _items;
    private int _selectedIndex;

    public event EventHandler? SelectedIndexChanged;

    public SegmentedControl(params string[] items)
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _items = items.Length == 0 ? new[] { "Option" } : items;
        Height = Theme.ButtonHeight;
        Font = Theme.CaptionStrong;
        Cursor = Cursors.Hand;
        TabStop = true;
        ResizeToContent();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var next = Math.Clamp(value, 0, _items.Length - 1);
            if (next == _selectedIndex)
            {
                return;
            }

            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ResizeToContent()
    {
        var width = 0;
        foreach (var item in _items)
        {
            width += Math.Max(72, TextRenderer.MeasureText(item, Font,
                new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + 32);
        }

        Width = width + 6;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var segmentWidth = (Width - 6) / (float)_items.Length;
        var index = Math.Clamp((int)((e.X - 3) / segmentWidth), 0, _items.Length - 1);
        SelectedIndex = index;
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left)
        {
            SelectedIndex = Math.Max(0, _selectedIndex - 1);
        }
        else if (e.KeyCode == Keys.Right)
        {
            SelectedIndex = Math.Min(_items.Length - 1, _selectedIndex + 1);
        }
        else if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            SelectedIndex = _selectedIndex;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRounded(graphics, outer, Theme.ControlRadius, Theme.SurfaceSunken);
        Theme.DrawRounded(graphics, outer, Theme.ControlRadius, Theme.Border);

        var segmentWidth = (Width - 6) / (float)_items.Length;
        var selectedBounds = new Rectangle(3 + (int)Math.Round(segmentWidth * _selectedIndex), 3,
            (int)Math.Round(segmentWidth) - 1, Height - 7);
        Theme.FillRounded(graphics, selectedBounds, Math.Max(2, Theme.ControlRadius - 2), Theme.Surface);
        Theme.DrawRounded(graphics, selectedBounds, Math.Max(2, Theme.ControlRadius - 2), Theme.BorderStrong);

        for (var index = 0; index < _items.Length; index++)
        {
            var bounds = new Rectangle(3 + (int)Math.Round(segmentWidth * index), 0,
                (int)Math.Round(segmentWidth), Height);
            var selected = index == _selectedIndex;
            TextRenderer.DrawText(graphics, _items[index], Font, bounds,
                selected ? Theme.Text : Theme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        if (Focused && ShowFocusCues)
        {
            var focus = Rectangle.Inflate(outer, -3, -3);
            using var path = Theme.RoundedRect(focus, Math.Max(2, Theme.ControlRadius - 2));
            using var pen = new Pen(Theme.Accent) { DashStyle = DashStyle.Dot };
            graphics.DrawPath(pen, path);
        }
    }
}
