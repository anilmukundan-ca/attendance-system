using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Masters › AL Opening Balance
///
/// Per UX Spec §3.12 and Blueprint §4.3:
///   - Entry form: Employee (type-ahead), Opening Date, Credit Days
///   - Reference grid below: all employees, their balance status, amber rows = no balance
///   - Selecting a grid row pre-fills the form (ready to overwrite)
///   - F5  = Save (upsert — overwrites silently if record exists)
///   - F8  = Delete selected balance (inline confirmation in status bar)
///   - Esc = Back to Masters
///
/// One opening balance per employee. Missing balance treated as 0.00 by formula.
/// Opening Date defaults to 2026-01-01 but is editable.
/// Credit Days must be >= 0 (decimals allowed).
/// F8 delete: only if go-live period is NOT locked.
/// </summary>
public class AlOpeningBalanceForm : BaseAppForm
{
    // ── Services ──────────────────────────────────────────────────────────
    private readonly AlBalanceService  _svc;
    private readonly AttendanceRepository _attRepo;
    private readonly string _currentUser;

    // ── State ─────────────────────────────────────────────────────────────
    private List<AlOpeningBalanceRow> _rows = new();
    private AlOpeningBalanceRow? _selectedRow;       // row currently highlighted in grid
    private bool _awaitingDeleteConfirm = false;

    // ── Form controls ─────────────────────────────────────────────────────
    private readonly TextBox  _txtEmployee   = new();
    private readonly ListBox  _empDropdown   = new() { Visible = false };
    private readonly Label    _empResolved   = new();
    private int?    _resolvedEmployeeId = null;

    private readonly TextBox  _txtOpeningDate = new();
    private readonly TextBox  _txtCreditDays  = new();

    // ── Reference grid ────────────────────────────────────────────────────
    private readonly DataGridView _grid = new();

    // Column indices
    private const int ColEmpCode    = 0;
    private const int ColName       = 1;
    private const int ColOpeningDt  = 2;
    private const int ColCreditDays = 3;
    private const int ColStatus     = 4;
    private const int ColEmpId      = 5;  // hidden

