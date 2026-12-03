
using System.Drawing;

namespace FestivalManager.WinFormsApp;

internal static class UiTheme
{
    // Define the visual palette in one class so page controls share the
    // same background, sidebar and accent colours. This reduces
    // inconsistent styling between independently rendered screens.
    public static readonly Color Background = Color.FromArgb(245, 247, 251);
    public static readonly Color Sidebar = Color.FromArgb(15, 23, 42);
    public static readonly Color SidebarHover = Color.FromArgb(29, 43, 65);
    public static readonly Color SidebarActive = Color.FromArgb(25, 61, 70);
    public static readonly Color Accent = Color.FromArgb(8, 156, 144);
    public static readonly Color AccentHover = Color.FromArgb(0, 125, 117);
    public static readonly Color Ink = Color.FromArgb(24, 37, 56);
    public static readonly Color Muted = Color.FromArgb(100, 116, 139);
    public static readonly Color Line = Color.FromArgb(222, 229, 237);
    public static readonly Color Danger = Color.FromArgb(187, 52, 70);
    public static readonly Color SoftAccent = Color.FromArgb(227, 247, 243);
    // Reserve distinct accent colours for visual comparisons, including
    // the role composition chart. Colours are reused from the shared
    // theme rather than hardcoded in every page.
    public static readonly Color Blue = Color.FromArgb(91, 109, 238);
    public static readonly Color Amber = Color.FromArgb(226, 153, 55);
    public static readonly Color Purple = Color.FromArgb(149, 93, 192);

    // Unified, accessible grid palette. Header and selected-header colors are both
    // set explicitly to prevent the bright Windows-default blue focus header.
    public static readonly Color TableHeader = Color.FromArgb(15, 39, 68);       // #0F2744
    public static readonly Color TableText = Color.FromArgb(31, 41, 55);        // #1F2937
    public static readonly Color TableStripe = Color.FromArgb(246, 248, 251);   // #F6F8FB
    public static readonly Color TableDivider = Color.FromArgb(222, 229, 237);  // #DEE5ED
    public static readonly Color TableSelection = Color.FromArgb(217, 243, 238);// #D9F3EE
    public static readonly Color TableMoney = Color.FromArgb(238, 249, 246);    // #EEF9F6
    public static readonly Color TableMoneyInk = Color.FromArgb(17, 94, 89);    // #115E59

