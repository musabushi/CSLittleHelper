using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using Krypton.Toolkit;

namespace CSLittleHelper;

/// <summary>
/// Messaging page - placeholder for future messaging functionality.
/// </summary>
internal sealed class MessagingPage : Panel
{
    private readonly Action<string> _setStatus;

    private readonly Label _statusLabel = new() { Text = "Messaging features coming soon.", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.TextSecondary, Font = Theme.Body };

    public MessagingPage(Action<string> setStatus)
    {
        _setStatus = setStatus;
        Dock = DockStyle.Fill;
        BackColor = Theme.Page;
        Build();
    }

    private void Build()
    {
        var mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            BackColor = Theme.Page,
            Padding = new Padding(0),
        };

        var card = new CardPanel
        {
            Dock = DockStyle.Fill,
            Radius = Theme.CardRadius,
            Padding = new Padding(40),
            Margin = new Padding(50),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var icon = new Label
        {
            Text = "\uE724",
            Font = new Font("Segoe Fluent Icons", 48F),
            ForeColor = Theme.Accent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface,
        };

        var title = new Label
        {
            Text = "Messaging",
            Dock = DockStyle.Fill,
            Font = Theme.Title,
            ForeColor = Theme.Text,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface,
        };

        var note = new Label
        {
            Text = "Messaging features (Teams, Skype, Email integration) are planned for a future release.\nCurrently this page shows user contact information from the directory.",
            Dock = DockStyle.Fill,
            Font = Theme.Body,
            ForeColor = Theme.TextSecondary,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Theme.Surface,
        };

        layout.Controls.Add(icon, 0, 0);
        layout.Controls.Add(title, 0, 1);
        layout.Controls.Add(note, 0, 2);
        card.Controls.Add(layout);

        mainLayout.Controls.Add(card, 0, 0);
        Controls.Add(mainLayout);
    }
}