using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Masters › User Management [ADMIN ONLY]
///
/// Per UX Spec §3.13 and Blueprint §4.4:
///
/// LIST MODE (default):
///   Grid: Username | Display Name | Role | Active | Created
///   Ins        = Add new user (→ Edit Mode)
///   Enter      = Edit selected user (→ Edit Mode)
///   F8         = Deactivate selected user (two-step inline confirm)
///   Ctrl+F     = Focus search field (real-time filter)
///   Esc        = Back to Masters
///
/// EDIT MODE (Add New or Edit existing):
///   Fields: Username (read-only on edit), Display Name, Role, Active
///   Role cycling: Space / ← → arrows: ADMIN → HR → VIEWER → ADMIN
///   Ctrl+S  = Save user
///   Esc     = Cancel, return to list
///
/// Last-admin guard: cannot deactivate sole active ADMIN.
/// No passwords. Role is the sole access control.
/// Username is read-only when editing an existing user.
/// </summary>
public class UserManagementForm : BaseAppForm
{
    // ── Services ──────────────────────────────────────────────────────────
    private readonly UserManagementService _svc;
    private readonly string _currentUser;

    // ── Modes ─────────────────────────────────────────────────────────────
    private enum ScreenMode { List, EditNew, EditExisting }
    private ScreenMode _mode = ScreenMode.List;
    private AppUserRow? _editTarget;     // row being edited
    private bool _awaitingDeactivateConfirm = false;

    // ── List-mode controls ────────────────────────────────────────────────
    private readonly Panel        _listPanel  = new() { Dock = DockStyle.Fill };
    private readonly TextBox      _searchBox  = new();
    private readonly DataGridView _grid       = new();
    private List<AppUserRow>      _allRows    = new();

    // Grid column indices
    private const int ColUsername    = 0;
    private const int ColDisplayName = 1;
    private const int ColRole        = 2;
    private const int ColActive      = 3;
    private const int ColCreated     = 4;

    // ── Edit-mode controls ────────────────────────────────────────────────
    private readonly Panel    _editPanel       = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Label    _editTitle       = new();
    private readonly TextBox  _txtUsername     = new();
    private readonly TextBox  _txtDisplayName  = new();
    private readonly Label    _roleDisplay     = new();   // inline role selector
    private readonly CheckBox _chkActive       = new();
    private readonly Label    _noPasswordNote  = new();

    // Role cycling
    private static readonly string[] Roles = { "ADMIN", "HR", "VIEWER" };
    private int _roleIndex = 1; // default HR
    private string CurrentRole => Roles[_roleIndex];

    // ── Role colours ──────────────────────────────────────────────────────
    private static readonly Dictionary<string, Color> RoleColours = new()
    {
        { "ADMIN",  Color.FromArgb(139, 0, 0)     },   // dark red
        { "HR",     Color.FromArgb(27, 58, 107)    },   // navy
        { "VIEWER", Color.FromArgb(74, 85, 104)    },   // slate
    };

    // ══════════════════════════════════════════════════════════════════════
    // CONSTRUCTOR
    // ══════════════════════════════════════════════════════════════════════

