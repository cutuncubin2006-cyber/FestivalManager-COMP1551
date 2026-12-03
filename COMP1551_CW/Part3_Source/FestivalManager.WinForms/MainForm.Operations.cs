
using System.Drawing;
using System.Globalization;
using System.Text;
using MySqlConnector;
using FestivalManager.Models;

namespace FestivalManager.WinFormsApp;

public sealed partial class MainForm
{
    // Keep task-specific control references nullable because the task
    // page is created and disposed during navigation. Filter choices are
    // maintained separately from those UI objects.
    private DataGridView? _taskGrid;
    private Label? _taskEmptyState;
    private TextBox? _taskSearchBox;
    private ComboBox? _taskStatusBox;
    private ComboBox? _taskPriorityBox;
    private Label? _taskCount;
    private Button? _taskEdit;
    private Button? _taskDelete;
    private Button? _taskStart;
    private Button? _taskComplete;
    // Persist the task search and filter selections between page
    // rebuilds. Each selection index maps to the corresponding filter
    // choices in RenderTasks.
    private string _taskSearch = "";
    private int _taskStatusFilter;
    private int _taskPriorityFilter;

    // Release references to page-specific task controls when navigation
    // rebuilds the workspace. Keep filter values separate so the next
    // visit can reconstruct the screen without retaining disposed
    // control instances.
    private void ResetOperationsControls()
    {
        _taskGrid = null; _taskEmptyState = null;
        _taskSearchBox = null; _taskStatusBox = null; _taskPriorityBox = null;
        _taskCount = null; _taskEdit = null; _taskDelete = null; _taskStart = null; _taskComplete = null;
    }

    // Write optional application-level history after a completed
    // operation. Skip logging when the extension tables are unavailable;
    // audit failure is deliberately separate from the original person or
    // task database transaction.
    private void RecordAudit(string entity, int id, string action, string summary)
    {
        // Avoid querying optional operations tables when the migration has
        // not been detected. The core people directory remains independent
        // of these extension features.
        if (!_extensionsReady) return;
        try { _operations.WriteAudit(entity, id, action, summary); }
        catch (MySqlException)
        {
            // Best-effort audit: a logging failure must never roll back a completed
            // person transaction performed by the original repository.
            LogActivity("Audit unavailable; verify migration and privileges");
        }
    }

