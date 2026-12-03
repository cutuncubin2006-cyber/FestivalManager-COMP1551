
using System.Drawing;
using FestivalManager.Business;
using FestivalManager.Models;

namespace FestivalManager.WinFormsApp;

public sealed class PersonEditorDialog : Form
{
    // The editor depends on shared business rules instead of directly
    // accessing MySQL. Store the original person separately to
    // distinguish edits from new records.
    private readonly FestivalService _service;
    private readonly FestivalPerson? _original;
    // Keep reusable controls as fields so role switching, prefilling and
    // saving refer to the same input instances. The role selector uses a
    // fixed list of domain choices.
    private readonly ComboBox _role = Dropdown();
    private readonly TextBox _name = Input();
    private readonly TextBox _telephone = Input();
    private readonly TextBox _email = Input();
    // Group the performer and crew monetary controls separately. Two
    // decimal places match the intended precision for appearance fees
    // and hourly pay.
    private readonly NumericUpDown _fee = Money();
    private readonly TextBox _genres = Input();
    private readonly NumericUpDown _rate = Money();
    private readonly ComboBox _employment = Dropdown();
    private readonly NumericUpDown _hours = new()
    {
        Minimum = 1, Maximum = 40, Value = 25, Font = UiTheme.Font(10),
        TextAlign = HorizontalAlignment.Left, Dock = DockStyle.Fill
    };
    // Retain vendor-specific inputs independently from the artist and
    // crew inputs. Only the selected role's values are used to construct
    // a new domain object.
    private readonly TextBox _vendor = Input();
    private readonly TextBox _categories = Input();
    // Store each subtype section so its visibility can be changed
    // dynamically. The scrolling host accommodates the visible section
    // without requiring a different form per role.
    private TableLayoutPanel _performerSection = null!;
    private TableLayoutPanel _crewSection = null!;
    private TableLayoutPanel _vendorSection = null!;
    private FlowLayoutPanel _stack = null!;
    private Panel _scrollHost = null!;
    private readonly Label _error = UiTheme.Text("All fields marked by their labels must be completed.", 9, UiTheme.Muted);

    // Expose the persisted identity to the parent only through a private
    // setter. The parent uses it for subsequent refresh and audit
    // feedback when the dialog reports success.
    public int SavedPersonId { get; private set; }

    // Construct the role-aware editor for either a new record or an
    // existing person. Build the controls before populating them, then
    // display the appropriate role section and focus the common name
    // field when the dialog opens.
    public PersonEditorDialog(FestivalService service, FestivalPerson? person = null)
    {
        _service = service;
        _original = person;
        Text = person is null ? "New person  |  FestivalManager Pro" : $"Edit person #{person.PersonId}  |  FestivalManager Pro";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(660, 590);
        Size = new Size(760, 750);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = UiTheme.Background;
        Font = UiTheme.Font(10);
        AutoScaleMode = AutoScaleMode.Dpi;
        BuildForm();
        Prefill();
        SwitchRole();
        Shown += (_, _) => _name.Focus();
    }

    // Provide a consistently styled text-entry control for contact and
    // role-specific fields. The docking and margins allow it to fit
    // inside the reusable section layout instead of depending on fixed
    // screen coordinates.
    private static TextBox Input() => new()
    {
        Dock = DockStyle.Fill, Font = UiTheme.Font(10), BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(4, 8, 5, 8)
    };

