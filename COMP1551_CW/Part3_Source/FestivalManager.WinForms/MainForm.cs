
using System.Drawing;
using FestivalManager.Business;
using FestivalManager.Models;
using MySqlConnector;

namespace FestivalManager.WinFormsApp;

public sealed partial class MainForm : Form
{
    // Represent supported destinations as an enum rather than free-form
    // strings. The navigation switch can therefore identify each page
    // consistently without interpreting sidebar text.
    private enum Page { Dashboard, People, Tasks, Costs, Audit, Briefing, Guide }

    // Use dependency injection for shared person rules. The main form
    // coordinates the interface; it does not duplicate person validation
    // or SQL.
    private readonly FestivalService _service;
    private readonly OperationsRepository _operations;
    // Retain a read-only snapshot of the optional schedule and track
    // whether its schema has been installed. An empty array is safe
    // before the first database refresh.
    private IReadOnlyList<FestivalTask> _tasks = Array.Empty<FestivalTask>();
    private bool _extensionsReady;
    // Keep permanent shell controls separate from the page content.
    // Navigation can replace the workspace while retaining header labels
    // and database feedback.
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, BackColor = UiTheme.Background };
    private readonly Label _title = UiTheme.Text("Dashboard", 20, UiTheme.Ink, true);
    private readonly Label _subtitle = UiTheme.Text("Festival operations", 9.5f, UiTheme.Muted);
    private readonly Label _status = UiTheme.Text("Starting...", 8.7f, UiTheme.Muted);
    private readonly Label _connectionIndicator = UiTheme.Text("●  MYSQL CONNECTED", 8.8f,
        Color.FromArgb(89, 223, 175), true);
    private readonly Dictionary<Page, Button> _nav = new();
    // Context-sensitive header: creating a person only makes sense on the People page.
    private Button? _headerNewPerson;
    private Button? _headerRefresh;
    // Maintain session activity separately from the persisted audit log.
    // People snapshots and their filtered projections are distinct
    // collections with different responsibilities.
    private readonly List<string> _sessionActivity = new();
    private IReadOnlyList<FestivalPerson> _people = Array.Empty<FestivalPerson>();
    private List<FestivalPerson> _filtered = new();
    // Keep references to the directory controls only while their page is
    // active. Nullable fields let handlers tolerate navigation before
    // the page has been created.
    private DataGridView? _grid;
    private TextBox? _searchBox;
    private ComboBox? _roleBox;
    private ComboBox? _sortBox;
    private Label? _countLabel;
    private Label? _pageLabel;
    private Label? _selectionLabel;
    private Button? _previous;
    private Button? _next;
    private Button? _editButton;
    private Button? _deleteButton;
    private Button? _copyButton;
    // Store the user's filtering and paging choices outside the
    // controls. Rebuilding the directory can then restore the same state
    // and clamp it to available records.
    private string _search = string.Empty;
    private PersonRole? _roleFilter;
    private int _sort = 0;
    private int _pageNumber = 1;
    private const int PageSize = 12;
    private Page _currentPage = Page.Dashboard;

    // Initialise the desktop shell with an injected business service and
    // a separate operations adapter. Defer the initial database load
    // until the form is shown, and register keyboard shortcuts once for
    // the lifetime of the window.
    public MainForm(FestivalService service, string connectionString)
    {
        // The injected service owns person operations. Construct the
        // optional repository with the same configured database connection
        // so both interfaces work against consistent data.
        _service = service;
        _operations = new OperationsRepository(connectionString);
        Text = "FestivalManager Studio v3.5.4  |  Event Operations Suite";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1390, 875);
        MinimumSize = new Size(1120, 710);
        BackColor = UiTheme.Background;
        Font = UiTheme.Font(10);
        // Let Windows scale the form for the monitor resolution. Key preview
        // allows the parent window to handle supported shortcuts even when a
        // child input has focus.
        AutoScaleMode = AutoScaleMode.Dpi;
        Icon = SystemIcons.Application;
        KeyPreview = true;
        // Create the persistent shell before navigating to the first page.
        // The Shown event performs initial database access after the window
        // is available for error messages.
        BuildShell();
        Navigate(Page.Dashboard);
        Shown += (_, _) => RefreshData();
        KeyDown += OnShortcut;
    }

    // Build a reusable table layout for the responsive desktop pages.
    // The container fills its parent, starts with no spacing, and
    // inherits the application background; callers specify the
    // individual row and column sizes.
    private static TableLayoutPanel Table(int rows, int columns)
    {
        return new TableLayoutPanel
        {
            RowCount = rows, ColumnCount = columns, Dock = DockStyle.Fill,
            Margin = new Padding(0), Padding = new Padding(0),
            BackColor = UiTheme.Background
        };
    }

    // Construct the persistent navigation, header, workspace and status
    // areas. Only the workspace content changes during navigation,
    // keeping the branding, database indicator and contextual commands
    // available without recreating the entire window.
    private void BuildShell()
    {
        // TableLayoutPanel, rather than overlapping Dock.Left/Dock.Fill siblings,
        // prevents the sidebar from obscuring content at high-DPI scaling.
        var root = Table(1, 2);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 245));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        // Allocate permanent vertical regions for branding, navigation and
        // connection information. The middle menu expands while the header
        // and footer remain predictable.
        var sidebar = Table(3, 1);
        sidebar.BackColor = UiTheme.Sidebar;
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(sidebar, 0, 0);

        // Show the application identity and version in a dedicated area.
        // These labels remain unchanged while the operator moves between the
        // seven pages.
        var brand = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Sidebar, Padding = new Padding(23, 29, 12, 0) };
        var brandTitle = UiTheme.Text("FESTIVAL STUDIO", 11.6f, Color.White, true);
        brandTitle.Dock = DockStyle.Top;
        brandTitle.Height = 36;
        var brandSub = UiTheme.Text("OPERATIONS  •  V3.5.4", 8.0f, Color.FromArgb(151, 170, 193), true);
        brandSub.Dock = DockStyle.Top;
        brandSub.Height = 26;
        brand.Controls.Add(brandSub);
        brand.Controls.Add(brandTitle);
        sidebar.Controls.Add(brand, 0, 0);

        // Give each navigation destination its own row and leave unused
        // vertical space below. Typed page values, not the visual numbers,
        // determine the target screen.
        var menu = Table(8, 1);
        menu.BackColor = UiTheme.Sidebar;
        menu.Padding = new Padding(12, 0, 12, 0);
        menu.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 7; ++i) menu.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
        menu.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        NavButton(menu, 0, Page.Dashboard, "01    Overview");
        NavButton(menu, 1, Page.People, "02    People");
        NavButton(menu, 2, Page.Tasks, "03    Tasks & schedule");
        NavButton(menu, 3, Page.Costs, "04    Finance");
        NavButton(menu, 4, Page.Audit, "05    Activity log");
        NavButton(menu, 5, Page.Briefing, "06    Briefing");
        NavButton(menu, 6, Page.Guide, "07    Guide");
        sidebar.Controls.Add(menu, 0, 1);

        // Place database feedback at the bottom of the sidebar. The
        // indicator is updated by refresh and persistence-error handling
        // rather than by an individual page.
        var connection = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 16, 8, 0), BackColor = UiTheme.Sidebar };
        _connectionIndicator.Height = 32;
        _connectionIndicator.Dock = DockStyle.Top;
        var edition = UiTheme.Text("DESKTOP  •  .NET 8", 8, Color.FromArgb(154, 171, 190));
        edition.Height = 26;
        edition.Dock = DockStyle.Top;
        connection.Controls.Add(edition);
        connection.Controls.Add(_connectionIndicator);
        sidebar.Controls.Add(connection, 0, 2);

        // Reserve the central column for a fixed header and status bar
        // surrounding a flexible workspace. The data pages can expand
        // without covering the sidebar.
        var right = Table(3, 1);
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(right, 1, 0);

        // Split the header into page information and contextual commands.
        // This leaves the workspace itself free for data tables, editors and
        // charts.
        var header = Table(1, 2);
        header.BackColor = Color.White;
        header.Padding = new Padding(24, 14, 22, 12);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Reuse the title and subtitle labels for all destinations.
        // Navigation updates their text instead of constructing an
        // independent heading for each screen.
        var titles = Table(2, 1);
        titles.BackColor = Color.White;
        titles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titles.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        titles.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
        _title.Dock = DockStyle.Fill;
        _subtitle.Dock = DockStyle.Fill;
        titles.Controls.Add(_title, 0, 0);
        titles.Controls.Add(_subtitle, 0, 1);
        header.Controls.Add(titles, 0, 0);
        // Align the primary actions at the right edge of the header. Their
        // click handlers reuse the same methods called by keyboard
        // shortcuts.
        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false, FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.White, Padding = new Padding(0, 13, 0, 0)
        };
        // Register person creation once and let page navigation control its
        // visibility. Refresh remains a separate action for explicitly
        // reloading persisted data.
        _headerNewPerson = UiTheme.Button("+ New person", true);
        _headerNewPerson.Width = 138;
        _headerNewPerson.Click += (_, _) => AddPerson();
        _headerRefresh = UiTheme.Button("Refresh");
        _headerRefresh.Width = 104;
        _headerRefresh.Click += (_, _) => RefreshData();
        tools.Controls.Add(_headerNewPerson);
        tools.Controls.Add(_headerRefresh);
        header.Controls.Add(tools, 1, 0);
        right.Controls.Add(header, 0, 0);

        // Apply consistent space around the replaceable page host. The
        // surrounding shell continues to display navigation and operation
        // feedback.
        var workspace = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Background,
            Padding = new Padding(20, 17, 20, 18) };
        workspace.Controls.Add(_pageHost);
        right.Controls.Add(workspace, 0, 1);
        var statusBar = new Panel { Dock = DockStyle.Fill, BackColor = Color.White,
            Padding = new Padding(22, 0, 12, 0) };
        _status.Dock = DockStyle.Fill;
        statusBar.Controls.Add(_status);
        right.Controls.Add(statusBar, 0, 2);
    }

    // Bind one navigation button to a typed Page value. The dictionary
    // retains its reference so the active page can be highlighted
    // without relying on its display caption, and exceptions are routed
    // through the shared UI operation handler.
    private void NavButton(TableLayoutPanel menu, int row, Page page, string caption)
    {
        // Use consistent sidebar styling rather than the default Windows
        // button appearance. The click event is bound to the specific enum
        // value passed by the caller.
        var button = new Button
        {
            Text = caption, Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4), Padding = new Padding(14, 0, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat,
            BackColor = UiTheme.Sidebar, ForeColor = Color.FromArgb(198, 210, 226),
            Font = UiTheme.Font(9.8f, FontStyle.Bold), UseVisualStyleBackColor = false,
            UseMnemonic = false, Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = UiTheme.SidebarHover;
        button.Click += (_, _) => TryOperation(() => Navigate(page));
        menu.Controls.Add(button, 0, row);
        _nav.Add(page, button);
    }

    // Create a section heading with the common typography and ink
    // colour. Keeping the label factory in one place avoids inconsistent
    // font sizes and styling across independently rendered pages.
    private static Label Heading(string text, float size = 12) => UiTheme.Text(text, size, UiTheme.Ink, true);

    // Switch the current page, update its descriptive heading and
    // sidebar selection, then rebuild its content from the current data.
    // Clear references to controls belonging to the old page during
    // the transition to prevent stale UI access.
    private void Navigate(Page page)
    {
        // Track the destination before rebuilding its contents. The same
        // value controls header actions, shortcuts and the page selected
        // during a later refresh.
        _currentPage = page;
        // Visually distinguish the current page while restoring inactive
        // button colours. The selection does not depend on keyboard focus or
        // mouse hover state.
        foreach (var item in _nav)
        {
            bool active = item.Key == page;
            item.Value.BackColor = active ? UiTheme.SidebarActive : UiTheme.Sidebar;
            item.Value.ForeColor = active ? Color.FromArgb(79, 238, 218) : Color.FromArgb(198, 210, 226);
        }
        // Provide descriptive page context through a switch expression. Each
        // title and subtitle identifies the work available in that part of
        // the application.
        (_title.Text, _subtitle.Text) = page switch
        {
            Page.Dashboard => ("Operations overview", "Your festival at a glance · live MySQL data"),
            Page.People => ("People directory", "Manage the talent, crew and partners behind the event"),
            Page.Tasks => ("Tasks & schedule", "Plan work, assign owners and track what is due"),
            Page.Costs => ("Finance & insights", "Role-specific estimates and exportable financial reports"),
            Page.Audit => ("Activity log", "Persistent history of changes recorded by this desktop app"),
            Page.Briefing => ("Operations briefing", "Upcoming work, risk flags and exportable event summary"),
            _ => ("Guide & project", "Features, shortcuts and application notes")
        };
        UpdateHeaderActions(page);
        // Suspend layout while removing old controls and constructing their
        // replacements. Resuming layout after the switch avoids intermediate
        // layout work for pages that are about to be discarded.
        _pageHost.SuspendLayout();
        _grid = null; _searchBox = null; _roleBox = null; _sortBox = null;
        // Remove and dispose the previous page's child controls
        // individually. Their resources belong to the old page and must not
        // remain attached to the persistent workspace.
        while (_pageHost.Controls.Count > 0)
        {
            var old = _pageHost.Controls[0];
            _pageHost.Controls.RemoveAt(0);
            old.Dispose();
        }
        _countLabel = null; _pageLabel = null; _selectionLabel = null; _previous = null; _next = null;
        _editButton = null; _deleteButton = null; _copyButton = null;
        // Clear the references held by the optional task interface as part
        // of the page transition. The separate task filter values are not
        // cleared, so task filtering survives navigation.
        ResetOperationsControls();
        // Dispatch rendering by the selected Page enum. The rendering
        // methods compose the current screen but do not replace the
        // persistent shell or instantiate a second main form.
        switch (page)
        {
            case Page.Dashboard: RenderDashboard(); break;
            case Page.People: RenderPeople(); break;
            case Page.Tasks: RenderTasks(); break;
            case Page.Costs: RenderCosts(); break;
            case Page.Audit: RenderAudit(); break;
            case Page.Briefing: RenderBriefing(); break;
            case Page.Guide: RenderGuide(); break;
        }
        // Recalculate the layout once all new content has been added. This
        // gives the new page the final workspace dimensions rather than an
        // intermediate size.
        _pageHost.ResumeLayout(true);
    }

    // Keep creation and refresh controls relevant to the current screen.
    // The new-person action is visible only on the directory, avoiding
    // an unexpected person editor when users are working with tasks or
    // finance.
    /// <summary>
    /// Header actions are page-specific. Tasks have their own "+ New task" toolbar;
    /// Finance, Activity Log and Briefing have their own export/copy actions.
    /// The Guide has no database operations, so even Refresh is hidden there.
    /// </summary>
    private void UpdateHeaderActions(Page page)
    {
        if (_headerNewPerson is not null)
            _headerNewPerson.Visible = page == Page.People;
        if (_headerRefresh is not null)
            _headerRefresh.Visible = page != Page.Guide;
    }

    // Dashboard, Cost Insights and Help can scroll vertically on smaller screens
    // instead of cropping their lower sections.
    // Host the content in a scrolling panel and enforce a minimum layout
    // height. This prevents sections from disappearing when the window
    // is reduced or Windows scales its controls for high-DPI displays.
    private void ShowScrollablePage(TableLayoutPanel content, int minimumHeight)
    {
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Background };
        content.Dock = DockStyle.Top;
        content.Height = minimumHeight;
        viewport.Controls.Add(content);
        viewport.Resize += (_, _) => content.Height = Math.Max(minimumHeight, viewport.ClientSize.Height);
        _pageHost.Controls.Add(viewport);
    }

    // Compose a reusable numeric summary card from its title, prominent
    // value, explanation and accent colour. The caller supplies the
    // current data; this helper does not query or mutate any festival
    // record.
    private static Control Metric(string caption, string number, string note, Color accent)
    {
        var frame = UiTheme.Surface(16);
        frame.Dock = DockStyle.Fill;
        frame.Margin = new Padding(0, 0, 10, 0);
        // The Tasks dashboard uses 128px-tall cards. The old 16px vertical padding
        // plus 35px + 52px fixed rows left only 9px for the description, so text
        // was visibly cropped. Give every metric a proper caption/value/note area.
        frame.Padding = new Padding(14, 10, 12, 10);
        var layout = Table(3, 2);
        layout.BackColor = Color.White;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 5));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var accentBar = new Panel { BackColor = accent, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        layout.Controls.Add(accentBar, 0, 0);
        layout.SetRowSpan(accentBar, 3);
        var h = UiTheme.Text(caption, 8.5f, UiTheme.Muted, true);
        h.Padding = new Padding(9, 0, 0, 0);
        // Shrink unusually long amounts to fit without cropping their digits.
        float numberSize = number.Length >= 13 ? 18 : number.Length >= 10 ? 21 : 24;
        var n = UiTheme.Text(number, numberSize, UiTheme.Ink, true);
        n.Padding = new Padding(9, 0, 0, 0);
        var foot = UiTheme.Text(note, 8.3f, UiTheme.Muted);
        foot.Padding = new Padding(9, 0, 0, 0);
        foot.AutoEllipsis = false;
        layout.Controls.Add(h, 1, 0);
        layout.Controls.Add(n, 1, 1);
        layout.Controls.Add(foot, 1, 2);
        frame.Controls.Add(layout);
        return frame;
    }

    // Summarise the current people snapshot and optional schedule using
    // a four-card header, role distribution and operational work list.
    // Render from the cached service results so the displayed counts
    // reflect the last successful refresh.
    private void RenderDashboard()
    {
        var root = Table(5, 1);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 145));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 143));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // Use equal-width summary cards so headline indicators are visually
        // comparable. The metrics are computed by the page from its current
        // data rather than stored in the card controls.
        var metrics = Table(1, 4);
        for (int i = 0; i < 4; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        metrics.Controls.Add(Metric("TOTAL PEOPLE", _people.Count.ToString(), "Contacts on file", UiTheme.Accent), 0, 0);
        metrics.Controls.Add(Metric("PERFORMERS", _people.Count(p => p.Role == PersonRole.Performer).ToString(), "Artists and music", UiTheme.Blue), 1, 0);
        metrics.Controls.Add(Metric("CREW", _people.Count(p => p.Role == PersonRole.Crew).ToString(), "Operations team", UiTheme.Amber), 2, 0);
        metrics.Controls.Add(Metric("VENDORS", _people.Count(p => p.Role == PersonRole.Vendor).ToString(), "Food and retail", UiTheme.Purple), 3, 0);
        root.Controls.Add(metrics, 0, 0);
        root.Controls.Add(UiTheme.Gap(12), 0, 1);
        // Group the dashboard's operational guidance and direct navigation
        // actions. The card links staff to the pages where records and
        // deadlines can be managed.
        var welcome = UiTheme.Surface(20);
        welcome.Dock = DockStyle.Fill;
        // Split introductory information from its action controls. The
        // percentage layout adapts the relative widths to the current
        // dashboard area.
        var welcomeGrid = Table(1, 2);
        welcomeGrid.BackColor = Color.White;
        welcomeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        welcomeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        welcomeGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Separate the welcome heading and supporting message into
        // independent rows. This keeps the text readable when the display is
        // scaled.
        var welcomeText = Table(2, 1);
        welcomeText.BackColor = Color.White;
        welcomeText.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        welcomeText.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        welcomeText.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        welcomeText.Controls.Add(Heading("Keep your festival moving", 16), 0, 0);
        welcomeText.Controls.Add(UiTheme.Text(_extensionsReady ? $"{_tasks.Count(t => t.Status != TaskProgress.Done)} open tasks  •  track owners, deadlines and people." : "Manage your team and enable the optional task board when ready.", 10, UiTheme.Muted), 0, 1);
        welcomeGrid.Controls.Add(welcomeText, 0, 0);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White,
            FlowDirection = FlowDirection.RightToLeft, WrapContents = true, Padding = new Padding(0, 24, 0, 0) };
        var open = UiTheme.Button("Open people", true); open.Width = 135;
        open.Click += (_, _) => Navigate(Page.People);
        var cost = UiTheme.Button("Task board"); cost.Width = 119;
        cost.Click += (_, _) => TryOperation(() => Navigate(Page.Tasks));
        actions.Controls.Add(open); actions.Controls.Add(cost);
        welcomeGrid.Controls.Add(actions, 1, 0);
        welcome.Controls.Add(welcomeGrid);
        root.Controls.Add(welcome, 0, 2);
        root.Controls.Add(UiTheme.Gap(12), 0, 3);
        // Reserve the lower dashboard area for both role composition and
        // operational activity. Each region can present a different type of
        // information without sharing one overloaded table.
        var lower = Table(1, 2);
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        lower.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Create a dedicated surface for the team distribution
        // visualisation. The chart receives role counts from the people
        // snapshot when the page is rendered.
        var composition = UiTheme.Surface(18);
        composition.Margin = new Padding(0, 0, 6, 0); composition.Dock = DockStyle.Fill;
        var c = Table(2, 1);
        c.BackColor = Color.White;
        c.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        c.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        c.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        c.Controls.Add(Heading("Team composition  /  live role distribution", 12), 0, 0);
        c.Controls.Add(new RoleDonutChart(
            _people.Count(p => p.Role == PersonRole.Performer),
            _people.Count(p => p.Role == PersonRole.Crew),
            _people.Count(p => p.Role == PersonRole.Vendor)), 0, 1);
        composition.Controls.Add(c);
        lower.Controls.Add(composition, 0, 0);
        // Show upcoming work or recent session actions in a distinct panel.
        // The data available depends on whether the optional scheduling
        // schema is present.
        var activity = UiTheme.Surface(18);
        activity.Dock = DockStyle.Fill; activity.Margin = new Padding(6, 0, 0, 0);
        var activityLayout = Table(2, 1);
        activityLayout.BackColor = Color.White;
        activityLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        activityLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        activityLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        activityLayout.Controls.Add(Heading(_extensionsReady ? "Next tasks & deadlines" : "Recent activity", 12), 0, 0);
        // Use a simple read-only list of concise operational messages rather
        // than exposing editable task objects in the overview. Detailed
        // changes belong on the task or people page.
        var activityList = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = UiTheme.Font(9.3f),
            BackColor = Color.White, ForeColor = UiTheme.Muted, IntegralHeight = false
        };
        if (_extensionsReady)
        {
            // Take a small chronological selection of unfinished work for the
            // overview. The full task board remains the place to inspect all
            // assignments and update their statuses.
            foreach (var task in _tasks.Where(t => t.Status != TaskProgress.Done)
                .OrderBy(t => t.ScheduledAt).Take(8))
            {
                // Truncate long task titles in the summary list to fit the limited
                // width. The persisted title is unchanged; only the dashboard
                // representation is abbreviated.
                var shortTitle = task.Title.Length > 28 ? task.Title[..25] + "..." : task.Title;
                var overdue = task.ScheduledAt < DateTime.Now ? "  ! DUE" : "";
                activityList.Items.Add($"{task.ScheduledAt:dd MMM HH:mm}   {shortTitle}{overdue}");
            }
            if (activityList.Items.Count == 0) activityList.Items.Add("All tasks complete. Add a new assignment when ready.");
        }
        else if (_sessionActivity.Count == 0) activityList.Items.Add("No changes this session yet.");
        else foreach (var evt in _sessionActivity.Take(8)) activityList.Items.Add(evt);
        activityLayout.Controls.Add(activityList, 0, 1);
        activity.Controls.Add(activityLayout);
        lower.Controls.Add(activity, 1, 0);
        root.Controls.Add(lower, 0, 4);
        ShowScrollablePage(root, 605);
    }

    // Draw a labelled proportional role bar against the total
    // population. An empty population maps to zero instead of division
    // by zero, and the fill is calculated from the available width when
    // the control resizes.
    private static Control RoleProgress(string title, int count, int total, Color accent)
    {
        // Allocate a heading row and a progress-track row. The visual bar
        // supplements the exact count and percentage shown in text.
        var row = Table(2, 1);
        row.BackColor = Color.White;
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 13));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var line = Table(1, 2);
        line.BackColor = Color.White;
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 78));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        line.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        line.Controls.Add(UiTheme.Text(title, 9.5f, UiTheme.Muted), 0, 0);
        var number = UiTheme.Text(total == 0 ? "0%" : $"{100d * count / total:0}%  ({count})", 8.8f, UiTheme.Ink, true);
        number.TextAlign = ContentAlignment.MiddleRight;
        line.Controls.Add(number, 1, 0);
        row.Controls.Add(line, 0, 0);
        var progress = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Line,
            Margin = new Padding(0, 3, 6, 3) };
        // Handle an empty festival without dividing by zero. The
        // proportional fill represents a role's share of the population, not
        // its absolute number of records.
        var fillFraction = total == 0 ? 0d : (double)count / total;
        // Draw the coloured fraction whenever Windows repaints the progress
        // control. Calculating the pixel length at paint time keeps the
        // visual proportion correct when the control width changes.
        progress.Paint += (_, e) =>
        {
            int length = (int)Math.Round(progress.ClientSize.Width * fillFraction);
            if (length > 0)
            {
                using var brush = new SolidBrush(accent);
                e.Graphics.FillRectangle(brush, 0, 0, length, progress.ClientSize.Height);
            }
        };
        row.Controls.Add(progress, 0, 1);
        return row;
    }

    // Build the People directory with search, role filtering, sorting,
    // paginated rows and selection-dependent commands. Bind events to
    // the existing filter state so refreshing or returning to the page
    // does not unnecessarily discard the user's choices.
    private void RenderPeople()
    {
        var root = Table(5, 1);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // Group directory filter controls above the table. Search, role and
        // sort inputs operate on the same cached data, and exporting uses
        // the resulting complete filtered list.
        var filters = UiTheme.Surface(13);
        filters.Dock = DockStyle.Fill;
        // Reserve separate columns for text search, role choice, sort choice
        // and export. The layout prevents overlapping controls when the
        // directory width changes.
        var filterGrid = Table(1, 4);
        filterGrid.BackColor = Color.White;
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        filterGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));
        filterGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _searchBox = new TextBox { Dock = DockStyle.Fill, Font = UiTheme.Font(10),
            PlaceholderText = "Search name, email or phone...", Margin = new Padding(8, 12, 8, 10),
            BorderStyle = BorderStyle.FixedSingle, Text = _search };
        // Update the search state in response to text changes. Resetting
        // pagination before applying a new search ensures users start at the
        // first available result page.
        _searchBox.TextChanged += (_, _) => { _search = _searchBox.Text; _pageNumber = 1; ApplyFilters(); };
        _roleBox = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            Font = UiTheme.Font(9.4f), Margin = new Padding(6, 11, 6, 9) };
        _roleBox.Items.AddRange(new object[] { "All roles", "Performer", "Crew", "Vendor" });
        _roleBox.SelectedIndex = _roleFilter switch
        {
            PersonRole.Performer => 1, PersonRole.Crew => 2, PersonRole.Vendor => 3, _ => 0
        };
        // Translate the dropdown selection into the corresponding optional
        // role filter. A change in role can substantially reduce the result
        // count, so begin again at the first page.
        _roleBox.SelectedIndexChanged += (_, _) =>
        {
            _roleFilter = _roleBox.SelectedIndex switch
            {
                1 => PersonRole.Performer, 2 => PersonRole.Crew, 3 => PersonRole.Vendor, _ => null
            };
            _pageNumber = 1; ApplyFilters();
        };
        _sortBox = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            Font = UiTheme.Font(9.4f), Margin = new Padding(6, 11, 6, 9) };
        _sortBox.Items.AddRange(new object[] { "Newest ID", "Name A–Z", "Name Z–A" });
        _sortBox.SelectedIndex = _sort;
        // Keep the selected sort mode as part of page state and regenerate
        // the visible result rows. Ordering changes display order but do not
        // alter database identities.
        _sortBox.SelectedIndexChanged += (_, _) => { _sort = _sortBox.SelectedIndex; _pageNumber = 1; ApplyFilters(); };
        // Expose the report command alongside the filters because it exports
        // the currently matching contacts. A later confirmation protects the
        // disclosure of personal information.
        var csv = UiTheme.Button("Export Excel");
        csv.Dock = DockStyle.Fill; csv.Margin = new Padding(5, 7, 5, 7);
        csv.Click += (_, _) => ExportFiltered();
        filterGrid.Controls.Add(_searchBox, 0, 0);
        filterGrid.Controls.Add(_roleBox, 1, 0);
        filterGrid.Controls.Add(_sortBox, 2, 0);
        filterGrid.Controls.Add(csv, 3, 0);
        filters.Controls.Add(filterGrid);
        root.Controls.Add(filters, 0, 0);
        root.Controls.Add(UiTheme.Gap(12), 0, 1);

        // Place the people grid in its own padded surface. The grid uses
        // explicit columns so the displayed contact details remain distinct
        // from model internals.
        var tableShell = UiTheme.Surface(12);
        tableShell.Dock = DockStyle.Fill;
        _grid = CreateGrid();
        // Subtle role color accents make the directory easier to scan without
        // replacing the shared navy/mint table theme.
        // A DataGridView can still emit CellFormatting while its page is being
        // removed/disposed. Navigate() clears _grid before disposing old controls,
        // therefore NEVER dereference the mutable _grid field in this handler.
        // Use the event sender, which is the grid that raised this event.
        _grid.CellFormatting += (sender, e) =>
        {
            if (sender is not DataGridView sourceGrid || sourceGrid.IsDisposed ||
                _currentPage != Page.People || e.RowIndex < 0 || e.ColumnIndex < 0 ||
                e.RowIndex >= sourceGrid.Rows.Count ||
                e.ColumnIndex >= sourceGrid.Columns.Count ||
                sourceGrid.Columns[e.ColumnIndex].Name != "Role" ||
                e.CellStyle is not { } style) return;
            switch (e.Value?.ToString())
            {
                case "Performer": style.BackColor = Color.FromArgb(236, 241, 255);
                    style.ForeColor = Color.FromArgb(59, 76, 165); break;
                case "Crew": style.BackColor = Color.FromArgb(231, 249, 243);
                    style.ForeColor = Color.FromArgb(20, 110, 96); break;
                case "Vendor": style.BackColor = Color.FromArgb(251, 243, 232);
                    style.ForeColor = Color.FromArgb(153, 93, 20); break;
                default: return;
            }
            style.Font = UiTheme.Font(9.1f, FontStyle.Bold);
        };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditSelected(); };
        // Recalculate which commands can be used whenever the selected row
        // changes. This also updates the contextual description after
        // sorting, filtering or rebinding.
        _grid.SelectionChanged += (_, _) => UpdateSelection();
        _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; } };
        tableShell.Controls.Add(_grid);
        root.Controls.Add(tableShell, 0, 2);

        // Group commands that depend on the currently selected person. The
        // selection handler enables or disables them as the displayed rows
        // change.
        var rowActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(0, 4, 0, 0),
            BackColor = UiTheme.Background
        };
        _editButton = UiTheme.Button("Edit selected", true); _editButton.Width = 135;
        _editButton.Click += (_, _) => EditSelected();
        _deleteButton = UiTheme.Button("Delete selected", destructive: true); _deleteButton.Width = 132;
        _deleteButton.Click += (_, _) => DeleteSelected();
        _copyButton = UiTheme.Button("Copy email"); _copyButton.Width = 118;
        _copyButton.Click += (_, _) => CopyEmail();
        // Provide a way to remove the active search and role restrictions.
        // Resetting the directory also restores an appropriate page number
        // for the expanded result set.
        var clear = UiTheme.Button("Clear filters"); clear.Width = 112;
        clear.Click += (_, _) =>
        {
            _search = ""; _roleFilter = null; _sort = 0; _pageNumber = 1;
            if (_searchBox is not null) _searchBox.Text = "";
            if (_roleBox is not null) _roleBox.SelectedIndex = 0;
            if (_sortBox is not null) _sortBox.SelectedIndex = 0;
            ApplyFilters();
        };
        rowActions.Controls.Add(_editButton);
        rowActions.Controls.Add(_deleteButton);
        rowActions.Controls.Add(_copyButton);
        rowActions.Controls.Add(clear);
        root.Controls.Add(rowActions, 0, 3);

        // Separate the selection summary and page controls from the main
        // data grid. This keeps feedback available even when only a small
        // number of records matches the filters.
        var bottom = UiTheme.Surface(8);
        bottom.Dock = DockStyle.Fill;
        var bottomGrid = Table(1, 2);
        bottomGrid.BackColor = Color.White;
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 59));
        bottomGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 41));
        bottomGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var left = Table(2, 1);
        left.BackColor = Color.White;
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _countLabel = UiTheme.Text("", 9.1f, UiTheme.Ink, true);
        _selectionLabel = UiTheme.Text("Select a row to edit or delete; double-click to edit.", 8.2f, UiTheme.Muted);
        left.Controls.Add(_countLabel, 0, 0);
        left.Controls.Add(_selectionLabel, 0, 1);
        bottomGrid.Controls.Add(left, 0, 0);
        // Place navigation controls together and align them to the right.
        // Previous and next actions are disabled when their corresponding
        // page does not exist.
        var pagination = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = Color.White, Padding = new Padding(0, 0, 0, 0) };
        _next = UiTheme.Button("Next >"); _next.Width = 78; _next.Height = 34;
        _next.Click += (_, _) => { _pageNumber++; ApplyFilters(); };
        _previous = UiTheme.Button("< Prev"); _previous.Width = 78; _previous.Height = 34;
        _previous.Click += (_, _) => { _pageNumber--; ApplyFilters(); };
        _pageLabel = UiTheme.Text("Page 1/1", 9, UiTheme.Muted, true);
        // In a FlowLayoutPanel this one label deliberately uses explicit bounds.
        _pageLabel.Dock = DockStyle.None;
        _pageLabel.Width = 94; _pageLabel.Height = 39;
        _pageLabel.TextAlign = ContentAlignment.MiddleCenter;
        pagination.Controls.Add(_next);
        pagination.Controls.Add(_pageLabel);
        pagination.Controls.Add(_previous);
        bottomGrid.Controls.Add(pagination, 1, 0);
        bottom.Controls.Add(bottomGrid);
        root.Controls.Add(bottom, 0, 4);
        _pageHost.Controls.Add(root);
        ApplyFilters();
    }

    // Construct a reusable read-only table with explicitly bound columns
    // and full-row selection. Apply common visual styling and disable
    // automatic column generation so model internals are not
    // accidentally exposed in the presentation.
    private static DataGridView CreateGrid()
    {
        // Configure an explicitly bound table for displaying rows rather
        // than directly editing domain objects. Edits are performed through
        // the appropriate validated dialog.
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, AutoGenerateColumns = false, ReadOnly = true,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false, BorderStyle = BorderStyle.None, BackgroundColor = Color.White,
            GridColor = UiTheme.Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 47, RowTemplate = { Height = 43 },
            EnableHeadersVisualStyles = false, Font = UiTheme.Font(9.1f)
        };
        UiTheme.StyleDataGrid(grid);
        grid.Columns.Add(Col("PersonId", "ID", 37));
        grid.Columns.Add(Col("Name", "FULL NAME", 145));
        grid.Columns.Add(Col("Role", "ROLE", 90));
        grid.Columns.Add(Col("Email", "EMAIL", 190));
        grid.Columns.Add(Col("Telephone", "TELEPHONE", 108));
        grid.Columns.Add(Col("Details", "ROLE DETAILS", 230));
        return grid;
    }

    // Create a text column bound to a named display property. The column
    // name also provides a stable identifier for later formatting, and
    // its fill weight distributes available space according to the
    // importance of the field.
    private static DataGridViewTextBoxColumn Col(string property, string caption, float weight) =>
        new() { Name = property, DataPropertyName = property, HeaderText = caption,
            FillWeight = weight, MinimumWidth = property == "PersonId" ? 50 : 90,
            SortMode = DataGridViewColumnSortMode.NotSortable };

    // Derive a display list from the in-memory people snapshot, then
    // apply the role, search and sorting selections. Retain the complete
    // filtered collection for exports while binding only the current
    // page to the grid.
    private void ApplyFilters()
    {
        IEnumerable<FestivalPerson> rows = _people;
        // Apply the selected subtype filter before text matching. An absent
        // role filter means all three domain subtypes remain eligible.
        if (_roleFilter is PersonRole role) rows = rows.Where(p => p.Role == role);
        // Only apply the text restriction when a real search term exists.
        // The directory can otherwise list all records allowed by the
        // current role filter.
        if (!string.IsNullOrWhiteSpace(_search))
        {
            string q = _search.Trim();
            rows = rows.Where(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || p.Email.Contains(q, StringComparison.OrdinalIgnoreCase)
                || p.Telephone.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        _filtered = _sort switch
        {
            1 => rows.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.PersonId).ToList(),
            2 => rows.OrderByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.PersonId).ToList(),
            _ => rows.OrderByDescending(p => p.PersonId).ToList()
        };
        // Keep at least one display page even when there are no matching
        // records. Clamp the stored page index so a deletion or narrower
        // search cannot leave an invalid page.
        var maxPages = Math.Max(1, (_filtered.Count + PageSize - 1) / PageSize);
        _pageNumber = Math.Clamp(_pageNumber, 1, maxPages);
        if (_grid is null) return;
        // Project only the requested slice of filtered records into
        // presentation rows. This reduces the number of grid rows while
        // retaining the full filtered set for exports.
        var display = _filtered.Skip((_pageNumber - 1) * PageSize).Take(PageSize)
            .Select(p => new PersonRow(p)).ToList();
        _grid.DataSource = null;
        _grid.DataSource = display;
        _grid.ClearSelection();
        // Update the visible count and navigation state using the newly
        // filtered data. Null checks allow this routine to run safely while
        // the directory is being rebuilt.
        if (_countLabel is not null) _countLabel.Text = $"{_filtered.Count} matching records  /  {_people.Count} total";
        if (_pageLabel is not null) _pageLabel.Text = $"Page {_pageNumber}/{maxPages}";
        if (_previous is not null) _previous.Enabled = _pageNumber > 1;
        if (_next is not null) _next.Enabled = _pageNumber < maxPages;
        UpdateSelection();
    }

    // Synchronise the selection description and enabled states of edit,
    // delete and copy commands. An empty or filtered-out selection must
    // not leave destructive actions enabled for a person who is no
    // longer visible.
    private void UpdateSelection()
    {
        if (_selectionLabel is null) return;
        var person = Selected();
        _selectionLabel.Text = person is null
            ? "Select a row; double-click to edit.  |  Ctrl+N add  •  Delete remove"
            : $"Selected #{person.PersonId}: {person.Name}  |  {person.Role}  •  double-click to edit";
        if (_editButton is not null) _editButton.Enabled = person is not null;
        if (_deleteButton is not null) _deleteButton.Enabled = person is not null;
        if (_copyButton is not null) _copyButton.Enabled = person is not null;
    }

    // Project only the intended contact fields and polymorphic role
    // details into a bindable row. The original model remains available
    // through its PersonID for edits and deletions.
    public sealed class PersonRow
    {
        public int PersonId { get; }
        public string Name { get; }
        public string Role { get; }
        public string Email { get; }
        public string Telephone { get; }
        public string Details { get; }
        public PersonRow(FestivalPerson p)
        {
            PersonId = p.PersonId; Name = p.Name; Role = p.Role.ToString();
            Email = p.Email; Telephone = p.Telephone; Details = p.Detail;
        }
    }

    // Resolve the grid's projected row back to the original domain
    // object by PersonID. This keeps edits and deletions tied to a
    // stable database identity rather than a row index that changes when
    // filtering or sorting.
    private FestivalPerson? Selected()
    {
        if (_grid is null || _grid.SelectedRows.Count == 0 ||
            _grid.SelectedRows[0].DataBoundItem is not PersonRow selected) return null;
        return _people.FirstOrDefault(p => p.PersonId == selected.PersonId);
    }

    // Present service-calculated performer fees and crew weekly
    // estimates separately because they have different accounting
    // periods. Build charts and detail lists from the latest people data
    // and label the calculations to avoid implying a combined festival
    // budget.
    private void RenderCosts()
    {
        // Finance units intentionally remain separate: performer fees are one-off,
        // crew totals are per-week. Never sum these two measures into one chart.
        var root = Table(6, 1);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 278));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));
        // Obtain totals through the shared business service instead of
        // redefining its cost calculations in the UI. Performer fees and
        // weekly crew wages retain their respective units.
        var summary = _service.CalculateCostSummary();
        // Use equal-width summary cards so headline indicators are visually
        // comparable. The metrics are computed by the page from its current
        // data rather than stored in the card controls.
        var metrics = Table(1, 2);
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        metrics.Controls.Add(Metric("PERFORMANCE FEES", summary.PerformerFees.ToString("N2"),
            "Total one-off fees", UiTheme.Accent), 0, 0);
        metrics.Controls.Add(Metric("CREW PAY / WEEK", summary.WeeklyCrewEstimate.ToString("N2"),
            "Weekly estimate (not three-day total)", UiTheme.Blue), 1, 0);
        root.Controls.Add(metrics, 0, 0);
        root.Controls.Add(UiTheme.Gap(12), 0, 1);

        // Use subtype-specific data for the performer fee breakdown. Sorting
        // and selection of top amounts prepare the values for the comparison
        // chart.
        var performerAmounts = _people.OfType<Performer>()
            .OrderByDescending(p => p.Fee)
            .Select(p => (p.Name, p.Fee)).ToList();
        // Calculate crew estimates from hourly rate and weekly hours. Keep
        // this list separate from appearance fees to avoid combining unlike
        // payment periods.
        var crewAmounts = _people.OfType<Crew>()
            .OrderByDescending(p => p.HourlyRate * p.WeeklyHours)
            .Select(p => (p.Name, Amount: p.HourlyRate * p.WeeklyHours)).ToList();

        // Display the two independent financial charts next to each other.
        // Each chart has its own scale and amounts supplied in a consistent
        // accounting unit.
        var charts = Table(1, 2);
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        charts.Controls.Add(FinanceChartCard("Performer fees  /  one-off", performerAmounts, UiTheme.Accent), 0, 0);
        charts.Controls.Add(FinanceChartCard("Crew pay  /  weekly", crewAmounts, UiTheme.Blue), 1, 0);
        root.Controls.Add(charts, 0, 2);
        root.Controls.Add(UiTheme.Gap(12), 0, 3);

        // The details remain available below the charts, with vertical scrolling
        // on smaller Windows screens or non-default DPI scaling.
        // Provide tabular detail in addition to bar charts. Numeric values
        // remain visible even when two bars have similar lengths or the list
        // is empty.
        var detail = Table(1, 2);
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        detail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detail.Controls.Add(CostBreakdown("Highest performer fees", performerAmounts.Take(7).ToList()), 0, 0);
        detail.Controls.Add(CostBreakdown("Weekly crew estimates", crewAmounts.Take(7).ToList()), 1, 0);
        root.Controls.Add(detail, 0, 4);

        // Make the calculation boundaries explicit for the operator. The
        // estimates are not a ticketing, invoicing or payment-processing
        // system.
        var disclaimer = UiTheme.Surface(13);
        disclaimer.Margin = new Padding(0, 10, 0, 0);
        disclaimer.Dock = DockStyle.Fill;
        var caveat = UiTheme.Text("CALCULATION NOTE    Performer fees are one-off payments. Crew figures use hourly rate × weekly hours; " +
            "they are NOT a three-day total. Charts use live MySQL-backed people data.", 9.1f, UiTheme.Muted);
        caveat.Dock = DockStyle.Fill;
        caveat.AutoEllipsis = false;
        var noteLayout = Table(1, 2);
        noteLayout.BackColor = Color.White;
        noteLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 78));
        noteLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        noteLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        noteLayout.Controls.Add(caveat, 0, 0);
        // Link the finance report action to the existing export handler.
        // This avoids repeating spreadsheet creation and personal-data
        // confirmation in the rendering method.
        var exportCosts = UiTheme.Button("Export finance Excel", true);
        exportCosts.Margin = new Padding(6, 8, 0, 8); exportCosts.Dock = DockStyle.Fill;
        exportCosts.Click += (_, _) => ExportFinanceCsv();
        noteLayout.Controls.Add(exportCosts, 1, 0);
        disclaimer.Controls.Add(noteLayout);
        root.Controls.Add(disclaimer, 0, 5);
        ShowScrollablePage(root, 835);
    }

    // Wrap a money chart in a reusable titled surface. The caller
    // supplies the amounts and their accent, allowing separate performer
    // and crew graphs to share presentation code without mixing their
    // financial units.
    private static Control FinanceChartCard(string heading, List<(string Name, decimal Amount)> amounts, Color accent)
    {
        var card = UiTheme.Surface(16);
        card.Dock = DockStyle.Fill;
        card.Margin = new Padding(0, 0, 10, 0);
        var layout = Table(2, 1);
        layout.BackColor = Color.White;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Heading(heading, 11.4f), 0, 0);
        layout.Controls.Add(new MoneyBarChart(amounts, accent), 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    // Present a read-only list of named amounts, keeping values numeric
    // for consistent formatting and alignment. The detail grid
    // complements the chart by showing the underlying estimates rather
    // than only relative bar lengths.
    private static Control CostBreakdown(string caption, List<(string Name, decimal Amount)> items)
    {
        var outer = UiTheme.Surface(17);
        outer.Margin = new Padding(0, 0, 10, 0); outer.Dock = DockStyle.Fill;
        var layout = Table(2, 1);
        layout.BackColor = Color.White;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(Heading(caption, 12), 0, 0);
        // Configure an explicitly bound table for displaying rows rather
        // than directly editing domain objects. Edits are performed through
        // the appropriate validated dialog.
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false,
            AutoGenerateColumns = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BorderStyle = BorderStyle.None, BackgroundColor = Color.White,
            EnableHeadersVisualStyles = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            ColumnHeadersHeight = 36, RowTemplate = { Height = 33 },
            Font = UiTheme.Font(9.3f)
        };
        UiTheme.StyleDataGrid(grid, compact: true);
        grid.TabStop = false;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ContactName", DataPropertyName = "Name", HeaderText = "PERSON", FillWeight = 66 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Amount", DataPropertyName = "Amount", HeaderText = "AMOUNT", FillWeight = 34 });
        // Apply the finance-specific cell style after the named amount
        // column has been created. Its numeric format and alignment help
        // operators compare values consistently.
        UiTheme.StyleMoneyColumn(grid, "Amount");
        grid.DataSource = items.Select(x => new CostRow { Name = x.Name, Amount = x.Amount }).ToList();
        grid.ClearSelection();
        grid.CurrentCell = null; // No automatic Windows-blue focus on the first finance row.
        layout.Controls.Add(grid, 0, 1);
        outer.Controls.Add(layout);
        return outer;
    }

    // Use a small view model containing a name and a decimal amount for
    // finance rows. Keeping the value numeric allows the grid's two-
    // decimal formatting to work directly.
    private sealed class CostRow
    {
        public string Name { get; set; } = "";
        public decimal Amount { get; set; }
    }

    // The Guide previously used fixed-height TableLayoutPanel rows. With Windows
    // text scaling those rows clipped the last line (for example, Finance).
    // Use a read-only, word-wrapped, vertically scrolling document instead.
    // RichTextBox lays out the complete paragraphs based on its actual width.
    // Display application features, keyboard shortcuts, setup and
    // security guidance within a read-only rich text view. Use reusable
    // local formatting helpers so the help content follows the same
    // visual hierarchy as the other pages.
    private void RenderGuide()
    {
        var card = UiTheme.Surface(23);
        card.Dock = DockStyle.Fill;
        // Use a read-only formatted document for the built-in guide. The
        // operator can consult instructions without accidentally changing
        // the help content.
        var guide = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = Color.White,
            ForeColor = UiTheme.Muted,
            Font = UiTheme.Font(10),
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false,
            HideSelection = true,
            TabStop = false,
            AccessibleName = "Festival Studio user guide",
            Margin = Padding.Empty
        };

        void Write(string value, float size = 10, bool bold = false, Color? color = null)
        {
            guide.SelectionStart = guide.TextLength;
            guide.SelectionLength = 0;
            guide.SelectionFont = UiTheme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular);
            guide.SelectionColor = color ?? UiTheme.Muted;
            guide.AppendText(value);
        }

        void Line(string value = "") => Write(value + Environment.NewLine);

        void Section(string title)
        {
            Line();
            Write(title + Environment.NewLine, 13, true, UiTheme.Ink);
            Line();
        }

        void Feature(string name, string description)
        {
            Write(name + "  —  ", 10, true, UiTheme.Ink);
            Line(description);
        }

        Write("FESTIVAL STUDIO  |  USER GUIDE" + Environment.NewLine, 17, true, UiTheme.Ink);
        Write("Everything you need to manage your festival operations." + Environment.NewLine,
            10, false, UiTheme.Muted);
        Section("Application features");
        Feature("Overview", "Live people counts, team distribution chart and upcoming work.");
        Feature("People", "Search, filter and sort contacts; add, edit and delete people. Only People displays the + New person button.");
        Feature("Tasks & schedule", "Plan work, assign owners and track deadlines.");
        Feature("Finance", "View live performer fees and weekly crew pay, and export formatted Excel reports.");
        Feature("Activity log", "Review changes recorded through this desktop application.");
        Feature("Briefing", "Review overdue tasks, unassigned work and operational priorities.");
        Feature("Guide", "Keyboard shortcuts, setup instructions and security notes.");

        Section("Keyboard shortcuts");
        Feature("Ctrl + N", "Create a new person from the People page");
        Feature("Ctrl + F", "Focus search on the People page");
        Feature("Ctrl + E", "Export filtered contacts on the People page");
        Feature("Ctrl + T", "Create a task on the Tasks page");
        Feature("Ctrl + B", "Open Operations Briefing");
        Feature("F5", "Refresh information from the database");
        Feature("Delete", "Delete the selected record on the People page");

        Section("Architecture & security");
        Line("Windows Forms → FestivalService → IPersonRepository → MySQL.");
        Line("The domain models, input validation and repository transactions are preserved.");
        Line("To enable tasks and the audit log, run the optional SQL migration in " +
            "Database/001_operations_extensions.sql.");
        Line("Keep appsettings.json private because it contains your database credentials.");
        Line("If you submit this application for assessment, review and disclose AI-assisted " +
            "work according to the applicable requirements.");

        card.Controls.Add(guide);
        _pageHost.Controls.Add(card);
        // Open at the top, rather than at the end of the appended content.
        guide.SelectionStart = 0;
        guide.SelectionLength = 0;
        guide.ScrollToCaret();
    }

    // Open the role-aware editor in creation mode and wait for a
    // successful save. Only after the dialog confirms persistence should
    // the parent record activity, attempt an audit entry and reload data
    // for the current view.
    private void AddPerson()
    {
        // Pass the shared service to a new editor, which owns validation and
        // persistence. Dispose the dialog after the modal interaction to
        // release its controls.
        using var dialog = new PersonEditorDialog(_service);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LogActivity($"Created person #{dialog.SavedPersonId}");
        RecordAudit("Person", dialog.SavedPersonId, "Create", "Created contact");
        RefreshData();
        SetStatus($"Created person #{dialog.SavedPersonId} successfully.");
    }

    // Require an existing selection and pass its original model to the
    // editor. Successful edits preserve the identity, record the action
    // and refresh the page; closing or cancelling the dialog must not
    // produce a success message.
    private void EditSelected()
    {
        var selected = Selected();
        if (selected is null)
        {
            MessageBox.Show(this, "Select a person in the list first.", "No selection",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // Open the editor with the selected domain object. It preloads the
        // existing values and preserves the role and person identifier
        // during the edit.
        using var dialog = new PersonEditorDialog(_service, selected);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LogActivity($"Updated person #{selected.PersonId}");
        RecordAudit("Person", selected.PersonId, "Update", "Updated contact");
        RefreshData();
        SetStatus($"Updated person #{selected.PersonId} successfully.");
    }

    // Ask for explicit confirmation with the selected person's name and
    // identifier before calling the service. Handle a row removed
    // elsewhere without claiming success, and refresh the view so its
    // list reflects the current database state.
    private void DeleteSelected()
    {
        var selected = Selected();
        if (selected is null)
        {
            MessageBox.Show(this, "Select a person in the list first.", "No selection",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // Require user confirmation before a potentially destructive or
        // sensitive operation. The subsequent action is skipped unless the
        // operator accepts the prompt.
        if (MessageBox.Show(this,
                $"Delete {selected.Name} (ID {selected.PersonId}) and associated role details?\n\nThis cannot be undone.",
                "Confirm delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        TryOperation(() =>
        {
            // Use the return value of the shared service to distinguish a
            // missing identity from a completed deletion. A stale directory
            // selection does not justify logging a successful operation.
            if (!_service.Delete(selected.PersonId))
            {
                MessageBox.Show(this, "Record no longer exists. Refreshing the list.",
                    "Record missing", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                LogActivity($"Deleted person #{selected.PersonId}");
                // Record the deletion only in the branch where the service confirms
                // it. This history entry refers to the former person ID without
                // requiring the contact to remain in storage.
                RecordAudit("Person", selected.PersonId, "Delete", "Deleted contact");
            }
            RefreshData();
        });
    }

    // Copy the selected contact's email only when a valid person is
    // selected. Route clipboard exceptions through the common error
    // handler and remind the operator that copied contact details are
    // confidential.
    private void CopyEmail()
    {
        var selected = Selected();
        if (selected is null) return;
        TryOperation(() =>
        {
            // Copy the email value from the resolved domain object, not from the
            // rendered cell text. The operator receives the original address
            // without display formatting.
            Clipboard.SetText(selected.Email);
            SetStatus($"Copied email for person #{selected.PersonId}. Treat contact data confidentially.");
        });
    }

    // Export every matching contact rather than just the current page.
    // Require a personal-data confirmation, let the operator select the
    // output format, and report success only after the selected writer
    // completes the file operation.
    private void ExportFiltered()
    {
        // Selection is deliberately all filtered rows, not only the current page.
        if (_currentPage != Page.People) return;
        // Require user confirmation before a potentially destructive or
        // sensitive operation. The subsequent action is skipped unless the
        // operator accepts the prompt.
        if (MessageBox.Show(this,
                $"Export {_filtered.Count} filtered contact(s), including phone numbers and emails?\n" +
                "Store the exported file securely.", "Personal data export", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        // Use the shared file dialog and extension helpers for consistent
        // report naming. Do not proceed if the operator cancels the
        // destination selection.
        using var save = ExcelExportDialog("Export filtered contacts", "festival_people_filtered");
        if (save.ShowDialog(this) != DialogResult.OK) return;
        TryOperation(() =>
        {
            // Use the selected file filter to choose the workbook or CSV writer.
            // Both export paths receive the same filtered collection rather than
            // just the visible page.
            if (save.FilterIndex == 1)
            {
                ExcelReportWriter.Write(ExcelDestination(save), "Festival people directory",
                    $"{_filtered.Count} filtered records  •  Exported {DateTime.Now:yyyy-MM-dd HH:mm} (local)",
                    new[] { new ExcelColumn("Person ID", 13, ExcelColumnType.Number),
                        new ExcelColumn("Name", 30), new ExcelColumn("Telephone", 21),
                        new ExcelColumn("Email", 38), new ExcelColumn("Role", 18),
                        new ExcelColumn("Role details", 60, ExcelColumnType.WrappedText) },
                    _filtered.Select(person => new object?[] { person.PersonId, person.Name,
                        person.Telephone, person.Email, person.Role.ToString(), person.Detail }));
            }
            else
                CsvExporter.Export(CsvDestination(save), _filtered);
            LogActivity($"Exported {_filtered.Count} contacts to spreadsheet");
            SetStatus($"Exported {_filtered.Count} contacts to {Path.GetFileName(save.FileName)}");
            MessageBox.Show(this, "People report saved successfully. Store personal data securely.",
                "Export complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    // Reload people through the shared service and detect whether the
    // optional task tables exist before retrieving tasks. Update the
    // connection indicator and re-render the current page only after
    // retrieval succeeds, rather than showing fabricated database
    // values.
    private void RefreshData()
    {
        TryOperation(() =>
        {
            Cursor = Cursors.WaitCursor;
            // Read all current people through the shared service. Check the
            // optional schema before querying tasks, preventing missing
            // extension tables from blocking the core directory.
            _people = _service.GetAll();
            _extensionsReady = _operations.ExtensionsInstalled();
            _tasks = _extensionsReady ? _operations.GetTasks() : Array.Empty<FestivalTask>();
            _connectionIndicator.Text = "●  MYSQL CONNECTED";
            _connectionIndicator.ForeColor = Color.FromArgb(89, 223, 175);
            // Rebuild the selected page after successful data retrieval. Its
            // chart, metrics and directory rows are calculated from the newly
            // loaded state.
            Navigate(_currentPage);
            SetStatus($"MySQL connected  •  {_people.Count} people  •  {(_extensionsReady ? $"{_tasks.Count} tasks" : "optional tasks not enabled")}  •  Last sync: {DateTime.Now:HH:mm:ss}");
        });
    }

    // Keep a short session-local history of recent operations. Insert
    // new entries at the front and discard older entries beyond the
    // limit to keep the dashboard readable and avoid an unbounded list
    // during a long session.
    private void LogActivity(string what)
    {
        _sessionActivity.Insert(0, $"{DateTime.Now:HH:mm}    {what}");
        if (_sessionActivity.Count > 30) _sessionActivity.RemoveAt(_sessionActivity.Count - 1);
    }

    // Route keyboard commands to the same handlers as their
    // corresponding controls. Restrict context-specific shortcuts to
    // their intended pages and suppress the original keystroke when
    // handled to prevent duplicate UI effects.
    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.N && _currentPage == Page.People)
        { AddPerson(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.F && _currentPage == Page.People)
        { _searchBox?.Focus(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.E && _currentPage == Page.People)
        { ExportFiltered(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.T && _currentPage == Page.Tasks)
        { CreateTask(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.B)
        { Navigate(Page.Briefing); e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.F5) { RefreshData(); e.SuppressKeyPress = true; }
    }

    // Publish a short operation result in the persistent status bar.
    // This provides a consistent feedback mechanism for navigation,
    // persistence, export and clipboard operations without opening a
    // modal dialog for every successful action.
    private void SetStatus(string message) => _status.Text = message;

    // Centralise exception handling for desktop operations. Distinguish
    // business validation, database availability, invalid arguments and
    // file failures, and restore the default cursor even when a request
    // terminates with an error.
    private void TryOperation(Action operation)
    {
        try { operation(); }
        catch (FestivalValidationException ex) { ShowError(ex.Message, "Validation"); }
        // Treat shared-service persistence failures as database availability
        // problems. Update the indicator and display the service's error
        // rather than assuming the previous connection state still holds.
        catch (FestivalPersistenceException ex)
        {
            _connectionIndicator.Text = "●  MYSQL UNAVAILABLE";
            _connectionIndicator.ForeColor = Color.FromArgb(255, 155, 145);
            ShowError(ex.Message, "Database");
        }
        catch (MySqlException ex) { ShowError($"MySQL error {ex.Number}. Check the database migration, connection and permissions.", "Database"); }
        catch (ArgumentException ex) { ShowError(ex.Message, "Invalid input"); }
        catch (IOException ex) { ShowError(ex.Message, "File error"); }
        catch (UnauthorizedAccessException) { ShowError("You do not have permission to write that file.", "Permission"); }
        catch (Exception) { ShowError("Unexpected error. Check Visual Studio debugger details.", "Unexpected error"); }
        finally { Cursor = Cursors.Default; }
    }

    // Present the same error in both the status area and a modal message
    // box. The dialog is owned by the main window so feedback stays
    // associated with the operation the festival staff member attempted.
    private void ShowError(string message, string title)
    {
        SetStatus($"{title}: {message}");
        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