    // Explain how to enable the optional operations schema without
    // treating missing extension tables as a failure of core people
    // management. Provide a refresh command that rechecks availability
    // after the operator runs the migration.
    private Control MissingExtensionPage(string feature)
    {
        var card = UiTheme.Surface(25);
        card.Dock = DockStyle.Fill;
        // Arrange the migration explanation, instructions and refresh action
        // in separate rows. The operator can return to the task or audit
        // page after enabling the schema.
        var content = Table(5, 1);
        content.BackColor = Color.White;
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 130));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.Controls.Add(Heading($"Enable {feature}", 19), 0, 0);
        var why = UiTheme.Text("This optional module uses two additional MySQL tables. Your existing people and their records remain unchanged.",
            11, UiTheme.Muted);
        content.Controls.Add(why, 0, 1);
        var details = UiTheme.Text("1. Open MySQL Workbench as root.\n" +
            "2. Open Database/001_operations_extensions.sql from this package.\n" +
            "3. Execute all statements; they only create missing tables.\n" +
            "4. Return here and select Refresh.", 10, UiTheme.Ink);
        details.TextAlign = ContentAlignment.TopLeft;
        details.AutoEllipsis = false;
        content.Controls.Add(details, 0, 2);
        var refresh = UiTheme.Button("Check again", true);
        refresh.Width = 145; refresh.Dock = DockStyle.Left;
        refresh.Click += (_, _) => RefreshData();
        content.Controls.Add(refresh, 0, 3);
        content.Controls.Add(UiTheme.Text("No existing database or people table is dropped. No extra MySQL account is required if festival_app has database-wide CRUD grants.",
            9, UiTheme.Muted), 0, 4);
        card.Controls.Add(content);
        return card;
    }

    // Build the task board only when both optional operations tables are
    // present. Combine schedule metrics, filters, a read-only task table
    // and context-sensitive actions, using persisted tasks held in the
    // current application snapshot.
    private void RenderTasks()
    {
        if (!_extensionsReady)
        {
            _pageHost.Controls.Add(MissingExtensionPage("tasks and scheduling"));
            return;
        }

        var root = Table(5, 1);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        // Display four independent schedule metrics across equal-width
        // cards. Compute overdue and upcoming counts against one local
        // timestamp for consistency within the page.
        var metrics = Table(1, 4);
        for (int i = 0; i < 4; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var now = DateTime.Now;
        metrics.Controls.Add(Metric("TOTAL TASKS", _tasks.Count.ToString(), "Across event operations", UiTheme.Blue), 0, 0);
        metrics.Controls.Add(Metric("IN PROGRESS", _tasks.Count(t => t.Status == TaskProgress.InProgress).ToString(), "Active assignments", UiTheme.Accent), 1, 0);
        metrics.Controls.Add(Metric("DUE IN 7 DAYS", _tasks.Count(t => t.Status != TaskProgress.Done &&
            t.ScheduledAt >= now && t.ScheduledAt < now.AddDays(7)).ToString(), "Upcoming deadlines", UiTheme.Purple), 2, 0);
        metrics.Controls.Add(Metric("OVERDUE", _tasks.Count(t => t.Status != TaskProgress.Done &&
            t.ScheduledAt < now).ToString(), "Needs attention", UiTheme.Amber), 3, 0);
        root.Controls.Add(metrics, 0, 0);

        // Place text, status and priority filters together above the task
        // grid. All three update the same display projection rather than
        // issuing separate database writes.
        var filters = UiTheme.Surface(12); filters.Dock = DockStyle.Fill;
        filters.Margin = new Padding(0, 12, 0, 10);
        var filterGrid = Table(1, 4); filterGrid.BackColor = Color.White;
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15));
        filterGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Restore the saved search text when creating the page. Subsequent
        // edits trigger filtering immediately without modifying the
        // underlying task records.
        _taskSearchBox = new TextBox { Dock = DockStyle.Fill, Text = _taskSearch,
            PlaceholderText = "Search tasks, stages or owner...", Font = UiTheme.Font(10),
            Margin = new Padding(2, 10, 10, 8) };
        _taskSearchBox.TextChanged += (_, _) => { _taskSearch = _taskSearchBox.Text; ApplyTaskFilters(); };
        // Use a fixed list of status choices, including the derived overdue
        // view. Keep the selected index in page state so it can be reapplied
        // during refresh.
        _taskStatusBox = new ComboBox { Dock = DockStyle.Fill, Font = UiTheme.Font(9.4f),
            DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 9, 8, 8) };
        _taskStatusBox.Items.AddRange(new object[] { "All statuses", "To do", "In progress", "Done", "Overdue" });
        _taskStatusBox.SelectedIndex = _taskStatusFilter;
        _taskStatusBox.SelectedIndexChanged += (_, _) => { _taskStatusFilter = _taskStatusBox.SelectedIndex; ApplyTaskFilters(); };
        // Restrict priority selection to defined values and the unrestricted
        // option. The event changes only the filter state and the displayed
        // task projection.
        _taskPriorityBox = new ComboBox { Dock = DockStyle.Fill, Font = UiTheme.Font(9.4f),
            DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(2, 9, 8, 8) };
        _taskPriorityBox.Items.AddRange(new object[] { "All priorities", "High", "Medium", "Low" });
        _taskPriorityBox.SelectedIndex = _taskPriorityFilter;
        _taskPriorityBox.SelectedIndexChanged += (_, _) => { _taskPriorityFilter = _taskPriorityBox.SelectedIndex; ApplyTaskFilters(); };
        var add = UiTheme.Button("+ New task", true); add.Dock = DockStyle.Fill;
        add.Margin = new Padding(4, 6, 0, 6); add.Click += (_, _) => CreateTask();
        filterGrid.Controls.Add(_taskSearchBox, 0, 0);
        filterGrid.Controls.Add(_taskStatusBox, 1, 0);
        filterGrid.Controls.Add(_taskPriorityBox, 2, 0);
        filterGrid.Controls.Add(add, 3, 0);
        filters.Controls.Add(filterGrid);
        root.Controls.Add(filters, 0, 1);

        var tableCard = UiTheme.Surface(10); tableCard.Dock = DockStyle.Fill;
        // Reuse the shared grid style but replace the people-specific
        // columns with task fields. Keep the task identity available for
        // resolving selection and invoking repository operations.
        var taskGrid = CreateGrid();
        _taskGrid = taskGrid;
        taskGrid.Columns.Clear();
        _taskGrid.Columns.Add(Col("Id", "ID", 45));
        _taskGrid.Columns.Add(Col("Date", "SCHEDULED", 130));
        _taskGrid.Columns.Add(Col("Title", "TASK", 230));
        _taskGrid.Columns.Add(Col("Stage", "AREA", 110));
        _taskGrid.Columns.Add(Col("Owner", "OWNER", 130));
        _taskGrid.Columns.Add(Col("Priority", "PRIORITY", 86));
        _taskGrid.Columns.Add(Col("Status", "STATUS", 110));

        // Show a helpful empty state without concealing the table headers.
        // An empty database is expected until the first task is created.
        var emptyState = UiTheme.Text("No tasks scheduled yet\nSelect '+ New task' to create your first festival activity.",
            11, UiTheme.Muted);
        emptyState.BackColor = Color.White;
        emptyState.Dock = DockStyle.None; // Sized below the grid's header by LayoutEmptyState.
        emptyState.TextAlign = ContentAlignment.MiddleCenter;
        emptyState.AutoEllipsis = false;
        emptyState.Visible = false;
        _taskEmptyState = emptyState;
        taskGrid.Controls.Add(emptyState);
        // Position the empty-state overlay below the column header, not over
        // the entire grid. Clamp its dimensions to the current client area
        // so shrinking the grid remains safe.
        void LayoutEmptyState()
        {
            emptyState.SetBounds(1, taskGrid.ColumnHeadersHeight + 1,
                Math.Max(0, taskGrid.ClientSize.Width - 2),
                Math.Max(0, taskGrid.ClientSize.Height - taskGrid.ColumnHeadersHeight - 2));
        }
        taskGrid.Resize += (_, _) => LayoutEmptyState();
        LayoutEmptyState();

        // Update record-specific task controls whenever the grid selection
        // changes. The double-click handler is a shortcut to the same editor
        // used by the explicit edit button.
        _taskGrid.SelectionChanged += (_, _) => UpdateTaskSelection();
        _taskGrid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditTask(); };
        // Apply visual status and priority emphasis during cell rendering.
        // Guard header and invalid row indices because formatting events can
        // also occur outside normal data cells.
        _taskGrid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= taskGrid.Rows.Count) return;
            if (taskGrid.Rows[e.RowIndex].DataBoundItem is not TaskRow item) return;
            if (e.CellStyle is not { } cellStyle) return;
            string column = taskGrid.Columns[e.ColumnIndex].Name;
            // Style the status cell from the display row and derived overdue
            // flag. Overdue is a presentation condition, so highlighting it does
            // not write an additional status to MySQL.
            if (column == "Status")
            {
                cellStyle.Font = UiTheme.Font(9, FontStyle.Bold);
                if (item.IsOverdue)
                {
                    cellStyle.BackColor = Color.FromArgb(255, 240, 239);
                    cellStyle.ForeColor = UiTheme.Danger;
                }
                else if (item.Status == "Done")
                {
                    cellStyle.BackColor = Color.FromArgb(230, 249, 241);
                    cellStyle.ForeColor = Color.FromArgb(20, 116, 80);
                }
                else if (item.Status == "In progress")
                {
                    cellStyle.BackColor = Color.FromArgb(235, 242, 255);
                    cellStyle.ForeColor = Color.FromArgb(62, 87, 164);
                }
            }
            else if (column == "Priority" && item.Priority == "High")
            {
                cellStyle.ForeColor = UiTheme.Danger;
                cellStyle.Font = UiTheme.Font(9, FontStyle.Bold);
            }
        };
        tableCard.Controls.Add(_taskGrid);
        root.Controls.Add(tableCard, 0, 2);

        // Arrange edit, delete and progress commands alongside the export
        // and filter-reset controls. Selection changes determine which
        // record-specific actions are currently allowed.
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false,
            BackColor = UiTheme.Background, Padding = new Padding(0, 7, 0, 0) };
        _taskEdit = UiTheme.Button("Edit selected", true); _taskEdit.Width = 127;
        _taskEdit.Click += (_, _) => EditTask();
        _taskStart = UiTheme.Button("In progress"); _taskStart.Width = 112;
        _taskStart.Click += (_, _) => ChangeTaskStatus(TaskProgress.InProgress);
        _taskComplete = UiTheme.Button("Mark done"); _taskComplete.Width = 114;
        _taskComplete.Click += (_, _) => ChangeTaskStatus(TaskProgress.Done);
        _taskDelete = UiTheme.Button("Delete", destructive: true); _taskDelete.Width = 100;
        _taskDelete.Click += (_, _) => DeleteTask();
        var exportTasks = UiTheme.Button("Export tasks"); exportTasks.Width = 120;
        exportTasks.Click += (_, _) => ExportTasksCsv();
        // Provide one action to return all task search and filter controls
        // to their unrestricted settings. The task list is rebuilt from the
        // current snapshot after the reset.
        var reset = UiTheme.Button("Clear filters"); reset.Width = 112;
        reset.Click += (_, _) =>
        {
            _taskSearch = ""; _taskStatusFilter = 0; _taskPriorityFilter = 0;
            if (_taskSearchBox is not null) _taskSearchBox.Text = "";
            if (_taskStatusBox is not null) _taskStatusBox.SelectedIndex = 0;
            if (_taskPriorityBox is not null) _taskPriorityBox.SelectedIndex = 0;
            ApplyTaskFilters();
        };
        actions.Controls.Add(_taskEdit); actions.Controls.Add(_taskStart);
        actions.Controls.Add(_taskComplete); actions.Controls.Add(_taskDelete);
        actions.Controls.Add(exportTasks); actions.Controls.Add(reset);
        root.Controls.Add(actions, 0, 3);
        var footer = UiTheme.Surface(9); footer.Dock = DockStyle.Fill;
        _taskCount = UiTheme.Text("", 9, UiTheme.Muted);
        footer.Controls.Add(_taskCount);
        root.Controls.Add(footer, 0, 4);
        _pageHost.Controls.Add(root);
        ApplyTaskFilters();
    }

    // Define the bindable representation of a task table row, including
    // its identifier and derived overdue flag. Formatted dates and
    // labels belong to this view model rather than the database record.
    private sealed class TaskRow
    {
        public int Id { get; init; }
        public string Title { get; init; } = "";
        public string Stage { get; init; } = "";
        public string Date { get; init; } = "";
        public string Owner { get; init; } = "";
        public string Priority { get; init; } = "";
        public string Status { get; init; } = "";
        public bool IsOverdue { get; init; }
    }

    // Resolve the selected display row to its underlying FestivalTask by
    // the stable task ID. Do not use the row number as the database key,
    // because search and sorting can change the order of the displayed
    // rows.
    private FestivalTask? SelectedTask()
    {
        if (_taskGrid?.SelectedRows.Count != 1 ||
            _taskGrid.SelectedRows[0].DataBoundItem is not TaskRow row) return null;
        return _tasks.FirstOrDefault(t => t.Id == row.Id);
    }

    // Compose the active status, priority and text filters over the
    // current task snapshot. Treat overdue as a derived condition based
    // on local time and unfinished status, not as a separately stored
    // task status.
    private IEnumerable<FestivalTask> FilteredTasks()
    {
        IEnumerable<FestivalTask> query = _tasks;
        var now = DateTime.Now;
        // Translate each status filter index into a corresponding predicate.
        // The overdue option compares incomplete tasks against the captured
        // local time instead of reading a separate stored enum value.
        query = _taskStatusFilter switch
        {
            1 => query.Where(t => t.Status == TaskProgress.ToDo),
            2 => query.Where(t => t.Status == TaskProgress.InProgress),
            3 => query.Where(t => t.Status == TaskProgress.Done),
            4 => query.Where(t => t.Status != TaskProgress.Done && t.ScheduledAt < now),
            _ => query
        };
        // Apply the priority restriction after the status restriction.
        // Combining predicates ensures the final list satisfies both choices
        // rather than replacing the previous filter.
        query = _taskPriorityFilter switch
        {
            1 => query.Where(t => t.Priority == TaskPriority.High),
            2 => query.Where(t => t.Priority == TaskPriority.Medium),
            3 => query.Where(t => t.Priority == TaskPriority.Low),
            _ => query
        };
        // Apply a case-insensitive substring match to title, area and
        // resolved owner. Trim the search term first so accidental leading
        // or trailing spaces do not prevent a match.
        if (!string.IsNullOrWhiteSpace(_taskSearch))
        {
            var search = _taskSearch.Trim();
            query = query.Where(t => t.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || t.Stage.Contains(search, StringComparison.OrdinalIgnoreCase)
                || OwnerName(t.OwnerId).Contains(search, StringComparison.OrdinalIgnoreCase));
        }
        return query.OrderBy(t => t.Status == TaskProgress.Done)
            .ThenBy(t => t.ScheduledAt).ThenBy(t => t.Id);
    }

    // Project the filtered domain tasks into display rows with formatted
    // dates, owner names and derived overdue indicators. Update both the
    // empty-state visibility and the summary count so the board
    // accurately reflects the current filter result.
    private void ApplyTaskFilters()
    {
        if (_taskGrid is null) return;
        var now = DateTime.Now;
        var query = FilteredTasks();
        var rows = query.OrderBy(t => t.Status == TaskProgress.Done)
            .ThenBy(t => t.ScheduledAt).ThenBy(t => t.Id).Select(t => new TaskRow
            {
                Id = t.Id, Title = t.Title, Stage = t.Stage, Date = t.ScheduledAt.ToString("dd MMM yyyy · HH:mm"),
                Priority = t.Priority.ToString(), Status = t.Status switch
                {
                    TaskProgress.ToDo => "To do", TaskProgress.InProgress => "In progress", _ => "Done"
                },
                Owner = OwnerName(t.OwnerId),
                IsOverdue = t.Status != TaskProgress.Done && t.ScheduledAt < now
            }).ToList();
        // Replace the existing data binding with a freshly projected list.
        // Clear the selection because a row from the previous filter result
        // may not represent a currently visible task.
        _taskGrid.DataSource = null; _taskGrid.DataSource = rows; _taskGrid.ClearSelection();
        // Distinguish a schedule with no records from a populated schedule
        // whose filters match nothing. The guidance shown to the operator
        // differs between those two cases.
        if (_taskEmptyState is not null)
        {
            _taskEmptyState.Text = _tasks.Count == 0
                ? "No tasks scheduled yet\nSelect '+ New task' to create your first festival activity."
                : "No tasks match the current filters\nChange the search, status or priority to see more results.";
            _taskEmptyState.Visible = rows.Count == 0;
            if (_taskEmptyState.Visible) _taskEmptyState.BringToFront();
        }
        if (_taskCount is not null) _taskCount.Text = $"Showing {rows.Count} of {_tasks.Count} tasks   •   Double-click a row to edit   •   Dates are in your PC's local time";
        UpdateTaskSelection();
    }

    // Resolve an optional owner ID against the currently loaded people.
    // Use a readable fallback for unassigned tasks and missing contacts
    // rather than throwing when an owner has been removed from the
    // directory.
    private string OwnerName(int? personId) => personId is null ? "Unassigned" :
        _people.FirstOrDefault(p => p.PersonId == personId)?.Name ?? "Unassigned";

    // Enable task operations only when an underlying task can be
    // resolved. Disable status commands that would repeat the current
    // status, and leave the user with only the actions applicable to the
    // selected record.
    private void UpdateTaskSelection()
    {
        var selected = SelectedTask();
        if (_taskEdit is not null) _taskEdit.Enabled = selected is not null;
        if (_taskDelete is not null) _taskDelete.Enabled = selected is not null;
        if (_taskStart is not null) _taskStart.Enabled = selected is not null && selected.Status != TaskProgress.InProgress;
        if (_taskComplete is not null) _taskComplete.Enabled = selected is not null && selected.Status != TaskProgress.Done;
    }

    // Open a new-task editor only when the optional schema is installed.
    // The editor persists the record; on success, the parent records the
    // new identity, writes the application audit and reloads the current
    // database snapshot.
    private void CreateTask()
    {
        if (!_extensionsReady)
        { Navigate(Page.Tasks); return; }
        // Supply the repository and the current directory to the creation
        // dialog. Owner choices therefore come from known festival people,
        // including the unassigned option.
        using var dialog = new TaskEditorDialog(_operations, _people);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LogActivity($"Created task #{dialog.SavedTaskId}");
        RecordAudit("Task", dialog.SavedTaskId, "Create", "Created scheduled task");
        RefreshData();
        SetStatus($"Task #{dialog.SavedTaskId} created.");
    }

    // Pass the selected task to the editor rather than creating a
    // replacement record. After a successful dialog result, record the
    // update against the existing ID and refresh so the displayed
    // assignment and schedule are current.
    private void EditTask()
    {
        // Resolve the current row to the persisted task identity. If no
        // underlying task exists, the requested operation must not proceed
        // on an unrelated row.
        var item = SelectedTask();
        if (item is null) return;
        // Supply the original task to the editing dialog so its identity and
        // values can be retained. The dialog manages persistence and reports
        // the result to its caller.
        using var dialog = new TaskEditorDialog(_operations, _people, item);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LogActivity($"Updated task #{item.Id}");
        RecordAudit("Task", item.Id, "Update", "Updated scheduled task");
        RefreshData();
        SetStatus($"Task #{item.Id} saved.");
    }

    // Update the selected task's status through the operations
    // repository. Distinguish a successful update from a missing task
    // before recording an audit event and refresh the page to reflect
    // the persisted state.
    private void ChangeTaskStatus(TaskProgress next)
    {
        // Resolve the current row to the persisted task identity. If no
        // underlying task exists, the requested operation must not proceed
        // on an unrelated row.
        var item = SelectedTask();
        if (item is null || item.Status == next) return;
        TryOperation(() =>
        {
            if (!_operations.SetStatus(item.Id, next))
            {
                MessageBox.Show(this, "Task not found; refresh the board.", "Missing task");
                RefreshData(); return;
            }
            LogActivity($"Task #{item.Id} → {next}");
            RecordAudit("Task", item.Id, "Status", $"Changed status to {next}");
            RefreshData();
        });
    }

    // Require confirmation before deleting a selected scheduled
    // activity. Call the repository with its stable ID, report a missing
    // record appropriately and refresh the schedule instead of assuming
    // the old selection still exists.
    private void DeleteTask()
    {
        // Resolve the current row to the persisted task identity. If no
        // underlying task exists, the requested operation must not proceed
        // on an unrelated row.
        var item = SelectedTask();
        if (item is null) return;
        if (MessageBox.Show(this, $"Delete task #{item.Id}: {item.Title}?\n\nThis cannot be undone.",
            "Confirm task removal", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        TryOperation(() =>
        {
            if (_operations.Delete(item.Id))
            {
                LogActivity($"Deleted task #{item.Id}");
                RecordAudit("Task", item.Id, "Delete", "Removed scheduled task");
            }
            RefreshData();
        });
    }

    // Retrieve recent application audit records only when the optional
    // schema is available. Display them in a read-only table and provide
    // an export command; this is application-level history rather than a
    // record of all external SQL changes.
    private void RenderAudit()
    {
        if (!_extensionsReady)
        {
            _pageHost.Controls.Add(MissingExtensionPage("persistent activity logs"));
            return;
        }
        var root = Table(3, 1);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Provide context about the scope of the application activity log
        // before showing recent events. This helps distinguish recorded
        // desktop actions from changes performed directly in MySQL.
        var banner = UiTheme.Surface(14);
        banner.Dock = DockStyle.Fill; banner.Margin = new Padding(0, 0, 0, 10);
        banner.Controls.Add(UiTheme.Text("The most recent 200 changes made through FestivalManager Studio. " +
            "Direct SQL changes and actions made by other applications are not recorded here.", 10, UiTheme.Muted));
        root.Controls.Add(banner, 0, 0);
        var exportBar = new FlowLayoutPanel { Dock = DockStyle.Fill,
            BackColor = UiTheme.Background, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, Padding = new Padding(0, 4, 0, 7) };
        var exportAudit = UiTheme.Button("Export log Excel"); exportAudit.Width = 155;
        exportAudit.Click += (_, _) => ExportAuditCsv();
        exportBar.Controls.Add(exportAudit);
        root.Controls.Add(exportBar, 0, 1);
        var gridCard = UiTheme.Surface(13); gridCard.Dock = DockStyle.Fill;
        // Reuse the standard grid configuration but define columns
        // appropriate for audit history. The audit records are displayed as
        // read-only application events.
        var grid = CreateGrid(); grid.Columns.Clear();
        grid.Columns.Add(Col("Date", "DATE / TIME", 145));
        grid.Columns.Add(Col("Entity", "TYPE", 70));
        grid.Columns.Add(Col("Record", "RECORD ID", 65));
        grid.Columns.Add(Col("Action", "ACTION", 85));
        grid.Columns.Add(Col("Summary", "DETAIL", 230));
        grid.DataSource = _operations.GetAudit(200).Select(a => new
        {
            Date = a.HappenedAt.ToString("dd MMM yyyy · HH:mm"), Entity = a.EntityType,
            Record = a.EntityId?.ToString() ?? "—", a.Action, Summary = a.Summary
        }).ToList();
        grid.ClearSelection();
        gridCard.Controls.Add(grid);
        root.Controls.Add(gridCard, 0, 2);
        _pageHost.Controls.Add(root);
    }

    // Export the complete filtered task set, not merely selected rows.
    // Offer the spreadsheet format and CSV alternative, applying the
    // chosen writer only after the operator approves the destination in
    // the save dialog.
    private void ExportTasksCsv()
    {
        // Avoid querying optional operations tables when the migration has
        // not been detected. The core people directory remains independent
        // of these extension features.
        if (!_extensionsReady) return;
        // Materialise the filtered schedule once for export. Its count and
        // row contents stay consistent across the selected report format.
        var tasks = FilteredTasks().ToList();
        if (tasks.Count == 0)
        { MessageBox.Show(this, "There are no tasks matching the current filters.", "Export tasks"); return; }
        using var save = ExcelExportDialog("Export filtered tasks", "festival_tasks");
        // Do not create a report when the save dialog is cancelled. The
        // chosen path and format are used only after the operator explicitly
        // approves them.
        if (save.ShowDialog(this) != DialogResult.OK) return;
        TryOperation(() =>
        {
            // Choose the typed workbook writer for Excel or the text writer for
            // CSV. Both formats represent the same underlying report data.
            if (save.FilterIndex == 1)
            {
                ExcelReportWriter.Write(ExcelDestination(save), "Festival tasks",
                    $"Local event schedule  •  {tasks.Count} filtered tasks  •  {DateTime.Now:yyyy-MM-dd HH:mm}",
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
            SetStatus($"Exported {tasks.Count} filtered task(s).");
            MessageBox.Show(this, "Task report saved. Excel is recommended for a formatted, readable sheet.",
                "Export complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    // Ask the operator to confirm exporting potentially sensitive
    // activity data. Retrieve the latest audit records and map them to
    // the selected file format rather than exporting only the rows
    // currently visible on screen.
    private void ExportAuditCsv()
    {
        // Avoid querying optional operations tables when the migration has
        // not been detected. The core people directory remains independent
        // of these extension features.
        if (!_extensionsReady) return;
        if (MessageBox.Show(this, "Export the last 200 application activity records? This may include contact information.",
            "Export activity log", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        using var save = ExcelExportDialog("Export activity log", "festival_activity");
        // Do not create a report when the save dialog is cancelled. The
        // chosen path and format are used only after the operator explicitly
        // approves them.
        if (save.ShowDialog(this) != DialogResult.OK) return;
        TryOperation(() =>
        {
            var events = _operations.GetAudit(200);
            // Choose the typed workbook writer for Excel or the text writer for
            // CSV. Both formats represent the same underlying report data.
            if (save.FilterIndex == 1)
            {
                ExcelReportWriter.Write(ExcelDestination(save), "Activity log",
                    $"Most recent {events.Count} application changes  •  {DateTime.Now:yyyy-MM-dd HH:mm}",
                    new[] {
                        new ExcelColumn("Date / time", 24, ExcelColumnType.DateTime),
                        new ExcelColumn("Type", 18), new ExcelColumn("Record ID", 13, ExcelColumnType.Number),
                        new ExcelColumn("Action", 18), new ExcelColumn("Details", 58, ExcelColumnType.WrappedText)
                    }, events.Select(entry => new object?[] { entry.HappenedAt, entry.EntityType,
                        entry.EntityId, entry.Action, entry.Summary }));
            }
            else
            {
                var lines = new List<string> { "Date local,Entity,Record ID,Action,Details" };
                foreach (var entry in events)
                    lines.Add(string.Join(",", CsvCell(entry.HappenedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                        CsvCell(entry.EntityType), entry.EntityId?.ToString(CultureInfo.InvariantCulture) ?? "",
                        CsvCell(entry.Action), CsvCell(entry.Summary)));
                File.WriteAllLines(CsvDestination(save), lines, new UTF8Encoding(true));
            }
            SetStatus($"Exported {events.Count} activity record(s).");
            MessageBox.Show(this, "Activity report saved. Store it securely.", "Export complete",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    // Confirm disclosure of names and monetary values before exporting
    // finance data. Preserve performer appearance fees and weekly crew
    // estimates as distinct categories and use numeric amounts in the
    // spreadsheet format.
    private void ExportFinanceCsv()
    {
        if (MessageBox.Show(this, "This report includes person names and payment figures. Export securely?",
            "Export finance report", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        using var save = ExcelExportDialog("Export finance report", "festival_finance");
        // Do not create a report when the save dialog is cancelled. The
        // chosen path and format are used only after the operator explicitly
        // approves them.
        if (save.ShowDialog(this) != DialogResult.OK) return;
        TryOperation(() =>
        {
            // Choose the typed workbook writer for Excel or the text writer for
            // CSV. Both formats represent the same underlying report data.
            if (save.FilterIndex == 1)
            {
                var rows = new List<object?[]>();
                foreach (var person in _people.OfType<Performer>().OrderBy(p => p.Name))
                    rows.Add(new object?[] { "Performer", person.Name, "One-off fee", person.Fee });
                foreach (var person in _people.OfType<Crew>().OrderBy(p => p.Name))
                    rows.Add(new object?[] { "Crew", person.Name, "Weekly estimate", person.HourlyRate * person.WeeklyHours });
                ExcelReportWriter.Write(ExcelDestination(save), "Festival finance",
                    "Performer fees are one-off; Crew estimates are weekly. Do not add these periods together.",
                    new[] { new ExcelColumn("Role", 20), new ExcelColumn("Person", 32),
                        new ExcelColumn("Payment type", 25), new ExcelColumn("Amount", 18, ExcelColumnType.Amount) }, rows);
            }
            else
            {
                var lines = new List<string> { "Role,Person,Payment type,Amount" };
                foreach (var p in _people.OfType<Performer>().OrderBy(x => x.Name))
                    lines.Add($"Performer,{CsvCell(p.Name)},One-off fee,{p.Fee.ToString(CultureInfo.InvariantCulture)}");
                foreach (var p in _people.OfType<Crew>().OrderBy(x => x.Name))
                    lines.Add($"Crew,{CsvCell(p.Name)},Weekly estimate,{(p.HourlyRate * p.WeeklyHours).ToString(CultureInfo.InvariantCulture)}");
                lines.Add("Note,,Performer fees and weekly crew costs are not directly additive,");
                File.WriteAllLines(CsvDestination(save), lines, new UTF8Encoding(true));
            }
            RecordAudit("Report", 0, "Export", "Exported finance report");
            SetStatus("Finance report exported successfully.");
            MessageBox.Show(this, "Finance report saved. Keep payment information private.", "Export complete",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    // Create the shared save dialog configuration used by reports. Offer
    // Excel and CSV with a suggested file name, letting the operator
    // choose a destination and format while relying on subsequent path
    // validation.
    private static SaveFileDialog ExcelExportDialog(string title, string filename) => new()
    {
        Title = title, Filter = "Excel workbook (*.xlsx)|*.xlsx|CSV file (*.csv)|*.csv",
        FilterIndex = 1, FileName = filename + ".xlsx", DefaultExt = "xlsx",
        AddExtension = true, OverwritePrompt = true
    };

    // Resolve the dialog's chosen path to the Excel extension expected
    // by the workbook writer. Keeping extension handling in a shared
    // helper avoids inconsistent names across the different reporting
    // pages.
    private static string ExcelDestination(SaveFileDialog dialog) =>
        SafeExportDestination(dialog.FileName, ".xlsx");
    // Resolve the chosen file name to a CSV path using the same
    // overwrite protection as Excel exports. The reporting method can
    // then write a plain text file with the correct format-specific
    // extension.
    private static string CsvDestination(SaveFileDialog dialog) =>
        SafeExportDestination(dialog.FileName, ".csv");

    // Normalise the requested extension before writing a report. If this
    // produces a different existing path, reject the operation rather
    // than overwriting a file that the save dialog did not explicitly
    // identify for replacement.
    private static string SafeExportDestination(string requestedPath, string desiredExtension)
    {
        // Use the extension required by the selected report type. A
        // normalised path may differ from the path originally approved in
        // the save dialog, so check for unexpected overwrite risk.
        var destination = Path.ChangeExtension(requestedPath, desiredExtension);
        // A filter switch may change the extension after the SaveFileDialog's
        // built-in overwrite check: fail safely instead of silently replacing data.
        if (!string.Equals(destination, requestedPath, StringComparison.OrdinalIgnoreCase)
            && File.Exists(destination))
            throw new IOException("A report with this name and extension already exists. Choose a different file name.");
        return destination;
    }

    // Define the column order, headers, types and widths for task
    // spreadsheet exports. Reuse the schema across reports so exported
    // task rows remain aligned with their declared column meanings.
    private static ExcelColumn[] TaskColumns() => new[] {
        new ExcelColumn("Task ID", 11, ExcelColumnType.Number),
        new ExcelColumn("Title", 34),
        new ExcelColumn("Area", 23),
        new ExcelColumn("Scheduled local", 23, ExcelColumnType.DateTime),
        new ExcelColumn("Priority", 14),
        new ExcelColumn("Status", 17),
        new ExcelColumn("Owner", 26),
        new ExcelColumn("Notes", 56, ExcelColumnType.WrappedText)
    };

    // Project scheduled activities into the same column order as the
    // task report schema. Preserve date objects for spreadsheet date
    // formatting and resolve optional owners to their display labels at
    // export time.
    private IEnumerable<object?[]> TaskRows(IEnumerable<FestivalTask> tasks) =>
        tasks.Select(task => new object?[] {
            task.Id, task.Title, task.Stage, task.ScheduledAt,
            task.Priority.ToString(), task.Status.ToString(), OwnerName(task.OwnerId), task.Notes
        });

    // Protect spreadsheet consumers against formula-like values and
    // encode CSV text safely. Prefix risky leading characters, double
    // embedded quotation marks and enclose the cell so commas remain
    // inside the same field.
    private static string CsvCell(string value)
    {
        // Avoid CSV injection if untrusted contact names start with spreadsheet formulas.
        if (!string.IsNullOrEmpty(value) && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return '"' + value.Replace("\"", "\"\"") + '"';
    }
}