    // Use a selection-only combo box to constrain the role and
    // employment choices to the supplied values. This prevents arbitrary
    // free-text enum labels from reaching model construction through
    // these controls.
    private static ComboBox Dropdown() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Dock = DockStyle.Fill, Font = UiTheme.Font(10),
        Margin = new Padding(4, 8, 5, 8)
    };

    // Provide a numeric control with two decimal places and a range
    // compatible with the database monetary precision. Non-negative
    // values can be edited directly without parsing unrestricted text
    // inside the form.
    private static NumericUpDown Money() => new()
    {
        Dock = DockStyle.Fill, DecimalPlaces = 2, Maximum = 99_999_999.99m,
        Minimum = 0, Increment = 10m, ThousandsSeparator = true,
        Font = UiTheme.Font(10), Margin = new Padding(4, 8, 5, 8)
    };

    // Construct separate header, scrollable content and footer regions.
    // Organise common fields and mutually exclusive subtype sections,
    // then connect role changes, employment changes and save or cancel
    // actions to their handlers.
    private void BuildForm()
    {
        // Separate header/content/footer rows avoid clipped and overlapping controls.
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            Margin = new Padding(0), Padding = new Padding(0),
            BackColor = UiTheme.Background
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 83));
        Controls.Add(layout);

        // Reserve the top section for a mode-specific title and short
        // instruction. The text explains whether the user is adding a person
        // or editing an existing role.
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Color.White, Padding = new Padding(26, 18, 24, 15)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
        header.Controls.Add(UiTheme.Text(_original is null ? "Add a festival person" : "Edit festival person",
            18, UiTheme.Ink, true), 0, 0);
        header.Controls.Add(UiTheme.Text(_original is null ?
            "Choose a role, complete the details and save to MySQL." :
            "You can update details. The person's role is locked to protect linked records.",
            9.5f, UiTheme.Muted), 0, 1);
        layout.Controls.Add(header, 0, 0);

        // Allow the input region to scroll independently of the header and
        // footer. This protects access to fields on smaller screens or when
        // high-DPI scaling increases control sizes.
        _scrollHost = new Panel
        {
            Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Background,
            Padding = new Padding(18, 16, 12, 17)
        };
        // Stack the common section and subtype sections vertically. Their
        // widths are adjusted by the resize handler so the visible form
        // remains aligned with the viewport.
        _stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, FlowDirection = FlowDirection.TopDown,
            BackColor = UiTheme.Background, Margin = new Padding(0), Padding = new Padding(0)
        };
        _scrollHost.Controls.Add(_stack);
        _scrollHost.Resize += (_, _) => ResizeSections();
        layout.Controls.Add(_scrollHost, 0, 1);

        _role.Items.AddRange(new object[] { "Performer", "Crew", "Vendor" });
        _role.SelectedIndexChanged += (_, _) => SwitchRole();
        _name.MaxLength = 120; _name.PlaceholderText = "e.g. Alex Morgan";
        _telephone.MaxLength = 25; _telephone.PlaceholderText = "At least 7 digits";
        _email.MaxLength = 254; _email.PlaceholderText = "name@example.com";
        _genres.PlaceholderText = "Exactly 2 distinct genres, e.g. Rock, Jazz";
        _vendor.MaxLength = 120; _vendor.PlaceholderText = "Business or stall name";
        _categories.PlaceholderText = "Exactly 3 categories, e.g. Food, Drinks, Snacks";
        _employment.Items.AddRange(new object[] { "FullTime (25–40 hours)", "PartTime (1–24 hours)" });
        _employment.SelectedIndexChanged += (_, _) => AdjustHourRange();

        // Create the shared contact section once for all three roles. The
        // role-specific sections use the same layout factory but expose only
        // their own data fields.
        var common = Section("BASIC INFORMATION", ("Role", _role), ("Full name", _name),
            ("Telephone", _telephone), ("Email address", _email));
        _performerSection = Section("PERFORMER DETAILS", ("Performance fee", _fee),
            ("Music genres", _genres));
        _crewSection = Section("CREW DETAILS", ("Hourly rate", _rate),
            ("Employment", _employment), ("Hours per week", _hours));
        _vendorSection = Section("VENDOR DETAILS", ("Business / stall", _vendor),
            ("Product categories", _categories));
        _stack.Controls.Add(common);
        _stack.Controls.Add(_performerSection);
        _stack.Controls.Add(_crewSection);
        _stack.Controls.Add(_vendorSection);
        ResizeSections();

        // Keep validation feedback and save or cancel controls outside the
        // scrolling input region. The operator can therefore correct entries
        // without losing access to the final actions.
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            BackColor = Color.White, Padding = new Padding(20, 12, 23, 12)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _error.Dock = DockStyle.Fill;
        footer.Controls.Add(_error, 0, 0);
        // Group the save and cancel actions at the right side of the editor.
        // The save caption reflects whether a new person or an existing
        // record is being persisted.
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = Color.White
        };
        var save = UiTheme.Button(_original is null ? "Save person" : "Save changes", true);
        save.Width = 132;
        save.Click += (_, _) => Save();
        var cancel = UiTheme.Button("Cancel"); cancel.Width = 86;
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        footer.Controls.Add(actions, 1, 0);
        layout.Controls.Add(footer, 0, 2);
        AcceptButton = save;
        CancelButton = cancel;
    }

    // Create a titled form section from an ordered collection of label
    // and control pairs. Shared sizing and alignment allow the common,
    // performer, crew and vendor sections to follow the same layout
    // rules.
    private static TableLayoutPanel Section(string caption, params (string Caption, Control Input)[] fields)
    {
        var section = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = fields.Length + 1,
            Width = 650, Height = 64 + 56 * fields.Length,
            BackColor = Color.White, Padding = new Padding(18, 12, 18, 12),
            Margin = new Padding(0, 0, 0, 14), AutoSize = false
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        var title = UiTheme.Text(caption, 9, UiTheme.Accent, true);
        section.Controls.Add(title, 0, 0);
        // Create one row for every label and input pair supplied by the
        // caller. This makes each role section consistent without hardcoding
        // a different arrangement for each attribute.
        for (int i = 0; i < fields.Length; i++)
        {
            section.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = new Padding(0), Padding = new Padding(0), BackColor = Color.White
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var name = UiTheme.Text(fields[i].Caption, 9.7f, UiTheme.Ink, true);
            name.Dock = DockStyle.Fill;
            row.Controls.Add(name, 0, 0);
            var input = fields[i].Input;
            input.Dock = DockStyle.Fill;
            row.Controls.Add(input, 1, 0);
            section.Controls.Add(row, 0, i + 1);
        }
        return section;
    }

    // Match the section widths to the available scroll host area.
    // Account for the scrollbar and padding so text inputs do not extend
    // beyond the viewport when users resize the editor.
    private void ResizeSections()
    {
        // | _scrollHost is null) return;|Ignore resize callbacks fired
        // before the layout has been fully constructed. The calculation
        // relies on both the stack and the scroll host being available.
        if (_stack is null || _scrollHost is null) return;
        int usable = Math.Max(550, _scrollHost.ClientSize.Width - _scrollHost.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
        if (_stack.Width != usable) _stack.Width = usable;
        foreach (Control section in _stack.Controls)
            if (section.Width != usable) section.Width = usable;
    }

    // Copy an existing person's common and role-specific properties into
    // the controls. Preserve the original role on edits to avoid
    // replacing the persisted subtype and its associated relationship
    // records.
    private void Prefill()
    {
        _role.SelectedIndex = _original is null ? 0 : (int)_original.Role - 1;
        _role.Enabled = _original is null;
        _employment.SelectedIndex = 0;
        // Creation has no persisted record to restore. Only edit mode copies
        // the common and subtype properties into the controls.
        if (_original is null) return;
        _name.Text = _original.Name;
        _telephone.Text = _original.Telephone;
        _email.Text = _original.Email;
        // Use pattern matching to retrieve the appropriate subtype's
        // attributes. The original domain object's concrete type determines
        // which controls are populated.
        switch (_original)
        {
            case Performer performer:
                _fee.Value = performer.Fee;
                _genres.Text = string.Join(", ", performer.Genres);
                break;
            case Crew crew:
                _rate.Value = crew.HourlyRate;
                _employment.SelectedIndex = crew.EmploymentType == EmploymentType.PartTime ? 1 : 0;
                _hours.Value = crew.WeeklyHours;
                break;
            case Vendor vendor:
                _vendor.Text = vendor.VendorName;
                _categories.Text = string.Join(", ", vendor.Categories);
                break;
        }
    }

    // Toggle the visibility of the performer, crew and vendor sections
    // according to the selected role. Only the active subtype's controls
    // should be relevant when constructing the domain model at save
    // time.
    private void SwitchRole()
    {
        // Guard against selection events during initialisation, before all
        // subtype panels exist. Subsequent events can safely toggle the
        // role-specific sections.
        if (_performerSection is null || _crewSection is null || _vendorSection is null) return;
        _stack.SuspendLayout();
        _performerSection.Visible = _role.SelectedIndex == 0;
        _crewSection.Visible = _role.SelectedIndex == 1;
        _vendorSection.Visible = _role.SelectedIndex == 2;
        _stack.ResumeLayout(true);
    }

    // Constrain the weekly-hours control to the selected employment
    // type's allowed interval. Reset the control bounds safely and clamp
    // its current value so switching between full-time and part-time
    // does not leave an invalid numeric selection.
    private void AdjustHourRange()
    {
        // Widen the allowed range before narrowing it; switching from 25h full-time
        // to a maximum of 24h part-time must never throw ArgumentOutOfRangeException.
        bool isFullTime = _employment.SelectedIndex != 1;
        decimal min = isFullTime ? 25 : 1;
        // Choose the allowed upper limit from employment type. The companion
        // minimum and current value are adjusted to respect the full-time or
        // part-time interval.
        decimal max = isFullTime ? 40 : 24;
        decimal corrected = Math.Clamp(_hours.Value, min, max);
        _hours.Minimum = 0;
        _hours.Maximum = 40;
        _hours.Minimum = min;
        _hours.Maximum = max;
        _hours.Value = corrected;
    }

    // Convert a comma-separated text field into trimmed labels for genre
    // or category validation. The shared business service remains
    // responsible for enforcing exact counts, distinct values and length
    // constraints.
    private static string[] ParseLabels(string raw) =>
        raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // Construct the appropriate concrete FestivalPerson subtype from the
    // common and visible role-specific values. Preserve PersonID for
    // edits, allowing the same service interface to persist all three
    // domain types polymorphically.
    private FestivalPerson BuildPerson()
    {
        FestivalPerson person = _role.SelectedIndex switch
        {
            0 => new Performer(_name.Text, _telephone.Text, _email.Text, _fee.Value, ParseLabels(_genres.Text)),
            1 => new Crew(_name.Text, _telephone.Text, _email.Text, _rate.Value,
                _employment.SelectedIndex == 1 ? EmploymentType.PartTime : EmploymentType.FullTime,
                decimal.ToInt32(_hours.Value)),
            2 => new Vendor(_name.Text, _telephone.Text, _email.Text, _vendor.Text, ParseLabels(_categories.Text)),
            _ => throw new FestivalValidationException("Please select a role.")
        };
        // Retain the primary key during editing so the repository updates
        // the existing row. New domain objects leave identity generation to
        // the database.
        if (_original is not null) person.PersonId = _original.PersonId;
        return person;
    }

    // Build and validate the domain object before invoking the shared
    // service. Differentiate create and edit paths, return a successful
    // dialog result only after persistence, and keep the form available
    // for correction when errors occur.
    private void Save()
    {
        try
        {
            var person = BuildPerson();
            FestivalService.Validate(person);
            if (_original is null) SavedPersonId = _service.Add(person);
            else
            {
                if (!_service.Edit(person))
                {
                    ShowInputError("This person no longer exists. Refresh the list.");
                    return;
                }
                SavedPersonId = person.PersonId;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) when (ex is FestivalValidationException or ArgumentException)
        {
            ShowInputError(ex.Message);
        }
        catch (FestivalPersistenceException ex)
        {
            _error.ForeColor = UiTheme.Danger;
            _error.Text = "Database operation failed.";
            MessageBox.Show(this, ex.Message, "Database error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // Display validation feedback in the dialog and retain the entered
    // information. This allows the operator to correct the offending
    // fields without having to reopen the editor or retype the whole
    // record.
    private void ShowInputError(string message)
    {
        _error.ForeColor = UiTheme.Danger;
        _error.Text = message;
        MessageBox.Show(this, message, "Check the entered details",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
