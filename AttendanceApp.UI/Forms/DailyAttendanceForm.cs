using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Transactions › Daily Attendance Update
///
/// Per UX Spec §3.2 and Blueprint §4.3:
///   - Defaults to today's date; F2 changes date
///   - Grid shows all active employees for that date
///   - F4  = cycle status (PR→AB→AL→ML→MED→FL; future dates skip PR/AB)
///   - F7  = toggle Late AM  (PR only)
///   - F8  = toggle Late PM  (PR only)
///   - Enter = open inline OT/Notes detail editor
///   - F9 / Ctrl+S = save all rows
///   - Locked date → entire grid greyed, all edit keys disabled
///   - Status cell colours: PR=default, AB=red bold, AL/ML/MED/FL=mid-blue,
///     PL-AM/PM amber; negative balance shown elsewhere
/// </summary>
public class DailyAttendanceForm : BaseAppForm
{
    // ── Services ─────────────────────────────────────────────────────────
    private readonly AttendanceService _svc;
    private readonly string _currentUser;

    // ── State ─────────────────────────────────────────────────────────────
    private DateOnly _currentDate;
    private bool     _isLocked;
    private bool     _isChangingDate;
    private List<AttendanceDayRow> _rows = new();

    // ── Header controls ───────────────────────────────────────────────────
    private readonly Label   _dateLbl       = new();
    private readonly TextBox _dateEdit      = new() { Visible = false };
    private readonly ComboBox _deptFilter   = new();

    // ── Grid ──────────────────────────────────────────────────────────────
    private readonly DataGridView _grid = new();

    // Grid column indices (keep in sync with AddGridColumns())
    private const int ColEmpCode  = 0;
    private const int ColName     = 1;
    private const int ColStatus   = 2;
    private const int ColPlAm     = 3;
    private const int ColPlPm     = 4;
    private const int ColOt       = 5;
    private const int ColNotes    = 6;
    private const int ColEmpId    = 7; // hidden

    // ── Inline detail editor ──────────────────────────────────────────────
    private readonly Panel   _detailPanel   = new() { Visible = false };
    private readonly Label   _detailHeader  = new();
    private readonly TextBox _detailOt      = new();
    private readonly TextBox _detailNotes   = new();

    public DailyAttendanceForm(DbConnectionFactory factory, string currentUser = "admin")
        : this(factory, DateOnly.FromDateTime(DateTime.Today), currentUser) { }

