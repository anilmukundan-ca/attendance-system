using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Masters › Employees screen.
///
/// Two modes per UX Spec §3.10 / §3.11:
///   LIST MODE  — grid of all employees, real-time search, active filter
///   EDIT MODE  — form fields to add or edit a single employee
///
/// Keyboard: Ins=Add New | Enter=Edit | F8=Deactivate | Space=Toggle Active Filter
///           Ctrl+S=Save (edit mode) | Esc=Back/Cancel
/// </summary>
public class EmployeesForm : BaseAppForm
{
    // ── Services ────────────────────────────────────────────────────────
    private readonly EmployeeService _svc;
    private readonly string _currentUser;

    // ── State ───────────────────────────────────────────────────────────
    private enum ScreenMode { List, AddNew, Edit }
    private ScreenMode _mode = ScreenMode.List;
    private bool? _activeFilter = true;   // true=Y, false=N, null=All
    private string _searchText = "";
    private List<Employee> _allEmployees = new();
    private Employee? _editingEmployee;   // null when adding new

    // ── List mode controls ───────────────────────────────────────────────
    private readonly TextBox _searchBox     = new();
    private readonly Label   _activeLabel   = new();
    private readonly DataGridView _grid     = new();
    private Panel _searchPanel              = new();

    // ── Edit mode controls ───────────────────────────────────────────────
    private readonly Panel   _editPanel     = new() { Visible = false };
    private readonly TextBox _txtEmpCode    = new();
    private readonly TextBox _txtName       = new();
    private readonly TextBox _txtDept       = new();
    private readonly TextBox _txtStartDate  = new();
    private readonly TextBox _txtEndDate    = new();
    private readonly TextBox _txtBioId      = new();
    private readonly CheckBox _chkActive    = new();

    // ── Deactivate confirmation state ────────────────────────────────────
    private bool _awaitingDeactivateConfirm = false;
    private bool _pendingActionIsDelete     = false;
    private int  _deactivateTargetId = 0;

