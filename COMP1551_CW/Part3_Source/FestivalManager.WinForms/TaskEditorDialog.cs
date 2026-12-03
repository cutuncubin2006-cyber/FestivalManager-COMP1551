
using System.Drawing;
using FestivalManager.Models;
using MySqlConnector;

namespace FestivalManager.WinFormsApp;

internal sealed class TaskEditorDialog : Form
{
    // Use the operations adapter for task persistence and retain the
    // original task only in edit mode. The form collects input without
    // embedding raw SQL statements.
    private readonly OperationsRepository _repository;
    private readonly FestivalTask? _original;
    // Limit text input lengths to the task field capacities. Date and
    // enum selectors reduce the need for manual parsing of schedule
    // information.
    private readonly TextBox _title = new() { MaxLength = 140 };
    private readonly TextBox _stage = new() { MaxLength = 60 };
    private readonly DateTimePicker _date = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "ddd, dd MMM yyyy  HH:mm", ShowUpDown = true };
    private readonly ComboBox _priority = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    // Restrict assignment choices to the supplied directory and the
    // unassigned option. The selected item contains an ID, not just a
    // potentially duplicated display name.
    private readonly ComboBox _owner = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _notes = new() { MaxLength = 500, Multiline = true, ScrollBars = ScrollBars.Vertical };
    // Expose the saved task identifier for parent-window logging. The
    // editor controls the setter and reports a successful modal result
    // only after persistence.
    public int SavedTaskId { get; private set; }

    // Prepare the task editor for creation or modification and bind the
    // supplied people list to owner choices. Include an unassigned
    // option and restore the existing schedule, status and owner when
    // editing a persisted activity.
    public TaskEditorDialog(OperationsRepository repository, IReadOnlyList<FestivalPerson> people,
        FestivalTask? original = null)
    {
        _repository = repository; _original = original;
        Text = original is null ? "Create a festival task" : $"Edit task #{original.Id}";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(625, 620);
        MinimumSize = new Size(560, 570);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = UiTheme.Background;
        Font = UiTheme.Font(10);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;

        _priority.Items.AddRange(Enum.GetNames<TaskPriority>());
        _status.Items.AddRange(Enum.GetNames<TaskProgress>());
        _owner.DisplayMember = nameof(OwnerOption.Display);
        _owner.Items.Add(new OwnerOption(null, "Unassigned"));
        // Populate owner choices alphabetically for easier selection.
        // Preserve each person's stable identifier so similarly named
        // contacts can still be distinguished in storage.
        foreach (var person in people.OrderBy(p => p.Name))
            _owner.Items.Add(new OwnerOption(person.PersonId, $"{person.Name}  ·  {person.Role}"));

        // Separate the scrollable input region from the persistent action
        // area. The task editor remains usable even when the available
        // vertical space is reduced.
        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Background, Padding = new Padding(20),
            RowCount = 2, ColumnCount = 1
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        Controls.Add(shell);

        // Allow the form's fields to scroll at smaller window sizes. The
        // save and cancel buttons remain outside that region so they are
        // always accessible.
        var scrolling = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White,
            Padding = new Padding(20) };
        // Arrange task fields into labelled rows with consistent spacing.
        // The date, status and priority controls constrain input to the
        // supported data shapes.
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, Height = 540,
            RowCount = 13, ColumnCount = 1, BackColor = Color.White };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // Each input gets an explicit row so it never overlaps at 125–150% DPI.
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        for (int n = 0; n < 6; n++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, n == 5 ? 90 : 40));
        }
        grid.Controls.Add(UiTheme.Text("TASK DETAILS", 14, UiTheme.Ink, true), 0, 0);
        AddField(grid, 1, "Task title *", _title);
        AddField(grid, 3, "Stage / area", _stage);
        AddField(grid, 5, "Scheduled date & time *", _date);
        AddField(grid, 7, "Priority / status", Pair(_priority, _status));
        AddField(grid, 9, "Assigned person", _owner);
        AddField(grid, 11, "Notes (optional)", _notes);
        scrolling.Controls.Add(grid);
        shell.Controls.Add(scrolling, 0, 0);

        // Keep save and cancel commands together at the bottom of the
        // dialog. The save caption distinguishes creating a task from
        // modifying one.
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            BackColor = UiTheme.Background, Padding = new Padding(0, 11, 0, 0), WrapContents = false };
        var save = UiTheme.Button(original is null ? "Create task" : "Save changes", true);
        save.Width = 145;
        save.Click += (_, _) => SaveTask();
        var cancel = UiTheme.Button("Cancel"); cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save); actions.Controls.Add(cancel);
        shell.Controls.Add(actions, 0, 1);
        AcceptButton = save; CancelButton = cancel;

        _title.Text = original?.Title ?? "";
        _stage.Text = original?.Stage ?? "Main stage";
        _date.Value = original?.ScheduledAt ?? DateTime.Now.AddDays(1);
        _priority.SelectedItem = (original?.Priority ?? TaskPriority.Medium).ToString();
        _status.SelectedItem = (original?.Status ?? TaskProgress.ToDo).ToString();
        _notes.Text = original?.Notes ?? "";
        // Find the existing assignment using its person identifier. If the
        // original owner is absent from the available choices, use the
        // unassigned option as the fallback selection.
        for (var i = 0; i < _owner.Items.Count; i++)
        {
            if (((OwnerOption)_owner.Items[i]!).PersonId == original?.OwnerId)
            { _owner.SelectedIndex = i; break; }
        }
        if (_owner.SelectedIndex < 0) _owner.SelectedIndex = 0;
    }

    // Arrange two controls side by side using a reusable table layout.
    // This keeps related date, priority or status fields aligned while
    // allowing their widths to adapt to the dialog size.
    private static Control Pair(Control first, Control second)
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, ColumnCount = 2 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        first.Dock = DockStyle.Fill; first.Margin = new Padding(0, 2, 8, 5);
        second.Dock = DockStyle.Fill; second.Margin = new Padding(8, 2, 0, 5);
        split.Controls.Add(first, 0, 0); split.Controls.Add(second, 1, 0);
        return split;
    }

    // Insert a caption and its input control into the designated grid
    // row. Apply consistent sizing and typography so each task attribute
    // can be identified and edited without relying on control order
    // alone.
    private static void AddField(TableLayoutPanel grid, int row, string label, Control input)
    {
        grid.Controls.Add(UiTheme.Text(label, 9.1f, UiTheme.Muted, true), 0, row);
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 3, 0, 6);
        if (input is TextBox or ComboBox or DateTimePicker)
            input.Font = UiTheme.Font(10);
        grid.Controls.Add(input, 0, row + 1);
    }

    // Trim and validate the task title, area and enum selections before
    // constructing a FestivalTask. Map an unassigned owner to null and
    // distinguish insert from update; report success only when the
    // repository confirms the operation.
    private void SaveTask()
    {
        // Normalise the title and area before checking them. Whitespace
        // alone should not satisfy the required information for a scheduled
        // festival activity.
        var name = _title.Text.Trim();
        var stage = _stage.Text.Trim();
        if (name.Length < 4)
        { MessageBox.Show(this, "Enter a task title with at least 4 characters.", "Validation"); _title.Focus(); return; }
        if (string.IsNullOrWhiteSpace(stage))
        { MessageBox.Show(this, "Enter a stage or operational area.", "Validation"); _stage.Focus(); return; }
        // Validate the priority and progress selections against the domain
        // enums. Do not send arbitrary display labels as persisted status or
        // priority values.
        if (!Enum.TryParse<TaskPriority>(_priority.Text, out var priority) ||
            !Enum.TryParse<TaskProgress>(_status.Text, out var status))
        { MessageBox.Show(this, "Choose a valid priority and status.", "Validation"); return; }
        // Extract the underlying nullable identifier from the selected owner
        // item. An unassigned task must store database NULL instead of an
        // invented person key.
        var ownerId = (_owner.SelectedItem as OwnerOption)?.PersonId;
        var task = new FestivalTask(_original?.Id ?? 0, name, stage, _date.Value, priority, status,
            ownerId, _notes.Text.Trim());
        try
        {
            if (_original is null) SavedTaskId = _repository.Create(task);
            else
            {
                if (!_repository.Update(task))
                { MessageBox.Show(this, "Task no longer exists. Refresh the board.", "No changes"); return; }
                SavedTaskId = _original.Id;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (MySqlException ex)
        {
            MessageBox.Show(this, $"Database operation failed (MySQL {ex.Number}). Check the migration and connection.",
                "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            MessageBox.Show(this, "Please check the task fields and try again.", "Invalid task",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Associate a display label with the nullable person identifier.
    // Keeping the two values together avoids using a potentially non-
    // unique person's name as the database foreign key.
    private sealed record OwnerOption(int? PersonId, string Display);
}
