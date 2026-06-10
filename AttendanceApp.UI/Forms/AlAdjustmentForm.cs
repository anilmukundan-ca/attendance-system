using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Transactions › Annual Leave Adjustment
///
/// Per UX Spec §3.4 and Blueprint §4.7:
///   - Entry form: Employee (type-ahead), Adj Date, Days (+/-), Reason (mandatory)
///   - Reference grid: existing adjustments for the selected employee, most recent first
///   - "Period" column: OPEN or LOCKED
///   - F5  = Post Adjustment
///   - F8  = Delete selected adjustment (two-step inline confirmation; locked period blocked)
///   - Esc = Back
///
/// Negative balance WARNING shown in status bar (amber) but posting is still allowed.
/// Reason field is mandatory — appears in audit log.
/// Adj Date must be in an open (non-locked) period.
/// </summary>
public class AlAdjustmentForm : BaseAppForm
{
    // ── Services ──────────────────────────────────────────────────────────
    private readonly AlBalanceService _svc;
    private readonly AttendanceRepository _attRepo;
    private readonly string _currentUser;

    // ── State ─────────────────────────────────────────────────────────────
    private List<Employee> _employees = new();
    private Employee? _selectedEmployee;
    private List<AlAdjustmentRow> _adjRows = new();
    private AlAdjustmentRow? _selectedAdj;
    private bool _awaitingDeleteConfirm = false;

    // ── Form controls ─────────────────────────────────────────────────────
    private readonly TextBox  _txtEmployee  = new();
    private readonly ListBox  _empDropdown  = new() { Visible = false };
    private readonly Label    _empResolved  = new();

    private readonly TextBox  _txtAdjDate   = new();
    private readonly TextBox  _txtDays      = new();
    private readonly TextBox  _txtReason    = new();

    // ── Adjustment history grid ────────────────────────────────────────────
    private readonly DataGridView _grid = new();
    private readonly Label   _gridTitle  = new();

    // Grid column indices
    private const int ColAdjDate   = 0;
    private const int ColPostedBy  = 1;
    private const int ColDays      = 2;
    private const int ColReason    = 3;
    private const int ColPeriod    = 4;
    private const int ColId        = 5;  // hidden