    public EmployeesForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "MASTERS › EMPLOYEES")
    {
        _currentUser = currentUser;
        var repo  = new EmployeeRepository(factory);
        var audit = new AuditRepository(factory);
        _svc = new EmployeeService(repo, audit);

        Text = "Masters › Employees";
        BuildListLayout();
        BuildEditLayout();
        RegisterFKeys();
        LoadEmployees();
    }

    // ══════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════

    private void BuildListLayout()
    {
        // ── Search bar ─────────────────────────────────────────────────
        _searchPanel = new Panel
        {
            Dock   = DockStyle.Top,
            Height = 36,
            Padding = new Padding(8, 4, 8, 4),
            BackColor = NearWhite
        };
        var searchPanel = _searchPanel;

        var searchLbl = MakeLabel("Search:");
        searchLbl.Width = 56;
        searchLbl.Dock  = DockStyle.Left;

        _searchBox.Dock      = DockStyle.Left;
        _searchBox.Width     = 220;
        _searchBox.Font      = new Font("Consolas", 9f);
        _searchBox.BackColor = CreamInput;
        _searchBox.BorderStyle = BorderStyle.FixedSingle;
        _searchBox.TextChanged += (_, _) => { _searchText = _searchBox.Text; RefreshGrid(); };

        var activeLbl = MakeLabel("Show Active:");
        activeLbl.Width = 80;
        activeLbl.Dock  = DockStyle.Left;
        activeLbl.Padding = new Padding(16, 0, 0, 0);

        _activeLabel.Text      = "[Y]";
        _activeLabel.Width     = 48;
        _activeLabel.Dock      = DockStyle.Left;
        _activeLabel.Font      = new Font("Consolas", 9f, FontStyle.Bold);
        _activeLabel.ForeColor = MidBlue;
        _activeLabel.TextAlign = ContentAlignment.MiddleLeft;

        var spaceLbl = MakeLabel("Space = toggle");
        spaceLbl.ForeColor = Color.Gray;
        spaceLbl.Dock      = DockStyle.Left;
        spaceLbl.Width     = 110;

        searchPanel.Controls.AddRange(new Control[]
            { spaceLbl, _activeLabel, activeLbl, _searchBox, searchLbl });

        ContentPanel.Controls.Add(searchPanel);

        // ── Grid ───────────────────────────────────────────────────────
        _grid.Dock               = DockStyle.Fill;
        _grid.ReadOnly           = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect        = false;
        _grid.SelectionMode      = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible  = false;
        _grid.Font               = new Font("Consolas", 9f);
        _grid.BackgroundColor    = NearWhite;
        _grid.BorderStyle        = BorderStyle.None;
        _grid.CellBorderStyle    = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.GridColor          = Color.LightSteelBlue;
        _grid.ColumnHeadersHeight = 28;

        // Header style
        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(4, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;

        // Selected row = gold
        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

        AddColumns();
        _grid.CellFormatting    += Grid_CellFormatting;
        _grid.KeyDown           += Grid_KeyDown;
        _grid.DoubleClick       += (_, _) => EnterEditMode();

        ContentPanel.Controls.Add(_grid);
    }

    private void AddColumns()
    {
        void Col(string name, string header, int width, bool fill = false)
        {
            var c = new DataGridViewTextBoxColumn
            {
                Name           = name,
                HeaderText     = header,
                MinimumWidth   = width,
                AutoSizeMode   = fill
                    ? DataGridViewAutoSizeColumnMode.Fill
                    : DataGridViewAutoSizeColumnMode.None,
                Width          = width,
                DefaultCellStyle = { Padding = new Padding(4, 0, 0, 0) }
            };
            _grid.Columns.Add(c);
        }

        Col("EmpCode",    "Emp Code",    80);
        Col("FullName",   "Name",        200, fill: true);
        Col("Department", "Department",  120);
        Col("StartDate",  "Start Date",  100);
        Col("EndDate",    "End Date",    100);
        Col("Active",     "Active",       60);
        Col("BioId",      "Biometric ID", 100);

        // Hidden ID column
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", Visible = false });
    }

    private void BuildEditLayout()
    {
        _editPanel.Dock      = DockStyle.Fill;
        _editPanel.BackColor = NearWhite;
        _editPanel.Visible   = false;

        // Outer table: centres the form horizontally
        var outer = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            ColumnCount = 3,
            RowCount    = 1,
            BackColor   = NearWhite
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70f));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));

        // Form table with labels + inputs
        var form = new TableLayoutPanel
        {
            Dock        = DockStyle.Top,
            ColumnCount = 2,
            RowCount    = 8,
            BackColor   = NearWhite,
            Padding     = new Padding(0, 20, 0, 0),
            AutoSize    = true
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160f));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 8; i++)
            form.RowStyles.Add(new RowStyle(SizeType.Absolute, 36f));

        void AddRow(int row, string labelText, Control ctrl, string placeholder = "")
        {
            var lbl = new Label
            {
                Text      = labelText,
                Font      = new Font("Arial", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(74, 85, 104),
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Padding   = new Padding(0, 0, 8, 0)
            };
            form.Controls.Add(lbl, 0, row);

            if (ctrl is TextBox tb)
            {
                tb.Font        = new Font("Consolas", 9f);
                tb.BackColor   = CreamInput;
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.Dock        = DockStyle.Fill;
                tb.Margin      = new Padding(0, 4, 0, 4);
                if (!string.IsNullOrEmpty(placeholder))
                    SetPlaceholder(tb, placeholder);
            }
            else if (ctrl is CheckBox cb)
            {
                cb.Font      = new Font("Consolas", 9f);
                cb.ForeColor = MidBlue;
                cb.Dock      = DockStyle.Fill;
                cb.Margin    = new Padding(0, 6, 0, 0);
            }
            form.Controls.Add(ctrl, 1, row);
        }

        AddRow(0, "Emp Code :",     _txtEmpCode,   "e.g. E001");
        AddRow(1, "Name :",         _txtName,      "Full name of employee");
        AddRow(2, "Department :",   _txtDept,      "Optional");
        AddRow(3, "Start Date :",   _txtStartDate, "DD-MM-YYYY"); // BUG 1 FIX
        AddRow(4, "End Date :",     _txtEndDate,   "DD-MM-YYYY or leave blank"); // BUG 1 FIX
        AddRow(5, "Active :",       _chkActive);
        AddRow(6, "Biometric ID :", _txtBioId,     "Optional - Phase 2");

        // Checkbox defaults
        _chkActive.Text    = "Yes";
        _chkActive.Checked = true;

        // Hint row
        var hint = new Label
        {
            Text      = "Tab = Next Field   Shift+Tab = Prev   Ctrl+S = Save   Esc = Cancel",
            Font      = new Font("Arial", 8f),
            ForeColor = Color.Gray,
            Dock      = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        form.Controls.Add(new Label(), 0, 7); // empty label col
        form.Controls.Add(hint, 1, 7);

        // Validation hooks
        _txtEmpCode.Leave   += ValidateEmpCodeOnLeave;
        _txtStartDate.Leave += ValidateDateField;
        _txtEndDate.Leave   += ValidateDateField;

        outer.Controls.Add(new Panel { BackColor = NearWhite }, 0, 0);
        outer.Controls.Add(form, 1, 0);
        outer.Controls.Add(new Panel { BackColor = NearWhite }, 2, 0);

        _editPanel.Controls.Add(outer);
        // Note: _editPanel is NOT added to ContentPanel here.
        // ShowMode() adds/removes it dynamically so DockStyle.Fill works correctly.
    }

    private void RegisterFKeys()
    {
        // List mode keys (shown first = appear at bottom of sidebar)
        AddFKey("Esc",    "Back to Masters",      onClick: Close);
        AddFKey("Space",  "Toggle Active Filter",  onClick: CycleActiveFilter);
        AddFKey("F8",     "Delete / Deactivate",  onClick: StartDeactivate);
        AddFKey("Enter",  "Edit Selected",         onClick: EnterEditMode);
        AddFKey("Insert", "Add New Employee",      onClick: EnterAddNewMode);
        AddFKey("F6",     "Batch Import",          onClick: OpenBatchImport);
        AddFKey("Ctrl+S", "Save (edit mode)",      onClick: SaveEmployee);
    }

    // ══════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════

    private void LoadEmployees()
    {
        _allEmployees = _svc.GetAll(null).ToList(); // Load all, filter in grid
        RefreshGrid();
    }

    private void RefreshGrid()
    {
        _grid.Rows.Clear();

        var filtered = _allEmployees
            .Where(e =>
            {
                // Active filter
                if (_activeFilter == true  && !e.IsActive) return false;
                if (_activeFilter == false &&  e.IsActive) return false;

                // Search filter (Emp Code prefix OR Name substring)
                if (!string.IsNullOrWhiteSpace(_searchText))
                {
                    var q = _searchText.ToLowerInvariant();
                    return e.EmpCode.ToLowerInvariant().StartsWith(q)
                        || e.FullName.ToLowerInvariant().Contains(q);
                }
                return true;
            })
            .ToList();

        foreach (var emp in filtered)
        {
            _grid.Rows.Add(
                emp.EmpCode,
                emp.FullName,
                emp.Department,
                emp.EmploymentStartDate.ToString("dd-MM-yyyy"),
                emp.EmploymentEndDate?.ToString("dd-MM-yyyy") ?? "---",
                emp.IsActive ? "Y" : "N",
                emp.BiometricId ?? "---",
                emp.Id
            );
        }

        var activeCount   = _allEmployees.Count(e => e.IsActive);
        var inactiveCount = _allEmployees.Count(e => !e.IsActive);
        SetStatus($"{filtered.Count} employee(s) shown ({activeCount} active, {inactiveCount} inactive) | Ins = Add New | Enter = Edit");
        UpdateActiveLabel();
    }

    private void UpdateActiveLabel()
    {
        _activeLabel.Text = _activeFilter switch
        {
            true  => "[Y]",
            false => "[N]",
            null  => "[All]"
        };
    }

    // ══════════════════════════════════════════════════════════════════
    // CELL FORMATTING — inactive rows in grey
    // ══════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) return;
        var row = _grid.Rows[e.RowIndex];
        var isActive = row.Cells["Active"].Value?.ToString() == "Y";

        if (!isActive && !row.Selected)
        {
            e.CellStyle.ForeColor  = Color.FromArgb(113, 128, 150); // #718096
            e.CellStyle.BackColor  = NearWhite;
        }
        else if (e.RowIndex % 2 == 1 && !row.Selected)
        {
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240); // #D6E4F0 alt row tint
        }
    }

    // ══════════════════════════════════════════════════════════════════
    // KEYBOARD HANDLING
    // ══════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_mode == ScreenMode.List)
            return ProcessListKeys(keyData) || base.ProcessCmdKey(ref msg, keyData);

        if (_mode is ScreenMode.AddNew or ScreenMode.Edit)
            return ProcessEditKeys(keyData) || base.ProcessCmdKey(ref msg, keyData);

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool ProcessListKeys(Keys key)
    {
        // Cancel deactivate confirmation on any key other than Enter/Esc
        if (_awaitingDeactivateConfirm && key != Keys.Enter && key != Keys.Escape)
            CancelDeactivateConfirm();

        switch (key)
        {
            case Keys.Insert:
                EnterAddNewMode();
                return true;

            case Keys.Enter:
                if (_awaitingDeactivateConfirm) { ConfirmDeactivate(); return true; }
                EnterEditMode();
                return true;

            case Keys.Escape:
                if (_awaitingDeactivateConfirm) { CancelDeactivateConfirm(); return true; }
                Close();
                return true;

            case Keys.F8:
                StartDeactivate();
                return true;

            case Keys.Space when _searchBox.Focused == false:
                CycleActiveFilter();
                return true;

            case Keys.Control | Keys.F:
                _searchBox.Focus();
                return true;

            default:
                return false;
        }
    }

    private bool ProcessEditKeys(Keys key)
    {
        switch (key)
        {
            case Keys.Control | Keys.S:
                SaveEmployee();
                return true;

            case Keys.Escape:
                ExitEditMode();
                return true;

            default:
                return false;
        }
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        // Arrow keys handled natively by DataGridView
        if (e.KeyCode == Keys.Insert)    { EnterAddNewMode(); e.Handled = true; }
                if (e.KeyCode == Keys.F6)       { OpenBatchImport();  e.Handled = true; }
        if (e.KeyCode == Keys.Return)    { EnterEditMode();   e.Handled = true; }
        if (e.KeyCode == Keys.F8)        { StartDeactivate(); e.Handled = true; }
    }

    // ══════════════════════════════════════════════════════════════════
    // ACTIVE FILTER TOGGLE
    // ══════════════════════════════════════════════════════════════════

    private void CycleActiveFilter()
    {
        _activeFilter = _activeFilter switch
        {
            true  => false,
            false => null,
            null  => true
        };
        RefreshGrid();
    }

    // ══════════════════════════════════════════════════════════════════
    // MODE SWITCHING
    // ══════════════════════════════════════════════════════════════════

    private void ShowMode(ScreenMode mode)
    {
        _mode = mode;
        var isEdit = mode is ScreenMode.AddNew or ScreenMode.Edit;

        // Completely clear and re-add to ContentPanel so Fill works correctly
        ContentPanel.Controls.Clear();
        if (isEdit)
        {
            ContentPanel.Controls.Add(_editPanel);
            _editPanel.Visible = true;
            _editPanel.Dock    = DockStyle.Fill;
        }
        else
        {
            // Re-add search panel on top, grid fills rest
            ContentPanel.Controls.Add(_grid);
            ContentPanel.Controls.Add(_searchPanel);
            _grid.Visible        = true;
            _searchPanel.Visible = true;
        }

        ScreenPathLabel.Text = mode switch
        {
            ScreenMode.AddNew => "MASTERS › EMPLOYEES › ADD NEW EMPLOYEE",
            ScreenMode.Edit   => "MASTERS › EMPLOYEES › EDIT EMPLOYEE",
            _                 => "MASTERS › EMPLOYEES"
        };
    }

    private void OpenBatchImport()
    {
        using var f = new EmployeeBatchImportForm(DbFactory, _currentUser);
        f.ShowDialog(this);
        LoadEmployees(); // refresh list after import
    }

    private void EnterAddNewMode()
    {
        _editingEmployee = null;
        ClearEditForm();
        _txtEmpCode.ReadOnly = false;
        ShowMode(ScreenMode.AddNew);
        SetStatus("New employee — fill all required fields then Ctrl+S to save");
        _txtEmpCode.Focus();
    }

    private void EnterEditMode()
    {
        var id = GetSelectedId();
        if (id == null) return;

        var emp = _svc.GetById(id.Value);
        if (emp == null) return;

        _editingEmployee = emp;
        PopulateEditForm(emp);

        // Emp Code is read-only if attendance records exist
        _txtEmpCode.ReadOnly = _svc.HasAttendanceRecords(emp.Id);
        _txtEmpCode.BackColor = _txtEmpCode.ReadOnly
            ? Color.FromArgb(214, 228, 240)   // #D6E4F0 read-only
            : CreamInput;

        ShowMode(ScreenMode.Edit);
        SetStatus($"Editing {emp.EmpCode} — {emp.FullName} | Ctrl+S to save | Esc to cancel");
        _txtName.Focus();
    }

    private void ExitEditMode()
    {
        _editingEmployee = null;
        LoadEmployees();
        ShowMode(ScreenMode.List);
        SetStatus("Ready");
    }

    // ══════════════════════════════════════════════════════════════════
    // SAVE
    // ══════════════════════════════════════════════════════════════════

    private void SaveEmployee()
    {
        if (!TryBuildEmployeeFromForm(out var emp, out var err))
        {
            SetStatus(err, StatusType.Error);
            return;
        }

        if (_mode == ScreenMode.AddNew)
        {
            var (ok, error, _) = _svc.Add(emp!, _currentUser);
            if (!ok) { SetStatus(error, StatusType.Error); return; }
            SetStatus($"Saved: {emp!.EmpCode} — {emp.FullName} added.", StatusType.Success);
        }
        else
        {
            emp!.Id = _editingEmployee!.Id;
            var (ok, error) = _svc.Update(emp, _editingEmployee!, _currentUser);
            if (!ok) { SetStatus(error, StatusType.Error); return; }
            SetStatus($"Saved: {emp.EmpCode} — {emp.FullName} updated.", StatusType.Success);
        }

        ExitEditMode();
    }

    private bool TryBuildEmployeeFromForm(out Employee? emp, out string error)
    {
        emp   = null;
        error = "";

        // Parse start date
        if (!DateOnly.TryParseExact(_txtStartDate.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var startDate))
        {
            error = "Start Date must be in DD-MM-YYYY format."; // BUG 1 FIX
            MarkError(_txtStartDate);
            return false;
        }

        // Parse optional end date
        DateOnly? endDate = null;
        if (!string.IsNullOrWhiteSpace(_txtEndDate.Text))
        {
            if (!DateOnly.TryParseExact(_txtEndDate.Text.Trim(), "dd-MM-yyyy",
                null, System.Globalization.DateTimeStyles.None, out var ed))
            {
                error = "End Date must be in DD-MM-YYYY format (or leave blank)."; // BUG 1 FIX
                MarkError(_txtEndDate);
                return false;
            }
            endDate = ed;
        }

        emp = new Employee
        {
            EmpCode             = _txtEmpCode.Text.Trim().ToUpperInvariant(),
            FullName            = _txtName.Text.Trim(),
            Department          = _txtDept.Text.Trim(),
            EmploymentStartDate = startDate,
            EmploymentEndDate   = endDate,
            BiometricId         = string.IsNullOrWhiteSpace(_txtBioId.Text) ? null : _txtBioId.Text.Trim(),
            IsActive            = _chkActive.Checked
        };
        return true;
    }

    // ══════════════════════════════════════════════════════════════════
    // DEACTIVATE
    // ══════════════════════════════════════════════════════════════════

    private void StartDeactivate()
    {
        var id = GetSelectedId();
        if (id == null) return;

        var emp = _svc.GetById(id.Value);
        if (emp == null) return;

        // If no attendance records → offer permanent delete
        if (!_svc.HasAttendanceRecords(id.Value))
        {
            _deactivateTargetId        = id.Value;
            _awaitingDeactivateConfirm = true;
            _pendingActionIsDelete     = true;
            SetStatus($"DELETE {emp.EmpCode} {emp.FullName}? No attendance records — will be permanently removed. Enter to confirm, Esc to cancel.",
                StatusType.Warning);
            return;
        }

        // Has attendance records → deactivate only
        if (!emp.IsActive)
        {
            SetStatus($"{emp.EmpCode} is already inactive.", StatusType.Warning);
            return;
        }

        _deactivateTargetId          = id.Value;
        _awaitingDeactivateConfirm   = true;
        _pendingActionIsDelete       = false;
        SetStatus($"Deactivate {emp.EmpCode} {emp.FullName}? Press Enter to confirm, Esc to cancel.",
            StatusType.Warning);
    }

    private void ConfirmDeactivate()
    {
        _awaitingDeactivateConfirm = false;
        var emp = _svc.GetById(_deactivateTargetId);
        if (emp == null) return;

        // Permanent delete path
        if (_pendingActionIsDelete)
        {
            var (delOk, delErr) = _svc.Delete(_deactivateTargetId, _currentUser);
            if (!delOk) { SetStatus(delErr, StatusType.Error); return; }
            SetStatus($"{emp.EmpCode} {emp.FullName} permanently deleted.", StatusType.Success);
            LoadEmployees();
            return;
        }

        // Deactivate path — ask for end date
        var endDateStr = Microsoft.VisualBasic.Interaction.InputBox(
            "Enter last working day (DD-MM-YYYY), or leave blank to skip:",
            "End Date");

        DateOnly? endDate = null;
        if (!string.IsNullOrWhiteSpace(endDateStr))
        {
            if (!DateOnly.TryParseExact(endDateStr, "dd-MM-yyyy",
                null, System.Globalization.DateTimeStyles.None, out var ed))
            {
                SetStatus("Invalid date format — deactivation cancelled.", StatusType.Error);
                return;
            }
            endDate = ed;
        }

        var (ok, error) = _svc.Deactivate(_deactivateTargetId, endDate, _currentUser);
        if (!ok) { SetStatus(error, StatusType.Error); return; }

        SetStatus($"{emp.EmpCode} {emp.FullName} deactivated. Active set to N.", StatusType.Success);
        LoadEmployees();
    }

    private void CancelDeactivateConfirm()
    {
        _awaitingDeactivateConfirm = false;
        _pendingActionIsDelete     = false;
        _deactivateTargetId        = 0;
        SetStatus("Cancelled.");
    }

    // ══════════════════════════════════════════════════════════════════
    // VALIDATION EVENTS
    // ══════════════════════════════════════════════════════════════════

    private void ValidateEmpCodeOnLeave(object? sender, EventArgs e)
    {
        var code = _txtEmpCode.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code)) return;

        var excludeId = _editingEmployee?.Id;
        if (_svc.EmpCodeExists(code, excludeId))
        {
            SetStatus($"Error: Emp Code {code} already exists. Choose a different code.", StatusType.Error);
            MarkError(_txtEmpCode);
        }
        else
        {
            ClearError(_txtEmpCode);
            SetStatus("Ready");
        }
    }

    private void ValidateDateField(object? sender, EventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearError(tb); return; }

        if (!DateOnly.TryParseExact(tb.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out _))
        {
            SetStatus("Date must be in DD-MM-YYYY format.", StatusType.Error); // BUG 1 FIX
            MarkError(tb);
        }
        else
        {
            ClearError(tb);
        }
    }

    // ══════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════

    private int? GetSelectedId()
    {
        if (_grid.SelectedRows.Count == 0) return null;
        var val = _grid.SelectedRows[0].Cells["Id"].Value;
        return val switch
        {
            int  i => i,
            long l => (int)l,
            _      => null
        };
    }

    private void PopulateEditForm(Employee emp)
    {
        _txtEmpCode.Text   = emp.EmpCode;
        _txtName.Text      = emp.FullName;
        _txtDept.Text      = emp.Department;
        _txtStartDate.Text = emp.EmploymentStartDate.ToString("dd-MM-yyyy");
        _txtEndDate.Text   = emp.EmploymentEndDate?.ToString("dd-MM-yyyy") ?? "";
        _txtBioId.Text     = emp.BiometricId ?? "";
        _chkActive.Checked = emp.IsActive;
    }

    private void ClearEditForm()
    {
        _txtEmpCode.Text   = "";
        _txtName.Text      = "";
        _txtDept.Text      = "";
        _txtStartDate.Text = "";
        _txtEndDate.Text   = "";
        _txtBioId.Text     = "";
        _chkActive.Checked = true;
        foreach (var tb in new[] { _txtEmpCode, _txtName, _txtStartDate, _txtEndDate })
            ClearError(tb);
    }

    private static Label MakeLabel(string text) => new()
    {
        Text      = text,
        Font      = new Font("Arial", 9f, FontStyle.Bold),
        ForeColor = Color.FromArgb(74, 85, 104), // #4A5568
        AutoSize  = false,
        Height    = 28,
        TextAlign = ContentAlignment.MiddleRight
    };

    private static void MarkError(TextBox tb)
    {
        tb.BackColor = Color.FromArgb(255, 228, 225); // #FFE4E1 light pink
    }

    private static void ClearError(TextBox tb)
    {
        tb.BackColor = ColorTranslator.FromHtml("#FFFACD");
    }

    /// <summary>Attach grey placeholder text to a TextBox (clears on focus).</summary>
    private static void SetPlaceholder(TextBox tb, string placeholder)
    {
        tb.ForeColor = Color.Gray;
        tb.Text      = placeholder;

        tb.GotFocus += (_, _) =>
        {
            if (tb.Text == placeholder) { tb.Text = ""; tb.ForeColor = Color.Black; }
        };
        tb.LostFocus += (_, _) =>
        {
            if (string.IsNullOrEmpty(tb.Text)) { tb.Text = placeholder; tb.ForeColor = Color.Gray; }
        };
    }
}