    public DailyAttendanceForm(DbConnectionFactory factory, DateOnly initialDate, string currentUser = "admin")
        : base(factory, "TRANSACTIONS › DAILY ATTENDANCE UPDATE")
    {
        _currentUser = currentUser;
        var attRepo  = new AttendanceRepository(factory);
        var audit    = new AuditRepository(factory);
        _svc         = new AttendanceService(attRepo, audit);
        _currentDate = initialDate;

        Text = "Daily Attendance Update";

        BuildHeader();
        BuildGrid();
        BuildDetailEditor();
        RegisterFKeys();
        LoadDate(_currentDate);
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildHeader()
    {
        var header = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 36,
            BackColor = NearWhite,
            Padding   = new Padding(8, 4, 8, 4)
        };

        // Date label / edit toggle
        _dateLbl.Text      = "";
        _dateLbl.Font      = new Font("Consolas", 10f, FontStyle.Bold);
        _dateLbl.ForeColor = NavyBlue;
        _dateLbl.AutoSize  = false;
        _dateLbl.Width     = 200;
        _dateLbl.Dock      = DockStyle.Left;
        _dateLbl.TextAlign = ContentAlignment.MiddleLeft;
        _dateLbl.Cursor    = Cursors.Hand;
        _dateLbl.Click     += (_, _) => StartDateChange();

        _dateEdit.Font      = new Font("Consolas", 10f);
        _dateEdit.BackColor = CreamInput;
        _dateEdit.Width     = 120;
        _dateEdit.Dock      = DockStyle.Left;
        _dateEdit.Visible   = false;
        _dateEdit.KeyDown   += DateEdit_KeyDown;

        var f2hint = new Label
        {
            Text      = "  F2=Change Date",
            Font      = new Font("Arial", 8f),
            ForeColor = Color.Gray,
            AutoSize  = false,
            Width     = 120,
            Dock      = DockStyle.Left,
            TextAlign = ContentAlignment.MiddleLeft
        };

        // Department filter
        var deptLbl = new Label
        {
            Text      = "Dept:",
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(74, 85, 104),
            AutoSize  = false,
            Width     = 40,
            Dock      = DockStyle.Left,
            TextAlign = ContentAlignment.MiddleRight,
            Padding   = new Padding(16, 0, 4, 0)
        };

        _deptFilter.Dock          = DockStyle.Left;
        _deptFilter.Width         = 120;
        _deptFilter.Font          = new Font("Consolas", 9f);
        _deptFilter.DropDownStyle = ComboBoxStyle.DropDownList;
        _deptFilter.Items.Add("All");
        _deptFilter.SelectedIndex = 0;
        _deptFilter.SelectedIndexChanged += (_, _) => RefreshGridRows();

        header.Controls.AddRange(new Control[]
            { _deptFilter, deptLbl, f2hint, _dateEdit, _dateLbl });

        ContentPanel.Controls.Add(header);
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
        _grid.ColumnHeadersHeight   = 28;

        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(4, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;

        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

        AddGridColumns();

        _grid.CellFormatting += Grid_CellFormatting;
        _grid.KeyDown        += Grid_KeyDown;
        // BUG 7b FIX: suppress DataGridView type-mismatch errors caused by
        // SQLite returning INTEGER (long) for PL-AM / PL-PM boolean columns.
        _grid.DataError      += (_, e) => e.ThrowException = false;

        ContentPanel.Controls.Add(_grid);
    }

    private void AddGridColumns()
    {
        void Col(string name, string header, int width, bool fill = false,
                 DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            var c = new DataGridViewTextBoxColumn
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
            };
            _grid.Columns.Add(c);
        }

        Col("EmpCode",  "Emp Code",  80);
        Col("Name",     "Name",      200, fill: true);
        Col("Status",   "Status",    70,  align: DataGridViewContentAlignment.MiddleCenter);
        Col("PlAm",     "PL-AM",     55,  align: DataGridViewContentAlignment.MiddleCenter);
        Col("PlPm",     "PL-PM",     55,  align: DataGridViewContentAlignment.MiddleCenter);
        Col("OtHrs",    "OT (Hrs)",  70,  align: DataGridViewContentAlignment.MiddleCenter);
        Col("Notes",    "Notes",     200, fill: true);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "EmpId", Visible = false });
    }

    private void BuildDetailEditor()
    {
        _detailPanel.Dock      = DockStyle.Bottom;
        _detailPanel.Height    = 100;
        _detailPanel.BackColor = Color.FromArgb(240, 244, 248);
        _detailPanel.Padding   = new Padding(16, 8, 16, 8);
        _detailPanel.BorderStyle = BorderStyle.FixedSingle;

        _detailHeader.Dock      = DockStyle.Top;
        _detailHeader.Height    = 22;
        _detailHeader.Font      = new Font("Consolas", 9f, FontStyle.Bold);
        _detailHeader.ForeColor = NavyBlue;

        var fields = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            ColumnCount = 4,
            RowCount    = 1,
            Height      = 32
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var otLbl = MakeDetailLabel("OT Hours:");
        _detailOt.Width     = 50;
        _detailOt.Font      = new Font("Consolas", 9f);
        _detailOt.BackColor = CreamInput;
        _detailOt.MaxLength = 1;

        var notesLbl = MakeDetailLabel("Notes:");
        _detailNotes.Width   = 400;
        _detailNotes.Font    = new Font("Consolas", 9f);
        _detailNotes.BackColor = CreamInput;
        _detailNotes.MaxLength = 255;

        fields.Controls.Add(otLbl,      0, 0);
        fields.Controls.Add(_detailOt,  1, 0);
        fields.Controls.Add(notesLbl,   2, 0);
        fields.Controls.Add(_detailNotes, 3, 0);

        var hint = new Label
        {
            Dock      = DockStyle.Bottom,
            Height    = 18,
            Text      = "Enter = close & return to grid  |  Esc = cancel",
            Font      = new Font("Arial", 8f),
            ForeColor = Color.Gray
        };

        _detailOt.KeyDown    += DetailEditor_KeyDown;
        _detailNotes.KeyDown += DetailEditor_KeyDown;

        _detailPanel.Controls.Add(fields);
        _detailPanel.Controls.Add(_detailHeader);
        _detailPanel.Controls.Add(hint);

        ContentPanel.Controls.Add(_detailPanel);
    }

    private void RegisterFKeys()
    {
        AddFKey("Esc",    "Back to Menu",   onClick: Close);
        AddFKey("F9",     "Save",           onClick: SaveAll);
        AddFKey("F4",     "Cycle Status",   onClick: CycleStatus);
        AddFKey("F2",     "Change Date",    onClick: StartDateChange);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA LOADING
    // ══════════════════════════════════════════════════════════════════════

    private void LoadDate(DateOnly date)
    {
        _currentDate = date;
        _isLocked    = _svc.IsDateLocked(date);
        _rows        = _svc.GetForDate(date).ToList();

        // Populate dept filter
        var depts = _rows.Select(r => r.Department).Where(d => !string.IsNullOrEmpty(d)).Distinct().OrderBy(d => d).ToList();
        _deptFilter.Items.Clear();
        _deptFilter.Items.Add("All");
        foreach (var d in depts) _deptFilter.Items.Add(d);
        _deptFilter.SelectedIndex = 0;

        UpdateDateDisplay();
        RefreshGridRows();
        ApplyLockedStyle();
    }

    private void RefreshGridRows()
    {
        var deptFilter = _deptFilter.SelectedItem?.ToString();
        _grid.Rows.Clear();

        foreach (var row in _rows)
        {
            if (!row.IsEmployedOn(_currentDate)) continue;
            if (deptFilter != "All" && row.Department != deptFilter) continue;

            var gridRow = _grid.Rows[_grid.Rows.Add(
                row.EmpCode,
                row.FullName,
                row.Status.ToString(),
                // BUG 7b FIX: convert to string — SQLite returns INTEGER as long,
                // which causes FormatException in DataGridViewTextBoxColumn formatting.
                row.LateAm.ToString(),
                row.LatePm.ToString(),
                row.OvertimeHours,
                row.Notes,
                row.EmployeeId
            )];

            gridRow.Tag = row; // store the model on the row
        }

        var total  = _grid.Rows.Count;
        var locked = _isLocked ? " | LOCKED PERIOD" : "";
        SetStatus($"Date: {_currentDate:dd-MM-yyyy} | {total} employee(s){locked} | F4=Status  F7=Late AM  F8=Late PM  Enter=Detail  F9=Save",
            _isLocked ? StatusType.Locked : StatusType.Info);

        if (total > 0) _grid.Rows[0].Selected = true;
        _grid.Focus();
    }

    private void UpdateDateDisplay()
    {
        _dateLbl.Text = $"Date: {_currentDate:dd-MM-yyyy}  ({_currentDate:ddd})";
    }

    // ══════════════════════════════════════════════════════════════════════
    // CELL FORMATTING — status colours per UX spec
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var gridRow = _grid.Rows[e.RowIndex];
        var row     = gridRow.Tag as AttendanceDayRow;
        if (row == null) return;

        // Locked period — everything grey
        if (_isLocked)
        {
            e.CellStyle.ForeColor  = Color.Gray;
            e.CellStyle.BackColor  = Color.FromArgb(232, 232, 232);
            return;
        }

        // Alternating row tint (non-selected)
        if (!gridRow.Selected && e.ColumnIndex != ColStatus)
        {
            e.CellStyle.BackColor = e.RowIndex % 2 == 1
                ? Color.FromArgb(214, 228, 240)  // #D6E4F0
                : Color.White;
        }

        // Status column colour coding
        if (e.ColumnIndex == ColStatus)
        {
            (e.CellStyle.ForeColor, e.CellStyle.Font, e.CellStyle.BackColor) = row.Status switch
            {
                AttendanceStatus.PR  => (Color.Black,   new Font("Consolas", 9f), gridRow.Selected ? GoldAccent : Color.White),
                AttendanceStatus.AB  => (Color.FromArgb(139, 0, 0), new Font("Consolas", 9f, FontStyle.Bold), Color.FromArgb(255, 228, 225)),
                AttendanceStatus.AL  => (MidBlue,       new Font("Consolas", 9f), gridRow.Selected ? GoldAccent : Color.White),
                AttendanceStatus.ML  => (MidBlue,       new Font("Consolas", 9f), gridRow.Selected ? GoldAccent : Color.White),
                AttendanceStatus.MED => (MidBlue,       new Font("Consolas", 9f), gridRow.Selected ? GoldAccent : Color.White),
                AttendanceStatus.FL  => (MidBlue,       new Font("Consolas", 9f), gridRow.Selected ? GoldAccent : Color.White),
                _                   => (Color.Black,   new Font("Consolas", 9f), Color.White)
            };
            e.FormattingApplied = true;
        }

        // PL-AM / PL-PM — amber on cream for any 1 value
        // BUG 7b FIX: read from cell value (string) rather than row field to avoid
        // long/int type mismatch after SQLite mapping.
        bool lateAmOn = e.ColumnIndex == ColPlAm &&
                        (e.Value?.ToString() == "1" || row.LateAm == 1);
        bool latePmOn = e.ColumnIndex == ColPlPm &&
                        (e.Value?.ToString() == "1" || row.LatePm == 1);

        if (lateAmOn || latePmOn)
        {
            e.CellStyle.ForeColor  = Color.FromArgb(133, 100, 4);   // amber text
            e.CellStyle.BackColor  = Color.FromArgb(255, 243, 205); // #FFF3CD
            e.FormattingApplied    = true;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD HANDLING
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_isChangingDate)
            return base.ProcessCmdKey(ref msg, keyData);

        switch (keyData)
        {
            case Keys.F2:
                StartDateChange();
                return true;

            case Keys.F4 when !_isLocked:
                CycleStatus();
                return true;

            case Keys.F7 when !_isLocked:
                ToggleLateAm();
                return true;

            case Keys.F8 when !_isLocked:
                ToggleLatePm();
                return true;

            case Keys.F9 when !_isLocked:
            case Keys.Control | Keys.S when !_isLocked:
                SaveAll();
                return true;

            case Keys.Escape:
                if (_detailPanel.Visible) CloseDetailEditor(save: false);
                else Close();
                return true;

            case Keys.Enter when !_isLocked && !_detailPanel.Visible:
                OpenDetailEditor();
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        // Suppress Enter default DataGridView behaviour (prevents row editing)
        if (e.KeyCode == Keys.Enter) e.Handled = true;
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATE CHANGE (F2)
    // ══════════════════════════════════════════════════════════════════════

    private void StartDateChange()
    {
        _isChangingDate    = true;
        _dateEdit.Text     = _currentDate.ToString("dd-MM-yyyy");
        _dateLbl.Visible   = false;
        _dateEdit.Visible  = true;
        _dateEdit.Focus();
        _dateEdit.SelectAll();
        SetStatus("Type new date (DD-MM-YYYY) and press Enter, or Esc to cancel.");
    }

    private void DateEdit_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            if (DateOnly.TryParseExact(_dateEdit.Text, "dd-MM-yyyy",
                null, System.Globalization.DateTimeStyles.None, out var newDate))
            {
                CommitDateChange(newDate);
            }
            else
            {
                SetStatus("Invalid date format. Use DD-MM-YYYY.", StatusType.Error);
            }
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            CancelDateChange();
            e.Handled = true;
        }
    }

    private void CommitDateChange(DateOnly date)
    {
        _isChangingDate   = false;
        _dateEdit.Visible = false;
        _dateLbl.Visible  = true;
        LoadDate(date);
    }

    private void CancelDateChange()
    {
        _isChangingDate   = false;
        _dateEdit.Visible = false;
        _dateLbl.Visible  = true;
        SetStatus("Date change cancelled.");
    }

    // ══════════════════════════════════════════════════════════════════════
    // STATUS CYCLE (F4)
    // ══════════════════════════════════════════════════════════════════════

    private void CycleStatus()
    {
        var (row, gridRow) = GetSelected();
        if (row == null || gridRow == null) return;

        row.StatusText = AttendanceService.CycleStatus(row.Status, _currentDate).ToString();

        // Clear PL and OT if no longer PR
        if (row.Status != AttendanceStatus.PR)
        {
            row.LateAm = 0; row.LatePm = 0; row.OvertimeHours = 0;
            gridRow.Cells[ColPlAm].Value = 0;
            gridRow.Cells[ColPlPm].Value = 0;
            gridRow.Cells[ColOt].Value   = 0;
        }

        gridRow.Cells[ColStatus].Value = row.Status.ToString();
        _grid.InvalidateRow(gridRow.Index);
        SetStatus($"{row.EmpCode}: status → {row.Status}");
    }

    // ══════════════════════════════════════════════════════════════════════
    // LATE AM / PM TOGGLE (F7 / F8)
    // ══════════════════════════════════════════════════════════════════════

    private void ToggleLateAm()
    {
        var (row, gridRow) = GetSelected();
        if (row == null || gridRow == null) return;

        if (row.Status != AttendanceStatus.PR)
        {
            SetStatus("Late AM can only be set on PR (Present) rows.", StatusType.Warning);
            return;
        }

        row.LateAm = row.LateAm == 1 ? 0 : 1;
        gridRow.Cells[ColPlAm].Value = row.LateAm;
        _grid.InvalidateRow(gridRow.Index);
        SetStatus($"{row.EmpCode}: Late AM → {(row.LateAm == 1 ? "YES" : "NO")}");
    }

    private void ToggleLatePm()
    {
        var (row, gridRow) = GetSelected();
        if (row == null || gridRow == null) return;

        if (row.Status != AttendanceStatus.PR)
        {
            SetStatus("Late PM can only be set on PR (Present) rows.", StatusType.Warning);
            return;
        }

        row.LatePm = row.LatePm == 1 ? 0 : 1;
        gridRow.Cells[ColPlPm].Value = row.LatePm;
        _grid.InvalidateRow(gridRow.Index);
        SetStatus($"{row.EmpCode}: Late PM → {(row.LatePm == 1 ? "YES" : "NO")}");
    }

    // ══════════════════════════════════════════════════════════════════════
    // DETAIL EDITOR (Enter)
    // ══════════════════════════════════════════════════════════════════════

    private void OpenDetailEditor()
    {
        var (row, _) = GetSelected();
        if (row == null) return;

        _detailHeader.Text = $"DETAIL EDITOR — {row.EmpCode} {row.FullName}  |  {_currentDate:dd-MM-yyyy}";

        var isPr = row.Status == AttendanceStatus.PR;
        _detailOt.Text    = row.OvertimeHours.ToString();
        _detailOt.Enabled = isPr;
        _detailOt.BackColor = isPr ? CreamInput : Color.FromArgb(214, 228, 240);

        _detailNotes.Text = row.Notes ?? "";

        _detailPanel.Visible = true;
        _detailNotes.Focus();
    }

    private void CloseDetailEditor(bool save)
    {
        if (save)
        {
            var (row, gridRow) = GetSelected();
            if (row != null && gridRow != null)
            {
                // Validate OT
                if (!int.TryParse(_detailOt.Text, out int ot) || ot < 0 || ot > 8)
                {
                    SetStatus("Error: OT cannot exceed 8 hours (must be 0–8).", StatusType.Error);
                    _detailOt.Focus();
                    return;
                }

                if (row.Status != AttendanceStatus.PR) ot = 0;

                row.OvertimeHours = ot;
                row.Notes         = _detailNotes.Text.Trim();

                gridRow.Cells[ColOt].Value    = ot;
                gridRow.Cells[ColNotes].Value = row.Notes;
                _grid.InvalidateRow(gridRow.Index);
            }
        }

        _detailPanel.Visible = false;
        _grid.Focus();
    }

    private void DetailEditor_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)    { CloseDetailEditor(save: true);  e.Handled = true; }
        if (e.KeyCode == Keys.Escape)   { CloseDetailEditor(save: false); e.Handled = true; }
    }

    // ══════════════════════════════════════════════════════════════════════
    // SAVE (F9 / Ctrl+S)
    // ══════════════════════════════════════════════════════════════════════

    private void SaveAll()
    {
        // Sync grid display back into _rows (in case user edited OT inline)
        SyncGridToRows();

        var (saved, error) = _svc.SaveDay(_currentDate, _rows, _currentUser);

        if (!string.IsNullOrEmpty(error))
        {
            SetStatus(error, StatusType.Error);
            return;
        }

        SetStatus($"Saved: {saved} updated", StatusType.Success);
        // Reload to reflect any DB-side computed values
        LoadDate(_currentDate);
    }

    private void SyncGridToRows()
    {
        // The _rows list is kept in sync live via F4/F7/F8 and the detail editor.
        // This pass syncs any values that might have been missed (defensive).
        foreach (DataGridViewRow gridRow in _grid.Rows)
        {
            if (gridRow.Tag is not AttendanceDayRow row) continue;

            if (Enum.TryParse<AttendanceStatus>(gridRow.Cells[ColStatus].Value?.ToString(), out var s))
                row.StatusText = s.ToString();

            if (int.TryParse(gridRow.Cells[ColPlAm].Value?.ToString(), out var am)) row.LateAm = am;
            if (int.TryParse(gridRow.Cells[ColPlPm].Value?.ToString(), out var pm)) row.LatePm = pm;
            if (int.TryParse(gridRow.Cells[ColOt].Value?.ToString(), out var ot))   row.OvertimeHours = ot;
            row.Notes = gridRow.Cells[ColNotes].Value?.ToString() ?? "";
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // LOCKED PERIOD STYLING
    // ══════════════════════════════════════════════════════════════════════

    private void ApplyLockedStyle()
    {
        if (_isLocked)
        {
            SetStatus("LOCKED PERIOD — edits not allowed", StatusType.Locked);
            _grid.DefaultCellStyle.BackColor  = Color.FromArgb(232, 232, 232);
            _grid.DefaultCellStyle.ForeColor  = Color.Gray;
        }
        else
        {
            _grid.DefaultCellStyle.BackColor  = Color.White;
            _grid.DefaultCellStyle.ForeColor  = Color.Black;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private (AttendanceDayRow? row, DataGridViewRow? gridRow) GetSelected()
    {
        if (_grid.SelectedRows.Count == 0) return (null, null);
        var gridRow = _grid.SelectedRows[0];
        return (gridRow.Tag as AttendanceDayRow, gridRow);
    }

    private static Label MakeDetailLabel(string text) => new()
    {
        Text      = text,
        Font      = new Font("Arial", 9f, FontStyle.Bold),
        ForeColor = Color.FromArgb(74, 85, 104),
        AutoSize  = false,
        Width     = 70,
        Height    = 24,
        TextAlign = ContentAlignment.MiddleRight
    };
}
