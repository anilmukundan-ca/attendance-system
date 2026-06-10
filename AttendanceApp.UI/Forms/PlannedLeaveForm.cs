using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Transactions › Planned Leave Entry
///
/// Per UX Spec §3.3 and Blueprint Algorithm 2:
///   - Employee  : type-ahead search by Emp Code or Name
///   - From Dt   : DD-MM-YYYY
///   - To Dt     : DD-MM-YYYY (>= From Dt)
///   - Type      : AL → ML → MED → FL, cycled by Space bar
///   - Notes     : optional free text
///   - F5        : Apply (validates, then upserts all days in range)
///   - Esc       : Back without applying
///
/// On success: "Applied: N days set to AL for E002 (2026-03-10 to 2026-03-14)"
/// On locked:  "Error: Date range overlaps locked period..."
/// </summary>
public class PlannedLeaveForm : BaseAppForm
{
    // ── Services ──────────────────────────────────────────────────────────
    private readonly PlannedLeaveService _svc;
    private readonly string _currentUser;

    // ── Employee lookup state ─────────────────────────────────────────────
    private List<Employee> _employees = new();
    private Employee? _selectedEmployee;

    // ── Type cycle state ──────────────────────────────────────────────────
    private static readonly AttendanceStatus[] _typeCycle = PlannedLeaveService.AllowedTypes;
    private int _typeIndex = 0;
    private AttendanceStatus CurrentType => _typeCycle[_typeIndex];

    // ── Form controls ─────────────────────────────────────────────────────
    private readonly TextBox  _txtEmployee   = new();
    private readonly ListBox  _empDropdown   = new() { Visible = false };
    private readonly Label    _empResolved   = new();
    private readonly TextBox  _txtFrom       = new();
    private readonly TextBox  _txtTo         = new();
    private readonly Label    _typeDisplay   = new();   // shows "AL — Annual Leave"
    private readonly TextBox  _txtNotes      = new();

    // Preview panel (shown after successful apply)
    private readonly Panel    _previewPanel  = new() { Visible = false };
    private readonly Label    _previewLabel  = new();

