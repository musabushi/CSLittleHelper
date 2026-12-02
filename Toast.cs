using System.Drawing.Drawing2D;

namespace CSLittleHelper;

internal enum ToastKind
{
    Success,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Lightweight, non-blocking success and information notifications.
/// Toasts are owned windows so they float above the application without
/// stealing focus, and they reposition with the main window.
/// </summary>
internal static class Toast
{
    private const int MaxVisible = 4;
    private static readonly List<ToastForm> Open = new();

    public static void Show(Form? owner, string message, ToastKind kind = ToastKind.Success, string? detail = null)
    {
        if (owner is null || owner.IsDisposed || !owner.IsHandleCreated)
        {
            return;
        }

        Open.RemoveAll(toast => toast.IsDisposed);
        while (Open.Count >= MaxVisible)
        {
            Open[0].Close();
            Open.RemoveAt(0);
        }

        var toast = new ToastForm(owner, message, detail, kind);
        Open.Add(toast);
        toast.FormClosed += (_, _) =>
        {
            owner.LocationChanged -= toast.OnOwnerChanged;
            owner.SizeChanged -= toast.OnOwnerChanged;
            Open.Remove(toast);
            Reposition(owner);
        };
        owner.LocationChanged += toast.OnOwnerChanged;
        owner.SizeChanged += toast.OnOwnerChanged;
        toast.Show(owner);
        Reposition(owner);
    }

    internal static void Reposition(Form owner)
    {
        if (owner.IsDisposed)
        {
            return;
        }

        var client = owner.RectangleToScreen(owner.ClientRectangle);
        var scale = Math.Max(1F, owner.DeviceDpi / 96F);
        var right = client.Right - (int)(20 * scale);
        var bottom = client.Bottom - (int)(48 * scale);

        foreach (var toast in Open.Where(item => !item.IsDisposed).Reverse())
        {
            toast.Location = new Point(right - toast.Width, bottom - toast.Height);
            bottom -= toast.Height + (int)(10 * scale);
        }
    }
}

internal sealed class ToastForm : Form
{
    private readonly Form _owner;
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 16 };
    private readonly Color _accent;
    private readonly Color _iconColor;
    private DateTime _holdUntil;
    private int _phase;

    public ToastForm(Form owner, string message, string? detail, ToastKind kind)
    {
        _owner = owner;
        var scale = Math.Max(1F, owner.DeviceDpi / 96F);
        (_accent, _iconColor) = kind switch
        {
            ToastKind.Success => (Theme.Success, Theme.Success),
            ToastKind.Warning => (Theme.Warning, Theme.Warning),
            ToastKind.Error => (Theme.Danger, Theme.Danger),
            _ => (Theme.Accent, Theme.Accent),
        };
        var glyph = kind switch
        {
            ToastKind.Success => Theme.GlyphCheck,
            ToastKind.Warning => Theme.GlyphWarning,
            ToastKind.Error => Theme.GlyphError,
            _ => Theme.GlyphInfo,
        };

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Surface;
        DoubleBuffered = true;
        Padding = new Padding(0);

        var padding = (int)(16 * scale);
        var iconWidth = (int)(30 * scale);
        var closeWidth = (int)(24 * scale);
        var width = (int)(384 * scale);
        var textWidth = width - padding * 2 - iconWidth - closeWidth;
        var titleSize = TextRenderer.MeasureText(message, Theme.BodyStrong,
            new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var detailSize = string.IsNullOrWhiteSpace(detail)
            ? Size.Empty
            : TextRenderer.MeasureText(detail, Theme.Small,
                new Size(textWidth, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var height = padding * 2 + titleSize.Height +
                     (detailSize.Height > 0 ? detailSize.Height + (int)(4 * scale) : 0);

        ClientSize = new Size(width, Math.Max((int)(64 * scale), height));
        Opacity = 0;

        var icon = new Label
        {
            Text = glyph,
            Font = Theme.IconLarge,
            ForeColor = _iconColor,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(padding, padding, iconWidth, titleSize.Height),
            TextAlign = ContentAlignment.TopLeft,
            UseMnemonic = false,
        };
        var title = new Label
        {
            Text = message,
            Font = Theme.BodyStrong,
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(padding + iconWidth, padding, textWidth, titleSize.Height),
            UseMnemonic = false,
        };
        var close = new Label
        {
            Text = Theme.GlyphClear,
            Font = Theme.IconSmall,
            ForeColor = Theme.TextMuted,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(width - padding - closeWidth, padding, closeWidth, (int)(20 * scale)),
            TextAlign = ContentAlignment.TopRight,
            Cursor = Cursors.Hand,
        };
        close.Click += (_, _) => Close();

        Controls.AddRange([icon, title, close]);
        if (detailSize.Height > 0)
        {
            var detailLabel = new Label
            {
                Text = detail,
                Font = Theme.Small,
                ForeColor = Theme.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(padding + iconWidth, padding + titleSize.Height + (int)(4 * scale),
                    textWidth, detailSize.Height),
                UseMnemonic = false,
            };
            Controls.Add(detailLabel);
        }

        Click += (_, _) => Close();
        icon.Click += (_, _) => Close();
        title.Click += (_, _) => Close();

        _animation.Tick += (_, _) => Advance();
        Shown += (_, _) =>
        {
            UpdateRegion();
            _holdUntil = DateTime.UtcNow.AddMilliseconds(3800);
            _animation.Start();
        };
        Resize += (_, _) => UpdateRegion();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            parameters.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    internal void OnOwnerChanged(object? sender, EventArgs e) => Toast.Reposition(_owner);

    private void Advance()
    {
        if (IsDisposed)
        {
            return;
        }

        switch (_phase)
        {
            case 0:
                Opacity = Math.Min(1, Opacity + 0.16);
                if (Opacity >= 1)
                {
                    _phase = 1;
                }

                break;
            case 1:
                if (DateTime.UtcNow >= _holdUntil)
                {
                    _phase = 2;
                }

                break;
            default:
                Opacity = Math.Max(0, Opacity - 0.1);
                if (Opacity <= 0)
                {
                    _animation.Stop();
                    Close();
                }

                break;
        }
    }

    private void UpdateRegion()
    {
        var old = Region;
        Region = new Region(Theme.RoundedRect(new Rectangle(0, 0, Width, Height), 12));
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawRounded(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), 12, Theme.Border);
        Theme.FillRounded(e.Graphics, new Rectangle(0, 0, 5, Height - 1), 3, _accent);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Dispose();
        }

        base.Dispose(disposing);
    }
}
