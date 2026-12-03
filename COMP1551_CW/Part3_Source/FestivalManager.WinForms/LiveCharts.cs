
using System.Drawing;
using System.Drawing.Drawing2D;

namespace FestivalManager.WinFormsApp;

internal abstract class SmoothChart : Control
{
    // Configure owner-drawn chart controls to fill their parent and
    // repaint on resizing. Double buffering reduces flicker when Windows
    // redraws the chart, while a shared base class keeps both
    // visualisations consistent.
    protected SmoothChart()
    {
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    // Clear the chart surface before foreground rendering. A white
    // background ensures that old chart pixels do not remain visible
    // after a resize or a change in the displayed data.
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.White);
    }

    // Render a single-line chart label within a supplied rectangle.
    // Ignore non-positive bounds and use end ellipsis for long labels so
    // text remains inside the available chart or legend area.
    protected static void DrawLabel(Graphics graphics, string value, Font font, Color color,
        Rectangle bounds, TextFormatFlags align = TextFormatFlags.Left)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        TextRenderer.DrawText(graphics, value, font, bounds, color,
            align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

/// <summary>Live role mix. The visual values are computed from service-backed people counts.</summary>
internal sealed class RoleDonutChart : SmoothChart
{
    // Store role counts, labels and colours in parallel arrays. Each
    // index represents the same role throughout the drawing routine and
    // the legend.
    private readonly int[] _counts;
    private readonly string[] _names = { "Performers", "Crew", "Vendors" };
    private readonly Color[] _colors = { UiTheme.Blue, UiTheme.Amber, UiTheme.Purple };

    // Capture the three role counts in the same order as their labels
    // and colours. Clamp negative values defensively and provide an
    // accessible control name identifying the visualisation's purpose.
    public RoleDonutChart(int performer, int crew, int vendor)
    {
        _counts = new[] { Math.Max(0, performer), Math.Max(0, crew), Math.Max(0, vendor) };
        AccessibleName = "People by role donut chart";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        // Enable antialiasing for manually drawn chart shapes. Smoother
        // edges improve the readability of curves and bars without changing
        // the underlying numeric values.
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // Avoid drawing the donut and its legend into an unusably small
        // rectangle. The control will repaint when its size becomes
        // sufficient again.
        if (ClientSize.Width < 170 || ClientSize.Height < 90) return;
        // Calculate the population from the supplied role counts. A zero
        // total is handled explicitly before calculating the proportional
        // sector angles.
        int total = _counts.Sum();
        int size = Math.Min(184, Math.Min(ClientSize.Height - 20, (int)(ClientSize.Width * .43)));
        size = Math.Max(68, size);
        int x = 8, y = (ClientSize.Height - size) / 2;
        // Define the outer chart bounds from the available client size.
        // Paint a neutral circle first so the empty-data case still has a
        // visible chart structure.
        var ring = new Rectangle(x, y, size, size);
        using (var empty = new SolidBrush(UiTheme.Line)) g.FillEllipse(empty, ring);
        // Draw proportional sectors only when at least one role has records.
        // Each sweep represents that role's fraction of the total 360-degree
        // circle.
        if (total > 0)
        {
            float start = -90;
            for (int i = 0; i < _counts.Length; ++i)
            {
                // Skip empty sectors rather than creating zero-width graphics. Start
                // the next sector at the accumulated angle of the preceding
                // non-empty role.
                if (_counts[i] == 0) continue;
                float sweep = 360f * _counts[i] / total;
                using var brush = new SolidBrush(_colors[i]);
                g.FillPie(brush, ring, start, sweep);
                start += sweep;
            }
        }
        // Overlay a white inner circle to convert the pie into a donut. The
        // centre provides a dedicated area for the total population label.
        int hole = (int)(size * .60);
        var inner = new Rectangle(x + (size - hole) / 2, y + (size - hole) / 2, hole, hole);
        using (var center = new SolidBrush(Color.White)) g.FillEllipse(center, inner);
        // Create drawing fonts for the centre count and its label, disposing
        // them when rendering finishes. The control should not accumulate
        // graphics resources across repaint events.
        using var valueFont = UiTheme.Font(22, FontStyle.Bold);
        using var smallFont = UiTheme.Font(8.5f);
        DrawLabel(g, total.ToString("N0"), valueFont, UiTheme.Ink,
            new Rectangle(inner.X, inner.Y + (hole - 58) / 2, inner.Width, 38),
            TextFormatFlags.HorizontalCenter);
        DrawLabel(g, "PEOPLE", smallFont, UiTheme.Muted,
            new Rectangle(inner.X, inner.Y + (hole - 58) / 2 + 37, inner.Width, 20),
            TextFormatFlags.HorizontalCenter);
        int left = x + size + 20;
        // Measure the available legend area after reserving the donut width.
        // Suppress the legend if it would be too narrow for readable names
        // and amounts.
        int remaining = ClientSize.Width - left - 4;
        if (remaining < 65) return;
        using var nameFont = UiTheme.Font(9.2f, FontStyle.Bold);
        using var amountFont = UiTheme.Font(8.6f);
        int spacing = Math.Max(29, Math.Min(48, (ClientSize.Height - 8) / 3));
        int legendTop = Math.Max(0, (ClientSize.Height - spacing * 3) / 2);
        // Draw each legend marker with the same colour as its sector. Show
        // both the exact count and percentage, including zero shares for
        // empty roles.
        for (int i = 0; i < _names.Length; ++i)
        {
            int top = legendTop + i * spacing;
            using var dot = new SolidBrush(_colors[i]);
            g.FillEllipse(dot, left, top + 7, 10, 10);
            int labelX = left + 17;
            DrawLabel(g, _names[i], nameFont, UiTheme.Ink,
                new Rectangle(labelX, top, remaining - 18, 21));
            string share = total == 0 ? "0%" : $"{100d * _counts[i] / total:0}%";
            DrawLabel(g, $"{_counts[i]} people  ·  {share}", amountFont, UiTheme.Muted,
                new Rectangle(labelX, top + 20, remaining - 18, 21));
        }
    }
}

/// <summary>Top six amounts within one consistent accounting unit.</summary>
internal sealed class MoneyBarChart : SmoothChart
{
    // Store a bounded snapshot of the values and their labels for the
    // financial chart. Its caller is responsible for supplying amounts
    // within a consistent accounting period.
    private readonly (string Name, decimal Amount)[] _items;
    private readonly Color _accent;

    // Capture up to six caller-supplied amounts, retaining their names
    // and a common accent colour. Clamp negative figures for drawing and
    // keep the chart restricted to one financial unit at a time.
    public MoneyBarChart(IEnumerable<(string Name, decimal Amount)> items, Color accent)
    {
        _items = items.Take(6).Select(x => (x.Name, Math.Max(0m, x.Amount))).ToArray();
        _accent = accent;
        AccessibleName = "Financial comparison bar chart";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        // Enable antialiasing for manually drawn chart shapes. Smoother
        // edges improve the readability of curves and bars without changing
        // the underlying numeric values.
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (ClientSize.Width < 110 || ClientSize.Height < 55) return;
        // Display an informative empty state rather than attempting to
        // calculate the maximum of an empty collection. No artificial bar is
        // shown when no values exist.
        if (_items.Length == 0)
        {
            using var emptyFont = UiTheme.Font(10);
            DrawLabel(g, "No matching people to chart yet.", emptyFont, UiTheme.Muted,
                new Rectangle(8, 0, ClientSize.Width - 16, ClientSize.Height),
                TextFormatFlags.HorizontalCenter);
            return;
        }

        // Keep name labels and monetary amounts visually distinct through
        // font weight. Both are drawn in bounded rectangles, independently
        // of the proportional bar beneath them.
        using var labelFont = UiTheme.Font(9);
        using var amountFont = UiTheme.Font(9, FontStyle.Bold);
        // Adapt each bar's row height to the current chart size. Bounds
        // checks inside the loop avoid drawing beyond the bottom of the
        // visible control.
        int rowHeight = Math.Min(45, Math.Max(26, (ClientSize.Height - 7) / _items.Length));
        int barHeight = 9;
        int left = 6, width = Math.Max(8, ClientSize.Width - 16);
        // Scale bars against the largest displayed amount, not against a
        // combined budget. When every amount is zero, use a zero fill width
        // instead of dividing by zero.
        decimal max = Math.Max(0m, _items.Max(x => x.Amount));
        for (int i = 0; i < _items.Length; ++i)
        {
            int top = 3 + i * rowHeight;
            if (top + 20 > ClientSize.Height) break;
            var item = _items[i];
            DrawLabel(g, item.Name, labelFont, UiTheme.Ink,
                new Rectangle(left, top, Math.Max(50, width - 126), 21));
            DrawLabel(g, item.Amount.ToString("N2"), amountFont, UiTheme.Ink,
                new Rectangle(left + Math.Max(50, width - 127), top, Math.Min(128, width), 21),
                TextFormatFlags.Right);
            int barY = top + 24;
            if (barY + barHeight > ClientSize.Height) break;
            using (var back = new SolidBrush(Color.FromArgb(236, 241, 247)))
                g.FillRectangle(back, left, barY, width, barHeight);
            // Calculate a proportional pixel width from the amount and maximum.
            // Keep the underlying numeric label visible even for zero or very
            // small amounts.
            int filled = max == 0m ? 0 : (int)Math.Round(width * (double)(item.Amount / max));
            if (filled > 0)
            {
                using var foreground = new SolidBrush(_accent);
                g.FillRectangle(foreground, left, barY, Math.Max(1, filled), barHeight);
            }
        }
    }
}