    // Apply a shared appearance and selection behaviour to all table
    // views. Explicitly style header cells and newly added columns so
    // system selection colours do not override the application's palette
    // when focus changes.
    /// <summary>
    /// Style every grid consistently (People, Tasks, Finance, Activity), including
    /// dynamically-added columns. Explicit header selection colors avoid a bright
    /// blue header when the first row/cell has keyboard focus.
    /// </summary>
    public static void StyleDataGrid(DataGridView grid, bool compact = false)
    {
        // Disable the system header appearance before applying the custom
        // palette. Full-row single selection supports actions on one logical
        // record at a time.
        grid.EnableHeadersVisualStyles = false;
        grid.BorderStyle = BorderStyle.None;
        grid.BackgroundColor = Color.White;
        grid.GridColor = TableDivider;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.RowHeadersVisible = false;
        grid.AllowUserToResizeRows = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        // Use fixed header and row heights suitable for the chosen density.
        // Compact tables receive shorter rows while keeping the same visual
        // and selection behaviour.
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = compact ? 40 : 46;
        grid.RowTemplate.Height = compact ? 38 : 44;
        grid.Font = Font(compact ? 9.2f : 9.4f);

        // Set explicit colours for both normal and selected headers. This
        // prevents keyboard focus from replacing the intended dark header
        // with the Windows default selection colour.
        grid.ColumnHeadersDefaultCellStyle.BackColor = TableHeader;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = TableHeader;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.White;
        grid.ColumnHeadersDefaultCellStyle.Font = Font(9, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(9, 0, 6, 0);

        // Configure data rows and selection colours independently from
        // header styles. Alternating rows help operators follow long records
        // across several columns.
        grid.DefaultCellStyle.BackColor = Color.White;
        grid.DefaultCellStyle.ForeColor = TableText;
        grid.DefaultCellStyle.SelectionBackColor = TableSelection;
        grid.DefaultCellStyle.SelectionForeColor = TableHeader;
        grid.DefaultCellStyle.Padding = new Padding(9, 0, 7, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = TableStripe;
        grid.AlternatingRowsDefaultCellStyle.ForeColor = TableText;
        grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = TableSelection;
        grid.AlternatingRowsDefaultCellStyle.SelectionForeColor = TableHeader;

        // Apply the same header formatting to each individual column.
        // Column-level defaults can otherwise override the grid-wide header
        // appearance.
        void StyleHeader(DataGridViewColumn column)
        {
            column.HeaderCell.Style.BackColor = TableHeader;
            column.HeaderCell.Style.ForeColor = Color.White;
            column.HeaderCell.Style.SelectionBackColor = TableHeader;
            column.HeaderCell.Style.SelectionForeColor = Color.White;
            column.HeaderCell.Style.Font = Font(9, FontStyle.Bold);
        }

        // Style existing columns first and subscribe to new column
        // additions. Pages that rebuild their schemas retain the same header
        // appearance automatically.
        foreach (DataGridViewColumn column in grid.Columns)
            StyleHeader(column);
        grid.ColumnAdded += (_, e) => StyleHeader(e.Column);
    }

    // Clone the default cell style before applying right alignment,
    // two-decimal formatting and a distinct monetary colour. Skip
    // missing columns safely and preserve the base grid style for
    // non-financial values.
    /// <summary>Emphasize money without using saturated highlight colors.</summary>
    public static void StyleMoneyColumn(DataGridView grid, string name)
    {
        if (!grid.Columns.Contains(name)) return;
        var column = grid.Columns[name];
        // Clone rather than mutate the shared grid defaults. Financial
        // emphasis should affect only the named amount column, leaving
        // contact and status columns unchanged.
        var cellStyle = (DataGridViewCellStyle)grid.DefaultCellStyle.Clone();
        cellStyle.Format = "N2";
        cellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        cellStyle.BackColor = TableMoney;
        cellStyle.ForeColor = TableMoneyInk;
        cellStyle.SelectionBackColor = TableSelection;
        cellStyle.SelectionForeColor = TableHeader;
        cellStyle.Font = Font(9.3f, FontStyle.Bold);
        column.DefaultCellStyle = cellStyle;
    }

    // Centralise the typeface used by desktop controls. Using point
    // units gives Windows a consistent basis for font scaling when
    // display DPI changes, while callers choose the size and weight
    // appropriate to each label.
    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", size, style, GraphicsUnit.Point);

    // Create a non-auto-sized label that fills its layout cell. Set
    // consistent typography and default colours, and use ellipsis to
    // keep long captions from overflowing their allotted area.
    public static Label Text(string text, float size = 9.5f, Color? color = null, bool bold = false)
    {
        return new Label
        {
            AutoSize = false,
            // Labels created inside TableLayoutPanel must occupy the entire cell.
            // Without DockStyle.Fill, WinForms leaves them at their default 100x23
            // size, clipping headings and even large numeric values at 125% DPI.
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            AutoEllipsis = true,
            Text = text,
            Font = Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color ?? Ink,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
    }

    // Build a themed command button and select its colours according to
    // primary or destructive intent. Maintain consistent padding,
    // pointer feedback and flat appearance across different pages
    // without duplicating styling code.
    public static Button Button(string label, bool primary = false, bool destructive = false)
    {
        Color bg = primary ? Accent : Color.White;
        Color fg = primary ? Color.White : destructive ? Danger : Ink;
        var button = new Button
        {
            Text = label,
            Font = Font(9.3f, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = fg,
            Cursor = Cursors.Hand,
            Height = 39,
            Width = 120,
            Margin = new Padding(4),
            Padding = new Padding(4, 0, 4, 0),
            UseVisualStyleBackColor = false,
            UseMnemonic = false
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Line;
        button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Background;
        return button;
    }

    // Create a padded white container for a card or section. Draw its
    // outline when the panel paints so it follows the current client
    // dimensions rather than requiring fixed border coordinates.
    public static Panel Surface(int padding = 16)
    {
        var panel = new Panel { BackColor = Color.White, Padding = new Padding(padding) };
        panel.Paint += (_, e) =>
        {
            if (panel.ClientSize.Width <= 1 || panel.ClientSize.Height <= 1) return;
            using var pen = new Pen(Line, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.ClientSize.Width - 1, panel.ClientSize.Height - 1);
        };
        return panel;
    }

    // Return a background-coloured spacing control. The caller
    // determines the requested height, letting table layouts separate
    // sections without using empty text labels or unrelated controls.
    public static Panel Gap(int height) => new() { BackColor = Background, Height = height, Dock = DockStyle.Fill };
}
