namespace CSLittleHelper;

/// <summary>
/// A quiet, centred placeholder shown on top of an empty grid so a page never
/// reads as a large blank rectangle before any data has been loaded.
/// </summary>
internal static class EmptyState
{
    public static Panel Create(string glyph, string title, string hint)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var icon = new Label
        {
            Text = glyph,
            Dock = DockStyle.Fill,
            Font = Theme.IconLarge,
            ForeColor = Theme.BorderStrong,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            Margin = new Padding(0),
        };

        var heading = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = Theme.BodyStrong,
            ForeColor = Theme.TextSecondary,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            Margin = new Padding(0),
        };

        var sub = new Label
        {
            Text = hint,
            Dock = DockStyle.Fill,
            Font = Theme.Small,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.TopCenter,
            AutoSize = false,
            Margin = new Padding(0),
        };

        layout.Controls.Add(icon, 0, 1);
        layout.Controls.Add(heading, 0, 2);
        layout.Controls.Add(sub, 0, 3);
        panel.Controls.Add(layout);
        return panel;
    }
}
