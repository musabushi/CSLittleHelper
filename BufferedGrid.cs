namespace CSLittleHelper;

/// <summary>
/// DataGridView with double buffering, a modern flat style and row hover.
/// </summary>
internal sealed class BufferedGrid : DataGridView
{
    private int _hoverRow = -1;

    public BufferedGrid()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        ReadOnly = true;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        RowHeadersVisible = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        MultiSelect = false;
        BackgroundColor = Theme.Surface;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        GridColor = Theme.Border;
        EnableHeadersVisualStyles = false;
        ColumnHeadersHeight = 42;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        RowTemplate.Height = 36;
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        DefaultCellStyle = new DataGridViewCellStyle
        {
            WrapMode = DataGridViewTriState.True,
            Padding = new Padding(12, 6, 12, 6),
            Font = Theme.BodyMedium,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            SelectionBackColor = Theme.Selection,
            SelectionForeColor = Theme.Text,
        };
        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.SurfaceAlt };
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.TextSecondary,
            Font = Theme.CaptionStrong,
            Padding = new Padding(12, 7, 12, 7),
            SelectionBackColor = Theme.SurfaceAlt,
            SelectionForeColor = Theme.TextSecondary,
        };

        CellMouseEnter += (_, e) => SetHoverRow(e.RowIndex);
        CellMouseLeave += (_, _) =>
        {
            if (!RectangleToScreen(ClientRectangle).Contains(Cursor.Position))
            {
                SetHoverRow(-1);
            }
        };
        MouseLeave += (_, _) => SetHoverRow(-1);
        RowsRemoved += (_, _) => _hoverRow = -1;
        DataSourceChanged += (_, _) => _hoverRow = -1;
    }

    private void SetHoverRow(int rowIndex)
    {
        if (rowIndex == _hoverRow)
        {
            return;
        }

        if (_hoverRow >= 0 && _hoverRow < Rows.Count)
        {
            Rows[_hoverRow].DefaultCellStyle.BackColor = Color.Empty;
        }

        _hoverRow = rowIndex;
        if (_hoverRow >= 0 && _hoverRow < Rows.Count)
        {
            Rows[_hoverRow].DefaultCellStyle.BackColor = Theme.RowHover;
        }
    }
}