    public AlOpeningBalanceForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "MASTERS › AL OPENING BALANCE")
    {
        _currentUser = currentUser;
        var balRepo  = new AlBalanceRepository(factory);
        var attRepo  = new AttendanceRepository(factory);
        var empRepo  = new EmployeeRepository(factory);
        var audit    = new AuditRepository(factory);
        _attRepo     = attRepo;
        _svc         = new AlBalanceService(balRepo, attRepo, audit);

        Text = "AL Opening Balance";
        BuildLayout();
        RegisterFKeys();
        LoadGrid();
        SetStatus("Select employee, enter Opening Date and Credit Days, then F5 to save.");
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
            RowCount    = 4,
            Padding     = new Padding(0, 0, 0, 12)
        };
        formTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        formTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 480));

        // Row 0: Employee
        formTable.Controls.Add(MakeLabel("Employee :"), 0, 0);
        var empPanel = BuildEmployeeField();
        var empWrap  = new Panel { Dock = DockStyle.Fill, MinimumSize = new Size(0, 56) };
        empWrap.Controls.Add(empPanel);
        formTable.Controls.Add(empWrap, 1, 0);

        // Row 1: Opening Date
        formTable.Controls.Add(MakeLabel("Opening Date :"), 0, 1);
        _txtOpeningDate.Font        = new Font("Consolas", 10f);
        _txtOpeningDate.BackColor   = CreamInput;
        _txtOpeningDate.BorderStyle = BorderStyle.FixedSingle;
        _txtOpeningDate.Width       = 140;
        _txtOpeningDate.Text        = "01-01-2026";
        _txtOpeningDate.Leave      += ValidateDateLeave;
        formTable.Controls.Add(Wrap(_txtOpeningDate, hint: "(reference date — typically go-live start)"), 1, 1);

        // Row 2: Credit Days
        formTable.Controls.Add(MakeLabel("Credit Days :"), 0, 2);
        _txtCreditDays.Font        = new Font("Consolas", 10f);
        _txtCreditDays.BackColor   = CreamInput;
        _txtCreditDays.BorderStyle = BorderStyle.FixedSingle;
        _txtCreditDays.Width       = 100;
        _txtCreditDays.Text        = "0.00";
        _txtCreditDays.Leave      += ValidateCreditDays;
        formTable.Controls.Add(Wrap(_txtCreditDays, hint: "0.00 or positive — decimals allowed"), 1, 2);

        // Row 3: spacer
        formTable.Controls.Add(new Panel { Height = 8, Dock = DockStyle.Fill }, 0, 3);

        ContentPanel.Controls.Add(formTable);

        // ── Divider label ─────────────────────────────────────────────────
        var gridLabel = new Label
        {
            Text      = "EXISTING OPENING BALANCES  (all active employees for reference)",
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = NavyBlue,
            Dock      = DockStyle.Top,
            Height    = 22,
            Padding   = new Padding(0, 2, 0, 0)
        };
        ContentPanel.Controls.Add(gridLabel);

        // ── Reference grid ────────────────────────────────────────────────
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

        // Columns
        void AddCol(string name, string header, int width, bool fill = false,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name         = name,
                HeaderText   = header,
                Width        = width,
                AutoSizeMode = fill
                    ? DataGridViewAutoSizeColumnMode.Fill
                    : DataGridViewAutoSizeColumnMode.None,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = align,
                    Padding   = new Padding(4, 0, 4, 0)
                }
            });
        }

        AddCol("EmpCode",    "Emp Code",     85);
        AddCol("Name",       "Name",         200, fill: true);
        AddCol("OpeningDt",  "Opening Date", 110, align: DataGridViewContentAlignment.MiddleCenter);
        AddCol("CreditDays", "Credit Days",  100, align: DataGridViewContentAlignment.MiddleRight);
        AddCol("Status",     "Status",       240);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "EmpId", Visible = false });

        _grid.CellFormatting       += Grid_CellFormatting;
        _grid.SelectionChanged     += Grid_SelectionChanged;
        _grid.KeyDown              += Grid_KeyDown;

        ContentPanel.Controls.Add(_grid);
    }

    private Panel BuildEmployeeField()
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
        _empDropdown.Width       = 360;
        _empDropdown.Height      = 110;
        _empDropdown.Location    = new Point(0, 28);
        _empDropdown.BorderStyle = BorderStyle.FixedSingle;
        _empDropdown.BackColor   = Color.White;
        _empDropdown.Click      += (_, _) => CommitDropdownSelection();
        _empDropdown.KeyDown    += DropdownKeyDown;

        panel.Controls.AddRange(new Control[] { _empResolved, _empDropdown, _txtEmployee });
        return panel;
    }

    private void RegisterFKeys()
    {
        AddFKey("Esc", "Back to Masters",    onClick: Close);
        AddFKey("F8",  "Delete Selected",    onClick: InitiateDelete);
        AddFKey("F5",  "Save Opening Balance", onClick: ApplySave);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════════

    private void LoadGrid()
    {
        _rows = _svc.GetAllOpeningBalances().ToList();
        RefreshGrid();
    }

    private void RefreshGrid()
    {
        _grid.Rows.Clear();
        foreach (var row in _rows)
        {
            string openingDt   = row.OpeningDate.HasValue
                ? row.OpeningDate.Value.ToString("dd-MM-yyyy") : "---";
            string creditDays  = row.HasBalance
                ? $"{row.OpeningCreditDays:F2}" : "---";
            string status      = row.HasBalance
                ? "Saved" : "No opening balance — treated as 0.00";

            var gRow = _grid.Rows[_grid.Rows.Add(
                row.EmpCode, row.FullName, openingDt, creditDays, status, row.EmployeeId)];
            gRow.Tag = row;
        }

        int saved   = _rows.Count(r => r.HasBalance);
        int missing = _rows.Count(r => !r.HasBalance);
        SetStatus($"{_rows.Count} employee(s) | {saved} with balance, {missing} without (treated as 0.00) | F5 = Save  F8 = Delete");
    }

    // ══════════════════════════════════════════════════════════════════════
    // CELL FORMATTING — amber for missing balance rows
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex].Tag as AlOpeningBalanceRow;
        if (row == null) return;

        var isSelected = _grid.Rows[e.RowIndex].Selected;

        if (!row.HasBalance && !isSelected)
        {
            // Amber tint for rows with no balance
            e.CellStyle.BackColor = Color.FromArgb(255, 243, 205); // #FFF3CD
            e.CellStyle.ForeColor = Color.FromArgb(133, 100, 4);
            e.FormattingApplied   = true;
        }
        else if (row.HasBalance && !isSelected && e.RowIndex % 2 == 1)
        {
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240); // alternating tint
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // GRID SELECTION → pre-fill form
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_SelectionChanged(object? sender, EventArgs e)
    {
        if (_awaitingDeleteConfirm) return;
        if (_grid.SelectedRows.Count == 0) return;

        var row = _grid.SelectedRows[0].Tag as AlOpeningBalanceRow;
        if (row == null) return;

        _selectedRow = row;

        // Pre-fill form from selected row
        _txtEmployee.Text   = row.EmpCode;
        _empResolved.Text   = $"✔  {row.FullName}";
        _resolvedEmployeeId = row.EmployeeId;

        _txtOpeningDate.Text = row.OpeningDate.HasValue
            ? row.OpeningDate.Value.ToString("dd-MM-yyyy")
            : "01-01-2026";

        _txtCreditDays.Text = row.HasBalance
            ? $"{row.OpeningCreditDays:F2}"
            : "0.00";

        ClearError(_txtEmployee);
        ClearError(_txtOpeningDate);
        ClearError(_txtCreditDays);

        // Show overwrite hint for rows that already have a balance
        if (row.HasBalance)
            SetStatus($"{row.EmpCode} selected — press F5 to overwrite, F8 to delete.");
        else
            SetStatus($"{row.EmpCode} has no opening balance — enter Credit Days and press F5 to save.");
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F5) { ApplySave(); e.Handled = true; }
        if (e.KeyCode == Keys.F8) { InitiateDelete(); e.Handled = true; }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Cancel pending delete on any key except Enter/Esc
        if (_awaitingDeleteConfirm && keyData != Keys.Enter && keyData != Keys.Escape)
            CancelDelete();

        switch (keyData)
        {
            case Keys.F5:
                ApplySave();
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

    // ══════════════════════════════════════════════════════════════════════
    // F5 — SAVE
    // ══════════════════════════════════════════════════════════════════════

    private void ApplySave()
    {
        // Resolve employee
        if (_resolvedEmployeeId == null)
        {
            // Try exact code match against grid rows
            var code = _txtEmployee.Text.Trim().ToUpperInvariant();
            var match = _rows.FirstOrDefault(r =>
                r.EmpCode.Equals(code, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                SetStatus("Employee is required. Select from the grid or type an Emp Code.", StatusType.Error);
                MarkError(_txtEmployee);
                _txtEmployee.Focus();
                return;
            }
            _resolvedEmployeeId = match.EmployeeId;
            _selectedRow        = match;
        }
        ClearError(_txtEmployee);

        // Parse opening date
        if (!DateOnly.TryParseExact(_txtOpeningDate.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var openingDate))
        {
            SetStatus("Opening Date must be DD-MM-YYYY.", StatusType.Error);
            MarkError(_txtOpeningDate);
            _txtOpeningDate.Focus();
            return;
        }
        ClearError(_txtOpeningDate);

        // Parse credit days
        if (!decimal.TryParse(_txtCreditDays.Text.Trim(),
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var creditDays))
        {
            SetStatus("Credit Days must be a number (e.g. 15.00).", StatusType.Error);
            MarkError(_txtCreditDays);
            _txtCreditDays.Focus();
            return;
        }
        ClearError(_txtCreditDays);

        var empCode = _selectedRow?.EmpCode ?? _txtEmployee.Text.Trim();
        var (ok, error) = _svc.SaveOpeningBalance(
            _resolvedEmployeeId.Value, openingDate, creditDays, _currentUser);

        if (!ok)
        {
            SetStatus(error, StatusType.Error);
            MarkError(_txtCreditDays);
            return;
        }

        var verb = _selectedRow?.HasBalance == true ? "updated" : "saved";
        SetStatus(
            $"Opening balance for {empCode} {verb}: {creditDays:F2} days as of {openingDate:dd-MM-yyyy}",
            StatusType.Success);

        // Reset form, keep focus ready for next employee
        ResetForm();
        LoadGrid();

        // Re-select the row we just saved
        SelectGridRow(_resolvedEmployeeId.Value);
        _resolvedEmployeeId = null;
        _selectedRow        = null;
    }

    // ══════════════════════════════════════════════════════════════════════
    // F8 — DELETE (two-step inline confirmation)
    // ══════════════════════════════════════════════════════════════════════

    private void InitiateDelete()
    {
        if (_selectedRow == null || !_selectedRow.HasBalance)
        {
            SetStatus("Select a row with a saved balance to delete.", StatusType.Warning);
            return;
        }

        // Check if the opening date falls in a locked period
        if (_selectedRow.OpeningDate.HasValue &&
            _attRepo.IsDateLocked(_selectedRow.OpeningDate.Value))
        {
            SetStatus(
                $"Cannot delete: opening date {_selectedRow.OpeningDate:dd-MM-yyyy} is in a locked period. " +
                "Use F5 to overwrite instead.",
                StatusType.Error);
            return;
        }

        _awaitingDeleteConfirm = true;
        SetStatus(
            $"Delete opening balance for {_selectedRow.EmpCode} {_selectedRow.FullName}? " +
            "Press Enter to confirm, Esc to cancel.",
            StatusType.Warning);
    }

    private void ConfirmDelete()
    {
        _awaitingDeleteConfirm = false;
        if (_selectedRow == null) return;

        var empCode = _selectedRow.EmpCode;
        var (ok, error) = _svc.DeleteOpeningBalance(_selectedRow.EmployeeId, _currentUser);
        if (!ok) { SetStatus(error, StatusType.Error); return; }

        SetStatus($"Opening balance for {empCode} deleted.", StatusType.Success);
        ResetForm();
        LoadGrid();
        _selectedRow        = null;
        _resolvedEmployeeId = null;
    }

    private void CancelDelete()
    {
        _awaitingDeleteConfirm = false;
        SetStatus("Delete cancelled.");
    }

    // ══════════════════════════════════════════════════════════════════════
    // EMPLOYEE LOOKUP (type-ahead)
    // ══════════════════════════════════════════════════════════════════════

    private void EmpTextChanged(object? sender, EventArgs e)
    {
        _resolvedEmployeeId = null;
        _empResolved.Text   = "";

        var q = _txtEmployee.Text.Trim().ToLowerInvariant();
        if (q.Length < 1) { _empDropdown.Visible = false; return; }

        var matches = _rows
            .Where(r => r.EmpCode.ToLowerInvariant().StartsWith(q)
                     || r.FullName.ToLowerInvariant().Contains(q))
            .Take(10)
            .ToList();

        _empDropdown.Items.Clear();
        foreach (var r in matches)
            _empDropdown.Items.Add($"{r.EmpCode}  {r.FullName}");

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
        if (e.KeyCode == Keys.Escape)  { _empDropdown.Visible = false; }
        if (e.KeyCode == Keys.Enter && _empDropdown.Visible)
        {
            CommitDropdownSelection(); e.Handled = true;
        }
    }

    private void DropdownKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Return)
        {
            CommitDropdownSelection(); e.Handled = true;
        }
        if (e.KeyCode == Keys.Escape)
        {
            _empDropdown.Visible = false;
            _txtEmployee.Focus(); e.Handled = true;
        }
    }

    private void CommitDropdownSelection()
    {
        if (_empDropdown.Tag is not List<AlOpeningBalanceRow> matches) return;
        int idx = _empDropdown.SelectedIndex >= 0
            ? _empDropdown.SelectedIndex
            : (matches.Count == 1 ? 0 : -1);
        if (idx < 0) return;

        var row = matches[idx];
        _resolvedEmployeeId  = row.EmployeeId;
        _selectedRow         = row;
        _txtEmployee.Text    = row.EmpCode;
        _empResolved.Text    = $"✔  {row.FullName}";
        _empDropdown.Visible = false;

        _txtOpeningDate.Text = row.OpeningDate.HasValue
            ? row.OpeningDate.Value.ToString("dd-MM-yyyy") : "01-01-2026";
        _txtCreditDays.Text  = row.HasBalance
            ? $"{row.OpeningCreditDays:F2}" : "0.00";

        // Highlight the matching grid row
        SelectGridRow(row.EmployeeId);
        _txtCreditDays.Focus();
        _txtCreditDays.SelectAll();
    }

    private void SelectGridRow(int employeeId)
    {
        foreach (DataGridViewRow gRow in _grid.Rows)
        {
            if (gRow.Tag is AlOpeningBalanceRow r && r.EmployeeId == employeeId)
            {
                _grid.ClearSelection();
                gRow.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = gRow.Index;
                return;
            }
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // VALIDATION
    // ══════════════════════════════════════════════════════════════════════

    private void ValidateDateLeave(object? sender, EventArgs e)
    {
        var tb = (TextBox)sender!;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearError(tb); return; }

        if (!DateOnly.TryParseExact(tb.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out _))
        {
            SetStatus("Opening Date must be DD-MM-YYYY.", StatusType.Error);
            MarkError(tb);
        }
        else ClearError(tb);
    }

    private void ValidateCreditDays(object? sender, EventArgs e)
    {
        var tb = (TextBox)sender!;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearError(tb); return; }

        if (!decimal.TryParse(tb.Text.Trim(),
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var val))
        {
            SetStatus("Credit Days must be a number (e.g. 15.00).", StatusType.Error);
            MarkError(tb);
            return;
        }
        if (val < 0)
        {
            SetStatus("Error: Credit Days must be zero or positive.", StatusType.Error);
            MarkError(tb);
            return;
        }
        ClearError(tb);
    }

    // ══════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private void ResetForm()
    {
        _txtEmployee.Text   = "";
        _empResolved.Text   = "";
        _txtOpeningDate.Text = "01-01-2026";
        _txtCreditDays.Text = "0.00";
        ClearError(_txtEmployee);
        ClearError(_txtOpeningDate);
        ClearError(_txtCreditDays);
    }

    private static Label MakeLabel(string text) => new()
    {
        Text      = text,
        Font      = new Font("Arial", 9f, FontStyle.Bold),
        ForeColor = Color.FromArgb(74, 85, 104),
        AutoSize  = false,
        Width     = 140,
        Height    = 32,
        TextAlign = ContentAlignment.MiddleRight,
        Padding   = new Padding(0, 0, 12, 0)
    };

    /// <summary>Wraps a control in a flow panel alongside an optional grey hint label.</summary>
    private static Panel Wrap(Control ctrl, string? hint = null)
    {
        var p = new FlowLayoutPanel
        {
            Dock          = DockStyle.Fill,
            Height        = 36,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents  = false,
            Padding       = new Padding(0, 4, 0, 0)
        };
        p.Controls.Add(ctrl);
        if (!string.IsNullOrEmpty(hint))
        {
            p.Controls.Add(new Label
            {
                Text      = "  " + hint,
                Font      = new Font("Arial", 8f),
                ForeColor = Color.Gray,
                AutoSize  = true,
                Height    = 26,
                TextAlign = ContentAlignment.MiddleLeft
            });
        }
        return p;
    }

    private static void MarkError(Control ctrl)
        => ctrl.BackColor = Color.FromArgb(255, 228, 225);

    private static void ClearError(Control ctrl)
        => ctrl.BackColor = ctrl is TextBox ? ColorTranslator.FromHtml("#FFFACD") : ctrl.BackColor;
}