    public UserManagementForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "MASTERS › USER MANAGEMENT [ADMIN ONLY]")
    {
        _currentUser = currentUser;
        var repo  = new UserRepository(factory);
        var audit = new AuditRepository(factory);
        _svc      = new UserManagementService(repo, audit);

        Text = "User Management [Admin Only]";

        BuildListPanel();
        BuildEditPanel();

        ContentPanel.Controls.Add(_editPanel);
        ContentPanel.Controls.Add(_listPanel);

        // Register all F-keys used across both modes
        AddFKey("Insert", "Add New User",   onClick: () => OpenEditMode(true));
        AddFKey("Enter",  "Edit Selected", onClick: () => OpenEditMode(false));
        AddFKey("F8",     "Deactivate",    onClick: InitiateDeactivate);
        AddFKey("Ctrl+S", "Save User",     onClick: SaveUser);
        AddFKey("Space",  "Cycle Role",    onClick: () => CycleRole(1));
        AddFKey("Esc",    "Back / Cancel", onClick: Close);

        LoadGrid();
        ShowList();
    }

    // ══════════════════════════════════════════════════════════════════════
    // LIST PANEL LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildListPanel()
    {
        _listPanel.Padding = new Padding(0, 8, 0, 0);

        // Search bar
        var searchRow = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(8, 4, 8, 4) };
        var searchLbl = new Label
        {
            Text = "Ctrl+F  Find:", Font = new Font("Arial", 8f, FontStyle.Bold),
            ForeColor = Color.FromArgb(74, 85, 104), AutoSize = true,
            Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(0, 0, 6, 0)
        };

        _searchBox.Font        = new Font("Consolas", 9f);
        _searchBox.Width       = 240;
        _searchBox.BackColor   = CreamInput;
        _searchBox.BorderStyle = BorderStyle.FixedSingle;
        _searchBox.PlaceholderText = "Type username or name…";
        _searchBox.TextChanged += (_, _) => FilterGrid(_searchBox.Text);
        _searchBox.Dock         = DockStyle.Left;

        searchRow.Controls.AddRange(new Control[] { _searchBox, searchLbl });
        _listPanel.Controls.Add(searchRow);

        // Grid
        BuildListGrid();
        _listPanel.Controls.Add(_grid);
    }

    private void BuildListGrid()
    {
        _grid.Dock                  = DockStyle.Fill;
        _grid.ReadOnly              = true;
        _grid.AllowUserToAddRows    = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect           = false;
        _grid.SelectionMode         = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible     = false;
        _grid.Font                  = new Font("Consolas", 9f);
        _grid.BackgroundColor       = NearWhite;
        _grid.BorderStyle           = BorderStyle.None;
        _grid.CellBorderStyle       = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.GridColor             = Color.LightSteelBlue;
        _grid.ColumnHeadersHeight   = 28;

        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(6, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;

        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.DefaultCellStyle.Padding            = new Padding(4, 2, 4, 2);

        void Col(string name, string hdr, int w, bool fill = false,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = hdr, Width = w,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = align }
            });
        }

        Col("Username",    "Username",     140);
        Col("DisplayName", "Display Name", 200, fill: true);
        Col("Role",        "Role",          90, align: DataGridViewContentAlignment.MiddleCenter);
        Col("Active",      "Active",        60, align: DataGridViewContentAlignment.MiddleCenter);
        Col("Created",     "Created",      100, align: DataGridViewContentAlignment.MiddleCenter);

        _grid.CellFormatting += Grid_CellFormatting;
        _grid.KeyDown        += Grid_KeyDown;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenEditMode(false); };
    }

    // ══════════════════════════════════════════════════════════════════════
    // EDIT PANEL LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildEditPanel()
    {
        _editPanel.Padding = new Padding(40, 20, 40, 20);

        // Title
        _editTitle.Dock      = DockStyle.Top;
        _editTitle.Height    = 32;
        _editTitle.Font      = new Font("Arial", 11f, FontStyle.Bold);
        _editTitle.ForeColor = NavyBlue;
        _editTitle.TextAlign = ContentAlignment.MiddleLeft;
        _editPanel.Controls.Add(_editTitle);

        // Spacer
        _editPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });

        // Form table
        var table = new TableLayoutPanel
        {
            Dock        = DockStyle.Top,
            AutoSize    = true,
            ColumnCount = 2,
            RowCount    = 5,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 460));

        // Row 0: Username
        table.Controls.Add(FieldLabel("Username :"), 0, 0);
        _txtUsername.Font        = new Font("Consolas", 10f);
        _txtUsername.BackColor   = CreamInput;
        _txtUsername.BorderStyle = BorderStyle.FixedSingle;
        _txtUsername.Width       = 200;
        _txtUsername.MaxLength   = 40;
        _txtUsername.PlaceholderText = "e.g. hr_user2";
        var unWrap = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };
        unWrap.Controls.Add(_txtUsername);
        unWrap.Controls.Add(new Label
        {
            Text = "  (letters, digits, underscores — cannot change after creation)",
            Font = new Font("Arial", 8f), ForeColor = Color.Gray, AutoSize = true,
            Height = 26, TextAlign = ContentAlignment.MiddleLeft
        });
        table.Controls.Add(unWrap, 1, 0);

        // Row 1: Display Name
        table.Controls.Add(FieldLabel("Display Name :"), 0, 1);
        _txtDisplayName.Font        = new Font("Consolas", 10f);
        _txtDisplayName.BackColor   = CreamInput;
        _txtDisplayName.BorderStyle = BorderStyle.FixedSingle;
        _txtDisplayName.Width       = 320;
        _txtDisplayName.MaxLength   = 100;
        _txtDisplayName.PlaceholderText = "Full name — appears in audit log";
        table.Controls.Add(FieldWrap(_txtDisplayName), 1, 1);

        // Row 2: Role
        table.Controls.Add(FieldLabel("Role :"), 0, 2);
        _roleDisplay.Font      = new Font("Consolas", 10f, FontStyle.Bold);
        _roleDisplay.AutoSize  = false;
        _roleDisplay.Width     = 320;
        _roleDisplay.Height    = 28;
        _roleDisplay.TextAlign = ContentAlignment.MiddleLeft;
        UpdateRoleDisplay();
        var roleHint = new Label
        {
            Text = "  (Space or ← → to cycle  ADMIN → HR → VIEWER)",
            Font = new Font("Arial", 8f), ForeColor = Color.Gray, AutoSize = true
        };
        var roleRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, Height = 32,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };
        roleRow.Controls.AddRange(new Control[] { _roleDisplay, roleHint });
        table.Controls.Add(roleRow, 1, 2);

        // Row 3: Active
        table.Controls.Add(FieldLabel("Active :"), 0, 3);
        _chkActive.Text      = "Y  (active)";
        _chkActive.Font      = new Font("Consolas", 10f);
        _chkActive.ForeColor = NavyBlue;
        _chkActive.AutoSize  = true;
        _chkActive.Checked   = true;
        _chkActive.CheckedChanged += (_, _) =>
            _chkActive.Text = _chkActive.Checked ? "Y  (active)" : "N  (deactivated)";
        var activeWrap = new Panel { Dock = DockStyle.Fill, Height = 32, Padding = new Padding(0, 6, 0, 0) };
        activeWrap.Controls.Add(_chkActive);
        table.Controls.Add(activeWrap, 1, 3);

        // Row 4: note
        _noPasswordNote.Text      = "⚠  No passwords — role is the sole access control. " +
                                    "Assign ADMIN and HR only to trusted personnel.";
        _noPasswordNote.Font      = new Font("Arial", 8f, FontStyle.Italic);
        _noPasswordNote.ForeColor = Color.FromArgb(133, 100, 4);
        _noPasswordNote.Dock      = DockStyle.Fill;
        _noPasswordNote.Height    = 28;
        _noPasswordNote.TextAlign = ContentAlignment.MiddleLeft;
        table.Controls.Add(_noPasswordNote, 1, 4);
        table.Controls.Add(new Label { Height = 28, Dock = DockStyle.Fill }, 0, 4);

        _editPanel.Controls.Add(table);
    }

    // ══════════════════════════════════════════════════════════════════════
    // MODE SWITCHING
    // ══════════════════════════════════════════════════════════════════════

    private void ShowList()
    {
        _mode      = ScreenMode.List;
        _editPanel.Visible = false;
        _listPanel.Visible = true;

        int total  = _allRows.Count;
        int active = _allRows.Count(r => r.IsActive);
        SetStatus($"{total} user(s) ({active} active, {total - active} inactive) | ADMIN role required for this screen.");
        _grid.Focus();
    }

    private void ShowEdit(bool isNew)
    {
        _mode             = isNew ? ScreenMode.EditNew : ScreenMode.EditExisting;
        _listPanel.Visible = false;
        _editPanel.Visible = true;

        if (isNew)
        {
            _editTitle.Text    = "ADD NEW USER";
            _txtUsername.Text  = "";
            _txtUsername.ReadOnly  = false;
            _txtUsername.BackColor = CreamInput;
            _txtDisplayName.Text   = "";
            _roleIndex             = 1; // default HR
            UpdateRoleDisplay();
            _chkActive.Checked = true;
        }
        else if (_editTarget != null)
        {
            _editTitle.Text        = $"EDIT: {_editTarget.Username}";
            _txtUsername.Text      = _editTarget.Username;
            _txtUsername.ReadOnly  = true;
            _txtUsername.BackColor = Color.FromArgb(214, 228, 240); // read-only blue
            _txtDisplayName.Text   = _editTarget.DisplayName;
            _roleIndex             = Array.IndexOf(Roles, _editTarget.Role);
            if (_roleIndex < 0) _roleIndex = 1;
            UpdateRoleDisplay();
            _chkActive.Checked     = _editTarget.IsActive;
        }

        SetStatus(isNew ? "Enter user details, then Ctrl+S to save."
                        : $"Editing {_editTarget?.Username}. Ctrl+S to save, Esc to cancel.");

        if (!_txtUsername.ReadOnly) _txtUsername.Focus();
        else _txtDisplayName.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════════

    private void LoadGrid()
    {
        _allRows = _svc.GetAll().ToList();
        FilterGrid(_searchBox.Text);
    }

    private void FilterGrid(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        var filtered = string.IsNullOrEmpty(q)
            ? _allRows
            : _allRows.Where(r =>
                r.Username.ToLowerInvariant().Contains(q) ||
                r.DisplayName.ToLowerInvariant().Contains(q)).ToList();

        _grid.Rows.Clear();
        foreach (var r in filtered)
        {
            var row = _grid.Rows[_grid.Rows.Add(
                r.Username, r.DisplayName, r.Role, r.ActiveLabel, r.CreatedAt)];
            row.Tag = r;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // CELL FORMATTING
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex].Tag as AppUserRow;
        if (row == null) return;

        bool sel = _grid.Rows[e.RowIndex].Selected;

        // Inactive rows: grey out
        if (!row.IsActive && !sel)
        {
            e.CellStyle.ForeColor  = Color.Gray;
            e.CellStyle.BackColor  = Color.FromArgb(240, 240, 240);
            e.FormattingApplied    = true;
            return;
        }

        // Alternating tint for active rows
        if (!sel && e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        // Role column colour + bold
        if (e.ColumnIndex == ColRole && !sel)
        {
            e.CellStyle.ForeColor = RoleColours.GetValueOrDefault(row.Role, MidBlue);
            e.CellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            e.FormattingApplied   = true;
        }

        // Active column
        if (e.ColumnIndex == ColActive && !sel)
        {
            e.CellStyle.ForeColor     = row.IsActive ? SuccessGreen : Color.Gray;
            e.CellStyle.Font          = new Font("Consolas", 9f, FontStyle.Bold);
            e.FormattingApplied       = true;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD — LIST MODE
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Return:
                OpenEditMode(false); e.Handled = true; break;
            case Keys.Insert:
                OpenEditMode(true);  e.Handled = true; break;
            case Keys.F8:
                InitiateDeactivate(); e.Handled = true; break;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // ── LIST MODE ──────────────────────────────────────────────────────
        if (_mode == ScreenMode.List)
        {
            if (_awaitingDeactivateConfirm)
            {
                if (keyData == Keys.Return)  { ConfirmDeactivate();  return true; }
                if (keyData == Keys.Escape)  { CancelDeactivate();   return true; }
                CancelDeactivate(); // any other key cancels
            }

            switch (keyData)
            {
                case Keys.Insert:               OpenEditMode(true);     return true;
                case Keys.Escape:               Close();                return true;
                case Keys.Control | Keys.F:     _searchBox.Focus();     return true;
                case Keys.F8:                   InitiateDeactivate();   return true;
            }
        }

        // ── EDIT MODE ──────────────────────────────────────────────────────
        if (_mode is ScreenMode.EditNew or ScreenMode.EditExisting)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.S:
                    SaveUser(); return true;

                case Keys.Escape:
                    ShowList(); LoadGrid(); return true;

                // Role cycling: Space (when role label is active or anywhere in edit)
                case Keys.Space when ActiveControl != _txtUsername
                                  && ActiveControl != _txtDisplayName:
                    CycleRole(+1); return true;

                case Keys.Right when ActiveControl == _roleDisplay:
                    CycleRole(+1); return true;

                case Keys.Left  when ActiveControl == _roleDisplay:
                    CycleRole(-1); return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ══════════════════════════════════════════════════════════════════════
    // LIST ACTIONS
    // ══════════════════════════════════════════════════════════════════════

    private void OpenEditMode(bool addNew)
    {
        if (!addNew)
        {
            if (_grid.SelectedRows.Count == 0) return;
            _editTarget = _grid.SelectedRows[0].Tag as AppUserRow;
            if (_editTarget == null) return;
        }
        else
        {
            _editTarget = null;
        }
        ShowEdit(addNew);
    }

    private void InitiateDeactivate()
    {
        if (_grid.SelectedRows.Count == 0) { SetStatus("Select a user to deactivate.", StatusType.Warning); return; }
        var row = _grid.SelectedRows[0].Tag as AppUserRow;
        if (row == null) return;

        if (!row.IsActive)
        {
            SetStatus($"User '{row.Username}' is already inactive.", StatusType.Warning);
            return;
        }

        _awaitingDeactivateConfirm = true;
        SetStatus($"Deactivate user '{row.Username}'? Press Enter to confirm, Esc to cancel.",
            StatusType.Warning);
    }

    private void ConfirmDeactivate()
    {
        _awaitingDeactivateConfirm = false;
        if (_grid.SelectedRows.Count == 0) return;
        var row = _grid.SelectedRows[0].Tag as AppUserRow;
        if (row == null) return;

        var (ok, error) = _svc.Deactivate(row.Username, _currentUser);
        if (!ok) { SetStatus(error, StatusType.Error); return; }

        SetStatus($"User '{row.Username}' deactivated. Active set to N.", StatusType.Success);
        LoadGrid();
    }

    private void CancelDeactivate()
    {
        _awaitingDeactivateConfirm = false;
        SetStatus("Deactivation cancelled.");
    }

    // ══════════════════════════════════════════════════════════════════════
    // EDIT ACTIONS
    // ══════════════════════════════════════════════════════════════════════

    private void SaveUser()
    {
        // Validate username
        var username = _txtUsername.Text.Trim();
        if (string.IsNullOrEmpty(username))
        {
            SetStatus("Username is required.", StatusType.Error);
            MarkErr(_txtUsername); _txtUsername.Focus();
            return;
        }
        ClearErr(_txtUsername);

        bool isNew = _mode == ScreenMode.EditNew;
        var user   = new AppUserRow
        {
            Username    = username,
            DisplayName = _txtDisplayName.Text.Trim(),
            Role        = CurrentRole,
            IsActive    = _chkActive.Checked
        };

        var (ok, error) = _svc.Save(user, isNew, _currentUser);
        if (!ok)
        {
            SetStatus(error, StatusType.Error);
            if (error.Contains("Username") || error.Contains("taken"))
                MarkErr(_txtUsername);
            return;
        }

        var verb = isNew ? "created" : "updated";
        SetStatus($"User {verb}: {username} | Role: {CurrentRole} | Active: {(user.IsActive ? "Y" : "N")}",
            StatusType.Success);

        LoadGrid();
        ShowList();

        // Re-select the row we just saved
        SelectGridRow(username);
    }

    // ══════════════════════════════════════════════════════════════════════
    // ROLE CYCLE
    // ══════════════════════════════════════════════════════════════════════

    private void CycleRole(int direction)
    {
        _roleIndex = (_roleIndex + direction + Roles.Length) % Roles.Length;
        UpdateRoleDisplay();
        SetStatus($"Role → {CurrentRole}");
    }

    private void UpdateRoleDisplay()
    {
        _roleDisplay.Text      = CurrentRole;
        _roleDisplay.ForeColor = RoleColours.GetValueOrDefault(CurrentRole, MidBlue);
    }

    // ══════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private void SelectGridRow(string username)
    {
        foreach (DataGridViewRow r in _grid.Rows)
        {
            if (r.Tag is AppUserRow u && u.Username == username)
            {
                _grid.ClearSelection();
                r.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = r.Index;
                return;
            }
        }
    }

    private static Label FieldLabel(string text) => new()
    {
        Text = text, Font = new Font("Arial", 9f, FontStyle.Bold),
        ForeColor = Color.FromArgb(74, 85, 104),
        AutoSize = false, Width = 150, Height = 32,
        TextAlign = ContentAlignment.MiddleRight,
        Padding = new Padding(0, 0, 12, 0)
    };

    private static Panel FieldWrap(Control ctrl, string? hint = null)
    {
        var p = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, Height = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(0, 4, 0, 0)
        };
        p.Controls.Add(ctrl);
        if (!string.IsNullOrEmpty(hint))
            p.Controls.Add(new Label
            {
                Text = "  " + hint, Font = new Font("Arial", 8f),
                ForeColor = Color.Gray, AutoSize = true,
                Height = 26, TextAlign = ContentAlignment.MiddleLeft
            });
        return p;
    }

    private static void MarkErr(Control c)  => c.BackColor = Color.FromArgb(255, 228, 225);
    private static void ClearErr(Control c) => c.BackColor = c is TextBox t && t.ReadOnly
        ? Color.FromArgb(214, 228, 240) : ColorTranslator.FromHtml("#FFFACD");
}
