
using System.Drawing;
using System.Globalization;
using System.Text;

namespace FestivalManager.WinFormsApp;

public sealed partial class MainForm
{
    // Define the presentation fields used by the briefing table. This
    // projection adds formatted display values without modifying the
    // persisted FestivalTask model.
    private sealed class BriefingTaskRow
    {
        public string Scheduled { get; init; } = "";
        public string Task { get; init; } = "";
        public string Area { get; init; } = "";
        public string Owner { get; init; } = "";
        public string Priority { get; init; } = "";
        public string Status { get; init; } = "";
    }

    // Build a coordinator-facing overview of completion, overdue work
    // and missing assignments. Use the current task snapshot and one
    // local timestamp to derive consistent metrics and a bounded list of
    // upcoming or overdue open activities.
    private void RenderBriefing()
    {
        // Capture local time once per summary. All overdue comparisons
        // within this operation use the same reference instead of drifting
        // between individual calculations.
        var now = DateTime.Now;
        // Exclude completed tasks when identifying outstanding work.
        // Finished tasks contribute to the completion statistic but do not
        // belong in the operational priority queue.
        var open = _tasks.Where(t => t.Status != TaskProgress.Done).ToList();
        int overdue = open.Count(t => t.ScheduledAt < now);
        int unassigned = open.Count(t => t.OwnerId == null);
        int finished = _tasks.Count(t => t.Status == TaskProgress.Done);
        int dueSoon = open.Count(t => t.ScheduledAt >= now && t.ScheduledAt < now.AddDays(7));
        string completion = _tasks.Count == 0 ? "0%" : $"{100.0 * finished / _tasks.Count:0}%";

        // Arrange metrics, briefing text, the priority table and an
        // explanatory footer vertically. The table takes the flexible space
        // while the other sections keep their intended heights.
        var root = Table(4, 1);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 139));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));

        // Present completion, overdue, unassigned and upcoming counts
        // separately. These indicators answer different operational
        // questions, so a task may contribute to more than one metric.
        var metrics = Table(1, 4);
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < 4; i++)
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.Controls.Add(Metric("TASK COMPLETION", completion, $"{finished} of {_tasks.Count} tasks", UiTheme.Accent), 0, 0);
        metrics.Controls.Add(Metric("OVERDUE", overdue.ToString(), "Open items past due", UiTheme.Danger), 1, 0);
        metrics.Controls.Add(Metric("UNASSIGNED", unassigned.ToString(), "Open items need owners", UiTheme.Amber), 2, 0);
        metrics.Controls.Add(Metric("NEXT 7 DAYS", dueSoon.ToString(), "Upcoming open items", UiTheme.Blue), 3, 0);
        root.Controls.Add(metrics, 0, 0);

        // Separate narrative guidance and quick actions from the schedule
        // data. The summary explains whether tasks are unavailable, empty or
        // require attention.
        var briefingCard = UiTheme.Surface(18);
        briefingCard.Margin = new Padding(0, 12, 0, 11);
        briefingCard.Dock = DockStyle.Fill;
        var briefingLayout = Table(1, 2);
        briefingLayout.BackColor = Color.White;
        briefingLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        briefingLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        briefingLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Place the current operations message beneath its heading. Select
        // the message from extension availability and the outstanding-task
        // statistics.
        var summary = Table(2, 1);
        summary.BackColor = Color.White;
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        summary.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        summary.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        summary.Controls.Add(Heading("Today’s operations snapshot", 13), 0, 0);
        string message = !_extensionsReady
            ? "Tasks are not enabled yet. Run the optional migration before loading a task schedule."
            : _tasks.Count == 0
                ? "No tasks yet. Add a task or import the optional demo dataset.\nThis dashboard updates after Refresh."
                : overdue > 0
                    ? $"Attention needed: {overdue} overdue open task(s).\n{unassigned} open task(s) have no owner. Review the task board before the event."
                    : $"No overdue tasks right now. {dueSoon} open task(s) fall within the next seven days.\nReview assignments and keep deadlines up to date.";
        var summaryText = UiTheme.Text(message, 10, UiTheme.Muted);
        summaryText.AutoEllipsis = false;
        summaryText.TextAlign = ContentAlignment.TopLeft;
        summary.Controls.Add(summaryText, 0, 1);
        briefingLayout.Controls.Add(summary, 0, 0);
        // Provide quick access to task creation, clipboard summary and
        // export without requiring the coordinator to leave the briefing
        // screen.
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            BackColor = Color.White, Padding = new Padding(12, 0, 4, 0), WrapContents = false
        };
        var addTask = UiTheme.Button("+ New task", true); addTask.Width = 160;
        addTask.Height = 30; addTask.Margin = new Padding(2, 2, 2, 2);
        addTask.Click += (_, _) => TryOperation(CreateTask);
        var copy = UiTheme.Button("Copy briefing"); copy.Width = 160;
        copy.Height = 30; copy.Margin = new Padding(2, 2, 2, 2);
        copy.Click += (_, _) => TryOperation(CopyBriefing);
        var export = UiTheme.Button("Export Excel"); export.Width = 160;
        export.Height = 30; export.Margin = new Padding(2, 2, 2, 2);
        export.Click += (_, _) => ExportBriefingCsv();
        actions.Controls.Add(addTask); actions.Controls.Add(copy); actions.Controls.Add(export);
        briefingLayout.Controls.Add(actions, 1, 0);
        briefingCard.Controls.Add(briefingLayout);
        root.Controls.Add(briefingCard, 0, 1);

        // Show the priority queue in its own panel with a descriptive
        // heading. The list deliberately limits the number of open tasks to
        // keep urgent work readable.
        var upcomingCard = UiTheme.Surface(12);
        upcomingCard.Dock = DockStyle.Fill;
        var section = Table(2, 1);
        section.BackColor = Color.White;
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.Controls.Add(Heading("Priority queue  /  upcoming and overdue assignments", 12), 0, 0);
        // Reuse the core table styling and replace its default columns with
        // schedule-specific fields. The resulting rows represent briefing
        // data, not editable people records.
        var grid = CreateGrid();
        grid.Columns.Clear(); // CreateGrid defaults to People columns; Briefing has its own schema.
        grid.Columns.Add(Col("Scheduled", "SCHEDULED", 123));
        grid.Columns.Add(Col("Task", "TASK", 230));
        grid.Columns.Add(Col("Area", "AREA", 105));
        grid.Columns.Add(Col("Owner", "OWNER", 116));
        grid.Columns.Add(Col("Priority", "PRIORITY", 78));
        grid.Columns.Add(Col("Status", "STATUS", 94));
        // Sort outstanding work by scheduled time and show at most twelve
        // rows. Derive the overdue display label from the captured time,
        // leaving the stored task status unchanged.
        grid.DataSource = open.OrderBy(t => t.ScheduledAt).Take(12)
            .Select(t => new BriefingTaskRow
            {
                Scheduled = t.ScheduledAt.ToString("dd MMM yyyy HH:mm"),
                Task = t.Title, Area = t.Stage, Owner = OwnerName(t.OwnerId),
                Priority = t.Priority.ToString(),
                Status = t.ScheduledAt < now ? "OVERDUE" : t.Status == TaskProgress.InProgress ? "In progress" : "To do"
            }).ToList();
        // Highlight overdue status text so urgent assignments are easy to
        // identify. Check valid row and column indices before accessing the
        // bound item.
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
            if (grid.Columns[e.ColumnIndex].Name == "Status" &&
                grid.Rows[e.RowIndex].DataBoundItem is BriefingTaskRow row &&
                row.Status == "OVERDUE" && e.CellStyle is { } style)
            {
                style.ForeColor = UiTheme.Danger;
                style.Font = UiTheme.Font(9.2f, FontStyle.Bold);
            }
        };
        grid.ClearSelection();
        section.Controls.Add(grid, 0, 1);
        upcomingCard.Controls.Add(section);
        root.Controls.Add(upcomingCard, 0, 2);
        var foot = UiTheme.Text(_extensionsReady
            ? $"Showing up to 12 open tasks ordered by deadline  •  {_tasks.Count} total  •  All timestamps are local to this computer"
            : "Optional Tasks migration not installed. People and Finance still operate normally.", 9, UiTheme.Muted);
        foot.Padding = new Padding(6, 0, 0, 0);
        root.Controls.Add(foot, 0, 3);
        _pageHost.Controls.Add(root);
    }

    // Generate a compact plain-text operational summary from current
    // people and task snapshots. Include the local generation time,
    // aggregate counts and up to eight open activities ordered by
    // scheduled time for quick sharing.
    private string BriefingText()
    {
        // Capture local time once per summary. All overdue comparisons
        // within this operation use the same reference instead of drifting
        // between individual calculations.
        var now = DateTime.Now;
        // Exclude completed tasks when identifying outstanding work.
        // Finished tasks contribute to the completion statistic but do not
        // belong in the operational priority queue.
        var open = _tasks.Where(t => t.Status != TaskProgress.Done).OrderBy(t => t.ScheduledAt).ToList();
        // Assemble human-readable briefing lines rather than serialising the
        // domain objects. Include generation time and counts so recipients
        // can interpret the snapshot.
        var result = new List<string>
        {
            "FESTIVAL STUDIO | Operations Briefing",
            $"Generated: {now:yyyy-MM-dd HH:mm} (local)",
            $"People: {_people.Count} | Tasks: {_tasks.Count} | Open: {open.Count}",
            $"Overdue: {open.Count(t => t.ScheduledAt < now)} | Unassigned: {open.Count(t => t.OwnerId is null)}",
            "Upcoming work:"
        };
        // Limit the clipboard summary to eight open activities. A compact
        // list is easier to share than the full schedule, which is available
        // through export.
        foreach (var task in open.Take(8))
            result.Add($"- {task.ScheduledAt:dd MMM HH:mm} | {task.Title} | {OwnerName(task.OwnerId)} | {task.Priority}");
        if (open.Count == 0) result.Add("- No open tasks");
        return string.Join(Environment.NewLine, result);
    }

    // Place the generated operational briefing on the Windows clipboard
    // and update the status bar. The summary is derived from the current
    // in-memory data and does not change any database record.
    private void CopyBriefing()
    {
        Clipboard.SetText(BriefingText());
        SetStatus("Operations briefing copied to clipboard.");
    }

    // Allow the operator to export the scheduled activities in Excel or
    // CSV. The report includes all tasks ordered by time, while the
    // on-screen priority queue intentionally shows only a limited number
    // of open items.
    private void ExportBriefingCsv()
    {
        using var save = ExcelExportDialog("Export operations briefing", "festival_operations_briefing");
        if (save.ShowDialog(this) != DialogResult.OK) return;
        TryOperation(() =>
        {
            // Export the full schedule in chronological order, including
            // completed items. The export scope is intentionally broader than
            // the limited on-screen priority queue.
            var tasks = _tasks.OrderBy(t => t.ScheduledAt).ToList();
            // Use the common task column schema and row projection for Excel. In
            // CSV mode, encode individual text fields and use invariant date and
            // identifier formats.
            if (save.FilterIndex == 1)
            {
                ExcelReportWriter.Write(ExcelDestination(save), "Festival operations briefing",
                    $"Event schedule  •  {tasks.Count} tasks  •  Exported {DateTime.Now:yyyy-MM-dd HH:mm} (local)",
                    TaskColumns(), TaskRows(tasks));
            }
            else
            {
                var lines = new List<string> { "Task ID,Title,Area,Scheduled local,Priority,Status,Owner,Notes" };
                foreach (var task in tasks)
                    lines.Add(string.Join(",", task.Id.ToString(CultureInfo.InvariantCulture), CsvCell(task.Title),
                        CsvCell(task.Stage), CsvCell(task.ScheduledAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                        CsvCell(task.Priority.ToString()), CsvCell(task.Status.ToString()),
                        CsvCell(OwnerName(task.OwnerId)), CsvCell(task.Notes)));
                File.WriteAllLines(CsvDestination(save), lines, new UTF8Encoding(true));
            }
            SetStatus($"Operations briefing exported ({tasks.Count} tasks).");
            MessageBox.Show(this, "Operations briefing saved. Keep personal information secure.",
                "Export complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }
}