    public AlAdjustmentForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "TRANSACTIONS › ANNUAL LEAVE ADJUSTMENT")
    {
        _currentUser = currentUser;

        var balRepo  = new AlBalanceRepository(factory);
        var attRepo  = new AttendanceRepository(factory);
        var empRepo  = new EmployeeRepository(factory);
        var audit    = new AuditRepository(factory);
        _attRepo     = attRepo;
        _svc         = new AlBalanceService(balRepo, attRepo, audit);
        _employees   = empRepo.GetAll(activeOnly: true).ToList();

        Text = "Annual Leave Adjustment";

        BuildLayout();
        RegisterFKeys();
        SetStatus("Select employee, enter Adj Date, Days (+/-), and Reason, then F5 to post.");
        _txtEmployee.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(32, 16, 32, 8);

        // ── Entry form ────────────────────────────────────────────────────
        var formTable = new TableLayoutPanel
        {
            Dock        = DockStyle.Top,
            AutoSize    = true,
            ColumnCount = 2,
            RowCount    = 5,
            Padding     = new Padding(0, 0, 0, 8)
        };
        formTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        formTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 520));

        // Row 0 – Employee
        formTable.Controls.Add(MakeLbl("Employee :"), 0, 0);
        var empPanel = BuildEmpField();
        var empWrap  = new Panel { Dock = DockStyle.Fill, MinimumSize = new Size(0, 56) };
        empWrap.Controls.Add(empPanel);
        formTable.Controls.Add(empWrap, 1, 0);

        // Row 1 – Adj Date
        formTable.Controls.Add(MakeLbl("Adj Date :"), 0, 1);
        _txtAdjDate.Font        = new Font("Consolas", 10f);
        _txtAdjDate.BackColor   = CreamInput;
        _txtAdjDate.BorderStyle = BorderStyle.FixedSingle;
        _txtAdjDate.Width       = 140;
        _txtAdjDate.Text        = DateOnly.FromDateTime(DateTime.Today).ToString("dd-MM-yyyy");
        _txtAdjDate.Leave      += ValidateDateLeave;
        formTable.Controls.Add(WrapCtrl(_txtAdjDate,
            hint: "Must be in an open (non-locked) period"), 1, 1);

        // Row 2 – Days
        formTable.Controls.Add(MakeLbl("Days :"), 0, 2);
        _txtDays.Font        = new Font("Consolas", 10f);
        _txtDays.BackColor   = CreamInput;
        _txtDays.BorderStyle = BorderStyle.FixedSingle;
        _txtDays.Width       = 100;
        _txtDays.PlaceholderText = "+0.00";
        _txtDays.Leave      += ValidateDaysLeave;
        formTable.Controls.Add(WrapCtrl(_txtDays,
            hint: "+2.00 = add days   −1.50 = deduct days   (zero not allowed)"), 1, 2);

        // Row 3 – Reason
        formTable.Controls.Add(MakeLbl("Reason :"), 0, 3);
        _txtReason.Font        = new Font("Consolas", 10f);
        _txtReason.BackColor   = CreamInput;
        _txtReason.BorderStyle = BorderStyle.FixedSingle;
        _txtReason.Width       = 460;
        _txtReason.MaxLength   = 255;
        _txtReason.PlaceholderText = "Mandatory — appears in audit log";
        formTable.Controls.Add(WrapCtrl(_txtReason), 1, 3);

        // Row 4 – spacer
        formTable.Controls.Add(new Panel { Height = 4, Dock = DockStyle.Fill }, 0, 4);

        ContentPanel.Controls.Add(formTable);

        // ── Grid title ────────────────────────────────────────────────────
        _gridTitle.Text      = "EXISTING ADJUSTMENTS  (select an employee to filter)";
        _gridTitle.Font      = new Font("Arial", 9f, FontStyle.Bold);
        _gridTitle.ForeColor = NavyBlue;
        _gridTitle.Dock      = DockStyle.Top;
        _gridTitle.Height    = 20;
        ContentPanel.Controls.Add(_gridTitle);

        // ── Adjustment history grid ────────────────────────────────────────
        BuildGrid();
        ContentPanel.Controls.Add(_grid);

        // Load all adjustments initially (no employee filter)
        RefreshGrid();
    }

    private Panel BuildEmpField()
    {
        var panel = new Panel { Dock = DockStyle.Fill, Height = 56 };

        _txtEmployee.Font        = new Font("Consolas", 10f);
        _txtEmployee.BackColor   = CreamInput;
        _txtEmployee.BorderStyle = BorderStyle.FixedSingle;
        _txtEmployee.Width       = 200;
        _txtEmployee.Height      = 26;
        _txtEmployee.Location    = new Point(0, 0);
        _txtEmployee.PlaceholderText = "Emp Code or Name…";
        _txtEmployee.TextChanged += EmpTextChanged;
        _txtEmployee.KeyDown     += EmpKeyDown;
        _txtEmployee.Leave       += (_, _) =>
            Task.Delay(150).ContinueWith(_ =>
                Invoke(() => { if (!_empDropdown.Focused) _empDropdown.Visible = false; }));

        _empResolved.Font      = new Font("Arial", 8f);
        _empResolved.ForeColor = MidBlue;
        _empResolved.Location  = new Point(0, 30);
        _empResolved.AutoSize  = true;

        _empDropdown.Font        = new Font("Consolas", 9f);
        _empDropdown.Width       = 380;
        _empDropdown.Height      = 110;
        _empDropdown.Location    = new Point(0, 28);
        _empDropdown.BorderStyle = BorderStyle.FixedSingle;
        _empDropdown.BackColor   = Color.White;
        _empDropdown.Click      += (_, _) => CommitDropdown();
        _empDropdown.KeyDown    += DropdownKeyDown;

        panel.Controls.AddRange(new Control[] { _empResolved, _empDropdown, _txtEmployee });
        return panel;
    }

    private void BuildGrid()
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
        _grid.ColumnHeadersHeight   = 26;

        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(4, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;

        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

        void Col(string name, string hdr, int w, bool fill = false,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name         = name, HeaderText = hdr, Width = w,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = align, Padding = new Padding(4, 0, 4, 0) }
            });
        }

        Col("AdjDate",  "Adj Date",  100, align: DataGridViewContentAlignment.MiddleCenter);
        Col("PostedBy", "Posted By", 100);
        Col("Days",     "Days",       80, align: DataGridViewContentAlignment.MiddleRight);
        Col("Reason",   "Reason",    300, fill: true);
        Col("Period",   "Period",     80, align: DataGridViewContentAlignment.MiddleCenter);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", Visible = false });

        _grid.CellFormatting   += Grid_CellFormatting;
        _grid.SelectionChanged += Grid_SelectionChanged;
        _grid.KeyDown          += Grid_KeyDown;
    }

    private void RegisterFKeys()
    {
        AddFKey("Esc", "Back",            onClick: Close);
        AddFKey("F8",  "Delete Selected", onClick: InitiateDelete);
        AddFKey("F5",  "Post Adjustment", onClick: PostAdjustment);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════════

    private void RefreshGrid()
    {
        _adjRows = _svc.GetAdjustments(_selectedEmployee?.Id).ToList();
        _grid.Rows.Clear();

        foreach (var row in _adjRows)
        {
            bool isLocked = _attRepo.IsDateLocked(row.AdjustmentDate);
            string period = isLocked ? "LOCKED" : "OPEN";
            string sign   = row.Days > 0 ? "+" : "";

            var gRow = _grid.Rows[_grid.Rows.Add(
                row.AdjustmentDate.ToString("dd-MM-yyyy"),
                row.CreatedByUser,
                $"{sign}{row.Days:F2}",
                row.Reason,
                period,
                row.Id)];
            gRow.Tag = row;
        }

        int count = _adjRows.Count;
        if (_selectedEmployee != null)
        {
            _gridTitle.Text = $"EXISTING ADJUSTMENTS for {_selectedEmployee.EmpCode} {_selectedEmployee.FullName} " +
                              $"({count} record{(count == 1 ? "" : "s")}, most recent first)";
        }
        else
        {
            _gridTitle.Text = $"ALL ADJUSTMENTS — {count} record{(count == 1 ? "" : "s")} (select an employee to filter)";
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // CELL FORMATTING
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex].Tag as AlAdjustmentRow;
        if (row == null) return;

        var isSelected = _grid.Rows[e.RowIndex].Selected;

        // Locked rows — grey
        bool isLocked = _attRepo.IsDateLocked(row.AdjustmentDate);
        if (isLocked && !isSelected)
        {
            e.CellStyle.ForeColor  = Color.Gray;
            e.CellStyle.BackColor  = Color.FromArgb(235, 235, 235);
            e.FormattingApplied    = true;
            return;
        }

        // Alternating tint for open rows
        if (!isSelected && e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        // Days column: positive = mid-blue, negative = red
        if (e.ColumnIndex == ColDays && !isSelected)
        {
            e.CellStyle.ForeColor = row.Days >= 0 ? MidBlue : ErrorRed;
            e.CellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            e.FormattingApplied   = true;
        }

        // Period column
        if (e.ColumnIndex == ColPeriod && !isSelected)
        {
            if (isLocked)
            {
                e.CellStyle.ForeColor = Color.Gray;
            }
            else
            {
                e.CellStyle.ForeColor  = SuccessGreen;
                e.CellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
            }
            e.FormattingApplied = true;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_awaitingDeleteConfirm && keyData != Keys.Enter && keyData != Keys.Escape)
        {
            CancelDelete();
        }

        switch (keyData)
        {
            case Keys.F5:
                PostAdjustment();
                return true;

            case Keys.F8:
                InitiateDelete();
                return true;

            case Keys.Enter when _awaitingDeleteConfirm:
                ConfirmDelete();
                return true;

            case Keys.Escape when _awaitingDeleteConfirm:
                CancelDelete();
                return true;

            case Keys.Escape:
                Close();
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F8) { InitiateDelete(); e.Handled = true; }
        if (e.KeyCode == Keys.Delete) { InitiateDelete(); e.Handled = true; }
    }

    private void Grid_SelectionChanged(object? sender, EventArgs e)
    {
        if (_awaitingDeleteConfirm) return;
        _selectedAdj = _grid.SelectedRows.Count > 0
            ? _grid.SelectedRows[0].Tag as AlAdjustmentRow
            : null;
    }

    // ══════════════════════════════════════════════════════════════════════
    // F5 — POST ADJUSTMENT
    // ══════════════════════════════════════════════════════════════════════

    private void PostAdjustment()
    {
        // ── Validate employee ─────────────────────────────────────────────
        if (_selectedEmployee == null)
        {
            var code = _txtEmployee.Text.Trim().ToUpperInvariant();
            _selectedEmployee = _employees.FirstOrDefault(e =>
                e.EmpCode.Equals(code, StringComparison.OrdinalIgnoreCase));

            if (_selectedEmployee == null)
            {
                SetStatus("Employee is required. Type a code or name and select from the list.", StatusType.Error);
                MarkErr(_txtEmployee); _txtEmployee.Focus();
                return;
            }
        }
        ClearErr(_txtEmployee);

        // ── Validate date ─────────────────────────────────────────────────
        if (!DateOnly.TryParseExact(_txtAdjDate.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var adjDate))
        {
            SetStatus("Adj Date must be DD-MM-YYYY.", StatusType.Error);
            MarkErr(_txtAdjDate); _txtAdjDate.Focus();
            return;
        }
        ClearErr(_txtAdjDate);

        // ── Validate days ─────────────────────────────────────────────────
        if (!decimal.TryParse(_txtDays.Text.Trim(),
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture,
            out var days) || days == 0)
        {
            SetStatus("Days must be a non-zero number (+2.00 to add, −1.50 to deduct).", StatusType.Error);
            MarkErr(_txtDays); _txtDays.Focus();
            return;
        }
        ClearErr(_txtDays);

        // ── Validate reason ───────────────────────────────────────────────
        var reason = _txtReason.Text.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            SetStatus("Reason is mandatory and will appear in the audit log.", StatusType.Error);
            MarkErr(_txtReason); _txtReason.Focus();
            return;
        }
        ClearErr(_txtReason);

        // ── Project balance for negative-balance warning ──────────────────
        decimal projected = _svc.ProjectBalance(_selectedEmployee.Id, days);
        bool willGoNegative = projected < 0;

        // ── Post ──────────────────────────────────────────────────────────
        var adj = new AlAdjustment
        {
            EmployeeId     = _selectedEmployee.Id,
            AdjustmentDate = adjDate,
            Days           = days,
            Reason         = reason
        };

        var (ok, error) = _svc.PostAdjustment(adj, _currentUser);
        if (!ok)
        {
            SetStatus(error, StatusType.Error);
            // Highlight the date field if it's a locked period error
            if (error.Contains("locked")) MarkErr(_txtAdjDate);
            return;
        }

        // ── Success (with optional negative-balance warning) ──────────────
        var sign       = days > 0 ? "+" : "";
        var empCode    = _selectedEmployee.EmpCode;
        var successMsg = $"Adjustment posted for {empCode}: {sign}{days:F2} days  |  Reason: {reason}";

        if (willGoNegative)
        {
            // Amber warning — allowed but flagged
            SetStatus($"Warning: AL balance for {empCode} will be {projected:F2} days after this adjustment. " +
                      successMsg, StatusType.Warning);
        }
        else
        {
            SetStatus(successMsg, StatusType.Success);
        }

        // Reset form fields but keep employee selected (ready for another adjustment)
        _txtAdjDate.Text = DateOnly.FromDateTime(DateTime.Today).ToString("dd-MM-yyyy");
        _txtDays.Text    = "";
        _txtReason.Text  = "";
        ClearErr(_txtAdjDate);
        ClearErr(_txtDays);
        ClearErr(_txtReason);

        RefreshGrid();
        _txtDays.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // F8 — DELETE (two-step inline)
    // ══════════════════════════════════════════════════════════════════════

    private void InitiateDelete()
    {
        if (_selectedAdj == null)
        {
            SetStatus("Select an adjustment in the grid to delete.", StatusType.Warning);
            return;
        }

        bool isLocked = _attRepo.IsDateLocked(_selectedAdj.AdjustmentDate);
        if (isLocked)
        {
            SetStatus(
                $"Cannot delete: Adj Date {_selectedAdj.AdjustmentDate:dd-MM-yyyy} is in a locked period.",
                StatusType.Error);
            return;
        }

        _awaitingDeleteConfirm = true;
        var sign = _selectedAdj.Days > 0 ? "+" : "";
        SetStatus(
            $"Delete adjustment {sign}{_selectedAdj.Days:F2} days for " +
            $"{_selectedAdj.EmpCode} on {_selectedAdj.AdjustmentDate:dd-MM-yyyy}? " +
            "Press Enter to confirm, Esc to cancel.",
            StatusType.Warning);
    }

    private void ConfirmDelete()
    {
        _awaitingDeleteConfirm = false;
        if (_selectedAdj == null) return;

        var (ok, error) = _svc.DeleteAdjustment(
            _selectedAdj.Id, _selectedAdj.AdjustmentDate, _currentUser);

        if (!ok) { SetStatus(error, StatusType.Error); return; }

        SetStatus("Adjustment deleted.", StatusType.Success);
        _selectedAdj = null;
        RefreshGrid();
    }

    private void CancelDelete()
    {
        _awaitingDeleteConfirm = false;
        SetStatus("Delete cancelled.");
    }

    // ══════════════════════════════════════════════════════════════════════
    // EMPLOYEE TYPE-AHEAD LOOKUP
    // ══════════════════════════════════════════════════════════════════════

    private void EmpTextChanged(object? sender, EventArgs e)
    {
        _selectedEmployee = null;
        _empResolved.Text = "";

        var q = _txtEmployee.Text.Trim().ToLowerInvariant();
        if (q.Length < 1)
        {
            _empDropdown.Visible = false;
            RefreshGrid(); // show all adjustments when field cleared
            return;
        }

        var matches = _employees
            .Where(em => em.EmpCode.ToLowerInvariant().StartsWith(q)
                      || em.FullName.ToLowerInvariant().Contains(q))
            .Take(10)
            .ToList();

        _empDropdown.Items.Clear();
        foreach (var em in matches)
            _empDropdown.Items.Add($"{em.EmpCode}  {em.FullName}");

        _empDropdown.Tag     = matches;
        _empDropdown.Visible = matches.Count > 0;
        _empDropdown.BringToFront();
    }

    private void EmpKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down && _empDropdown.Visible)
        {
            _empDropdown.Focus();
            if (_empDropdown.Items.Count > 0) _empDropdown.SelectedIndex = 0;
            e.Handled = true;
        }
        if (e.KeyCode == Keys.Escape)  _empDropdown.Visible = false;
        if (e.KeyCode == Keys.Enter && _empDropdown.Visible)
        { CommitDropdown(); e.Handled = true; }
    }

    private void DropdownKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Return) { CommitDropdown(); e.Handled = true; }
        if (e.KeyCode == Keys.Escape)
        { _empDropdown.Visible = false; _txtEmployee.Focus(); e.Handled = true; }
    }

    private void CommitDropdown()
    {
        if (_empDropdown.Tag is not List<Employee> matches) return;
        int idx = _empDropdown.SelectedIndex >= 0 ? _empDropdown.SelectedIndex
                : matches.Count == 1 ? 0 : -1;
        // BUG 7a FIX: guard against out-of-range index and null employee
        if (idx < 0 || idx >= matches.Count) return;

        var emp = matches[idx];
        if (emp == null) return;

        _selectedEmployee    = emp;
        _txtEmployee.Text    = _selectedEmployee.EmpCode;
        _empResolved.Text    = $"✔  {_selectedEmployee.FullName ?? ""}";
        _empDropdown.Visible = false;
        ClearErr(_txtEmployee);

        RefreshGrid(); // filter grid to this employee
        _txtAdjDate.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // VALIDATION ON LEAVE
    // ══════════════════════════════════════════════════════════════════════

    private void ValidateDateLeave(object? sender, EventArgs e)
    {
        var tb = (TextBox)sender!;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearErr(tb); return; }

        if (!DateOnly.TryParseExact(tb.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var d))
        {
            SetStatus("Adj Date must be DD-MM-YYYY.", StatusType.Error);
            MarkErr(tb);
            return;
        }

        if (_attRepo.IsDateLocked(d))
        {
            SetStatus($"Warning: {d:dd-MM-yyyy} is in a locked period. Choose an open date.", StatusType.Warning);
            MarkErr(tb);
            return;
        }

        ClearErr(tb);
    }

    private void ValidateDaysLeave(object? sender, EventArgs e)
    {
        var tb = (TextBox)sender!;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearErr(tb); return; }

        if (!decimal.TryParse(tb.Text.Trim(),
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var val))
        {
            SetStatus("Days must be a number (e.g. +2.00 or −1.50).", StatusType.Error);
            MarkErr(tb);
            return;
        }
        if (val == 0)
        {
            SetStatus("Days cannot be zero.", StatusType.Error);
            MarkErr(tb);
            return;
        }

        // Live balance preview if employee is selected
        if (_selectedEmployee != null)
        {
            decimal projected = _svc.ProjectBalance(_selectedEmployee.Id, val);
            if (projected < 0)
                SetStatus($"Note: AL balance for {_selectedEmployee.EmpCode} will be {projected:F2} days after posting.",
                    StatusType.Warning);
            else
                SetStatus($"AL balance for {_selectedEmployee.EmpCode} will be {projected:F2} days after posting.");
        }

        ClearErr(tb);
    }

    // ══════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private static Label MakeLbl(string text) => new()
    {
        Text = text, Font = new Font("Arial", 9f, FontStyle.Bold),
        ForeColor = Color.FromArgb(74, 85, 104),
        AutoSize = false, Width = 140, Height = 32,
        TextAlign = ContentAlignment.MiddleRight,
        Padding = new Padding(0, 0, 12, 0)
    };

    private static Panel WrapCtrl(Control ctrl, string? hint = null)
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
    private static void ClearErr(Control c) => c.BackColor = c is TextBox ? ColorTranslator.FromHtml("#FFFACD") : c.BackColor;
}
