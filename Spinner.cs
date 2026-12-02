using System.Drawing.Drawing2D;

namespace CSLittleHelper;

/// <summary>
/// Small indeterminate progress indicator used instead of a wait cursor.
/// </summary>
internal sealed class Spinner : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 65 };
    private float _angle;

    public Spinner()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(16, 16);
        BackColor = Theme.Surface;
        TabStop = false;
        Visible = false;
        _timer.Tick += (_, _) =>
        {
            _angle = (_angle + 28) % 360;
            Invalidate();
        };
    }

    public void Start()
    {
        if (!_timer.Enabled)
        {
            _timer.Start();
        }

        Visible = true;
    }

    public void Stop()
    {
        _timer.Stop();
        Visible = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        using var track = new Pen(Theme.Border, 2F);
        e.Graphics.DrawEllipse(track, bounds);
        using var arc = new Pen(Theme.Accent, 2F) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        e.Graphics.DrawArc(arc, bounds, _angle, 100);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