    public PlannedLeaveForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "TRANSACTIONS › PLANNED LEAVE ENTRY")
    {
        _currentUser = currentUser;

        var attRepo = new AttendanceRepository(factory);
        var empRepo = new EmployeeRepository(factory);
        var audit   = new AuditRepository(factory);
        _svc        = new PlannedLeaveService(attRepo, empRepo, audit);

        Text = "Planned Leave Entry";

        _employees = _svc.GetActiveEmployees().ToList();

        BuildLayout();
        RegisterFKeys();
        SetStatus("Select employee, enter date range and leave type, then press F5 to apply.");
        _txtEmployee.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(40, 24, 40, 16);

        // ── Form table ────────────────────────────────────────────────────
        var table = new TableLayoutPanel
        {
            Dock        = DockStyle.Top,
            AutoSize    = true,
            ColumnCount = 2,
            RowCount    = 6,
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 460));

        // Row 0: Employee
        table.Controls.Add(MakeLabel("Employee :"), 0, 0);
        var empPanel = new Panel { Dock = DockStyle.Fill, Height = 56 };

        _txtEmployee.Font        = new Font("Consolas", 10f);
        _txtEmployee.BackColor   = CreamInput;
        _txtEmployee.BorderStyle = BorderStyle.FixedSingle;
        _txtEmployee.Width       = 200;
        _txtEmployee.Height      = 26;
        _txtEmployee.Location    = new Point(0, 0);
        _txtEmployee.PlaceholderText = "Emp Code or Name…";
        _txtEmployee.TextChanged += EmpTextChanged;
        _txtEmployee.KeyDown     += EmpKeyDown;
        _txtEmployee.Leave       += (_, _) => HideDropdownDelayed();

        _empResolved.Font      = new Font("Arial", 8f);
        _empResolved.ForeColor = MidBlue;
        _empResolved.Location  = new Point(0, 30);
        _empResolved.AutoSize  = true;
        _empResolved.Text      = "";

        // Dropdown listbox (appears below the text box)
        _empDropdown.Font         = new Font("Consolas", 9f);
        _empDropdown.Width        = 360;
        _empDropdown.Height       = 120;
        _empDropdown.Location     = new Point(0, 28);
        _empDropdown.BorderStyle  = BorderStyle.FixedSingle;
        _empDropdown.BackColor    = Color.White;
        _empDropdown.Click       += (_, _) => SelectEmployeeFromDropdown();
        _empDropdown.KeyDown     += DropdownKeyDown;

        empPanel.Controls.AddRange(new Control[] { _empResolved, _empDropdown, _txtEmployee });

        var empWrap = new Panel { Dock = DockStyle.Fill, MinimumSize = new Size(0, 60) };
        empWrap.Controls.Add(empPanel);
        table.Controls.Add(empWrap, 1, 0);

        // Row 1: From Date
        table.Controls.Add(MakeLabel("From Dt :"), 0, 1);
        _txtFrom.Font        = new Font("Consolas", 10f);
        _txtFrom.BackColor   = CreamInput;
        _txtFrom.BorderStyle = BorderStyle.FixedSingle;
        _txtFrom.Width       = 140;
        _txtFrom.PlaceholderText = "DD-MM-YYYY"; // BUG 1 FIX: display format is DD-MM-YYYY
        _txtFrom.Leave      += ValidateDateLeave;
        table.Controls.Add(Wrap(_txtFrom), 1, 1);

        // Row 2: To Date
        table.Controls.Add(MakeLabel("To Dt :"), 0, 2);
        _txtTo.Font        = new Font("Consolas", 10f);
        _txtTo.BackColor   = CreamInput;
        _txtTo.BorderStyle = BorderStyle.FixedSingle;
        _txtTo.Width       = 140;
        _txtTo.PlaceholderText = "DD-MM-YYYY"; // BUG 1 FIX: display format is DD-MM-YYYY
        _txtTo.Leave      += ValidateDateLeave;
        table.Controls.Add(Wrap(_txtTo), 1, 2);

        // Row 3: Type (Space to cycle)
        table.Controls.Add(MakeLabel("Type :"), 0, 3);
        _typeDisplay.Font      = new Font("Consolas", 10f, FontStyle.Bold);
        _typeDisplay.ForeColor = MidBlue;
        _typeDisplay.AutoSize  = false;
        _typeDisplay.Width     = 300;
        _typeDisplay.Height    = 28;
        _typeDisplay.TextAlign = ContentAlignment.MiddleLeft;
        UpdateTypeDisplay();
        var typeHint = new Label
        {
            Text      = "  (Space = cycle  AL → ML → MED → FL)",
            Font      = new Font("Arial", 8f),
            ForeColor = Color.Gray,
            AutoSize  = true,
        };
        var typeRow = new FlowLayoutPanel
        {
            Dock      = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize  = true,
            Height    = 32,
            WrapContents = false
        };
        typeRow.Controls.AddRange(new Control[] { _typeDisplay, typeHint });
        table.Controls.Add(typeRow, 1, 3);

        // Row 4: Notes
        table.Controls.Add(MakeLabel("Notes :"), 0, 4);
        _txtNotes.Font        = new Font("Consolas", 10f);
        _txtNotes.BackColor   = CreamInput;
        _txtNotes.BorderStyle = BorderStyle.FixedSingle;
        _txtNotes.Width       = 420;
        _txtNotes.MaxLength   = 255;
        _txtNotes.PlaceholderText = "Optional — reason or reference";
        table.Controls.Add(Wrap(_txtNotes), 1, 4);

        // Row 5: spacer
        table.Controls.Add(new Label { Height = 16, Dock = DockStyle.Fill }, 0, 5);

        ContentPanel.Controls.Add(table);

        // ── Preview / result panel ─────────────────────────────────────────
        _previewPanel.Dock      = DockStyle.Top;
        _previewPanel.Height    = 64;
        _previewPanel.BackColor = Color.FromArgb(232, 248, 232);
        _previewPanel.BorderStyle = BorderStyle.FixedSingle;
        _previewPanel.Padding   = new Padding(16, 8, 16, 8);
        _previewPanel.Margin    = new Padding(0, 12, 0, 0);

        _previewLabel.Dock      = DockStyle.Fill;
        _previewLabel.Font      = new Font("Consolas", 9f);
        _previewLabel.ForeColor = Color.FromArgb(21, 87, 36);
        _previewLabel.TextAlign = ContentAlignment.MiddleLeft;
        _previewPanel.Controls.Add(_previewLabel);
        ContentPanel.Controls.Add(_previewPanel);
    }

    private void RegisterFKeys()
    {
        AddFKey("Esc",   "Back (no save)", onClick: Close);
        AddFKey("F5",    "Apply",          onClick: ApplyLeave);
        AddFKey("Space", "Cycle Type",     onClick: CycleType);
    }

    // ══════════════════════════════════════════════════════════════════════
    // EMPLOYEE LOOKUP
    // ══════════════════════════════════════════════════════════════════════

    private void EmpTextChanged(object? sender, EventArgs e)
    {
        _selectedEmployee = null;
        _empResolved.Text = "";

        var q = _txtEmployee.Text.Trim().ToLowerInvariant();
        if (q.Length < 1) { _empDropdown.Visible = false; return; }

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
        if (e.KeyCode == Keys.Escape) { _empDropdown.Visible = false; }
        if (e.KeyCode == Keys.Enter  && _empDropdown.Visible && _empDropdown.SelectedIndex >= 0)
        {
            SelectEmployeeFromDropdown();
            e.Handled = true;
        }
    }

    private void DropdownKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return)
        {
            SelectEmployeeFromDropdown();
            e.Handled = true;
        }
        if (e.KeyCode == Keys.Escape)
        {
            _empDropdown.Visible = false;
            _txtEmployee.Focus();
            e.Handled = true;
        }
    }

    private void SelectEmployeeFromDropdown()
    {
        if (_empDropdown.Tag is not List<Employee> matches) return;
        if (_empDropdown.SelectedIndex < 0 && matches.Count == 1)
            _empDropdown.SelectedIndex = 0;
        if (_empDropdown.SelectedIndex < 0) return;

        _selectedEmployee    = matches[_empDropdown.SelectedIndex];
        _txtEmployee.Text    = _selectedEmployee.EmpCode;
        _empResolved.Text    = $"✔  {_selectedEmployee.FullName}  |  Start: {_selectedEmployee.EmploymentStartDate:dd-MM-yyyy}" +
                               (_selectedEmployee.EmploymentEndDate.HasValue
                                   ? $"  End: {_selectedEmployee.EmploymentEndDate:dd-MM-yyyy}"
                                   : "");
        _empDropdown.Visible = false;
        _txtFrom.Focus();
    }

    private void HideDropdownDelayed()
    {
        // Small delay so click on dropdown registers before it hides
        Task.Delay(150).ContinueWith(_ =>
        {
            Invoke(() => { if (_empDropdown.Focused == false) _empDropdown.Visible = false; });
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    // TYPE CYCLING (Space bar)
    // ══════════════════════════════════════════════════════════════════════

    private void CycleType()
    {
        _typeIndex = (_typeIndex + 1) % _typeCycle.Length;
        UpdateTypeDisplay();
        SetStatus($"Type → {PlannedLeaveService.TypeLabels[CurrentType]}");
    }

    private void UpdateTypeDisplay()
    {
        _typeDisplay.Text = PlannedLeaveService.TypeLabels[CurrentType];
        _typeDisplay.ForeColor = CurrentType switch
        {
            AttendanceStatus.AL  => MidBlue,
            AttendanceStatus.ML  => Color.FromArgb(130, 60, 130),
            AttendanceStatus.MED => Color.FromArgb(160, 80, 0),
            AttendanceStatus.FL  => Color.FromArgb(0, 110, 80),
            _                   => MidBlue
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5:
                ApplyLeave();
                return true;

            case Keys.Escape:
                Close();
                return true;

            // Space cycles the leave type only when NOT in a text field
            case Keys.Space when ActiveControl != _txtEmployee
                              && ActiveControl != _txtNotes
                              && ActiveControl != _txtFrom
                              && ActiveControl != _txtTo:
                CycleType();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ══════════════════════════════════════════════════════════════════════
    // F5 — APPLY
    // ══════════════════════════════════════════════════════════════════════

    private void ApplyLeave()
    {
        // ── Resolve employee ──────────────────────────────────────────────
        if (_selectedEmployee == null)
        {
            // Try exact emp code match
            var code = _txtEmployee.Text.Trim().ToUpperInvariant();
            _selectedEmployee = _employees.FirstOrDefault(e =>
                e.EmpCode.Equals(code, StringComparison.OrdinalIgnoreCase));

            if (_selectedEmployee == null)
            {
                SetStatus("Employee is required. Type an Emp Code or name and select from the list.", StatusType.Error);
                MarkError(_txtEmployee);
                _txtEmployee.Focus();
                return;
            }
        }
        ClearError(_txtEmployee);

        // ── Parse dates ───────────────────────────────────────────────────
        if (!DateOnly.TryParseExact(_txtFrom.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var from))
        {
            SetStatus("From Date must be DD-MM-YYYY.", StatusType.Error);
            MarkError(_txtFrom);
            _txtFrom.Focus();
            return;
        }
        ClearError(_txtFrom);

        if (!DateOnly.TryParseExact(_txtTo.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out var to))
        {
            SetStatus("To Date must be DD-MM-YYYY.", StatusType.Error);
            MarkError(_txtTo);
            _txtTo.Focus();
            return;
        }
        ClearError(_txtTo);

        if (to < from)
        {
            SetStatus("To Date cannot be before From Date.", StatusType.Error);
            MarkError(_txtTo);
            _txtTo.Focus();
            return;
        }

        // ── Call service ──────────────────────────────────────────────────
        var (applied, skipped, error) = _svc.Apply(
            _selectedEmployee.Id, from, to,
            CurrentType,
            _txtNotes.Text.Trim(),
            _currentUser);

        if (!string.IsNullOrEmpty(error))
        {
            SetStatus(error, StatusType.Error);
            return;
        }

        // ── Success ───────────────────────────────────────────────────────
        var typeShort  = CurrentType.ToString();
        var empCode    = _selectedEmployee.EmpCode;
        var successMsg = $"Applied: {applied} day(s) set to {typeShort} for {empCode} " +
                         $"({from:dd-MM-yyyy} to {to:dd-MM-yyyy})";

        if (skipped > 0)
            successMsg += $" | {skipped} day(s) skipped (outside employment dates)";

        SetStatus(successMsg, StatusType.Success);

        _previewLabel.Text    = "✔  " + successMsg;
        _previewPanel.Visible = true;

        // Reset form for next entry — keep employee and type selected (Tally pattern)
        _txtFrom.Text  = "";
        _txtTo.Text    = "";
        _txtNotes.Text = "";
        _txtFrom.Focus();
    }

    // ══════════════════════════════════════════════════════════════════════
    // VALIDATION HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private void ValidateDateLeave(object? sender, EventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (string.IsNullOrWhiteSpace(tb.Text)) { ClearError(tb); return; }

        if (!DateOnly.TryParseExact(tb.Text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out _))
        {
            SetStatus("Date must be DD-MM-YYYY.", StatusType.Error);
            MarkError(tb);
        }
        else
        {
            ClearError(tb);
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT HELPERS
    // ══════════════════════════════════════════════════════════════════════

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

    private static Panel Wrap(Control ctrl)
    {
        var p = new Panel { Dock = DockStyle.Fill, Height = 36, Padding = new Padding(0, 4, 0, 4) };
        p.Controls.Add(ctrl);
        return p;
    }

    private static void MarkError(Control ctrl)
    {
        ctrl.BackColor = Color.FromArgb(255, 228, 225); // #FFE4E1
    }

    private static void ClearError(Control ctrl)
    {
        ctrl.BackColor = ColorTranslator.FromHtml("#FFFACD");
    }
}
