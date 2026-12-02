namespace CSLittleHelper;

/// <summary>
/// Builds the slim strip that sits between the page header and the content
/// card: a quiet section label on the left and right-aligned actions. Keeping
/// this in one place stops each page from inventing its own spacing.
/// </summary>
internal static class PageToolbar
{
    public static Control Create(string caption, params Control[] actions)
    {
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0),
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var captionLabel = new Label
        {
            Text = caption,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.CaptionStrong,
            ForeColor = Theme.TextMuted,
            AutoEllipsis = true,
            Margin = new Padding(2, 0, Theme.SpacingMd, 0),
        };
        host.Controls.Add(captionLabel, 0, 0);

        var flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Page,
            Margin = new Padding(0),
            Padding = new Padding(0),
            Anchor = AnchorStyles.Right,
        };
        foreach (var action in actions)
        {
            flow.Controls.Add(action);
        }

        host.Controls.Add(flow, 1, 0);
        return host;
    }
}
