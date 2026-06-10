using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Export;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Reports › Period Grid
///
/// Per UX Spec §3.7, Blueprint §4.11, §7.3:
///   - From Dt / To Dt header (max 62 days)
///   - Dynamic columns: Code | Name | D-MM-DD ... | TOTAL
///   - Cell codes: PR, PL1 (amber), PL2 (red), AB (red), AL/ML/MED/FL (blue)
///   - Enter on any cell → drill-down to DailyAttendanceForm for that date
///   - F5 = Generate, F6 = Export Excel, F7 = Print, Esc = Back
/// </summary>
public class PeriodGridForm : BaseReportForm
{
    private readonly ReportService _svc;
    private readonly DbConnectionFactory _dbFactory;
    private List<DateOnly> _dates = new();
    private List<(string EmpCode, string FullName)> _emps = new();
    private Dictionary<string, Dictionary<string, string>> _lookup = new(); // [empCode][dateStr] = cellCode
    private DateOnly _fromDate, _toDate;

    // First day-column index (0-based)
    private const int FirstDayCol = 2;

    public PeriodGridForm(DbConnectionFactory factory)
        : base(factory, "REPORTS › PERIOD GRID")
    {
        _dbFactory = factory;
        Text = "Period Grid";

        var repo    = new ReportRepository(factory);
        var balRepo = new AlBalanceRepository(factory);
        var attRepo = new AttendanceRepository(factory);
        var audit   = new AuditRepository(factory);
        _svc = new ReportService(repo, new AlBalanceService(balRepo, attRepo, audit));

        BuildLayout();
        RegisterReportFKeys(hasEnterDrilldown: true);
        SetStatus("Enter From Dt and To Dt (max 62 days), then press F5 to generate.");
        _txtFrom.Focus();
    }

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(0);

        // Legend banner
        var legend = new Label
        {
            Text      = "  PR = present   PL1 = one late flag (amber)   PL2 = two late flags (red)   " +
                        "AB = absent (red)   AL/ML/MED/FL = leave (blue)   Enter = drill-down to date",
            Dock      = DockStyle.Top,
            Height    = 22,
            Font      = new Font("Arial", 7.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(74, 85, 104),
            BackColor = Color.FromArgb(240, 244, 252),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding   = new Padding(8, 0, 0, 0)
        };

        var header = BuildDateRangeHeader(asOfOnly: false);
        ContentPanel.Controls.Add(legend);
        ContentPanel.Controls.Add(header);

        BuildSharedGrid();
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.KeyDown        += Grid_KeyDown;
        _grid.ScrollBars      = ScrollBars.Both;
        ContentPanel.Controls.Add(_grid);
    }

    // ── Generate ──────────────────────────────────────────────────────────

    protected override void OnGenerate()
    {
        if (!TryParseDate(_txtFrom.Text, "From Date", out _fromDate)) return;
        if (!TryParseDate(_txtTo.Text,   "To Date",   out _toDate))   return;

        var (cells, error) = _svc.GetPeriodGrid(_fromDate, _toDate);
        if (cells == null) { SetStatus(error, StatusType.Error); return; }

        // Build lookup: [empCode][date as yyyy-MM-dd] = cellCode
        // BUG 8 FIX: SQLite returns attendance_date as 'YYYY-MM-DD' text.
        // The old code built the lookup with AttDate as-is (YYYY-MM-DD) but then
        // looked it up with d.ToString("dd-MM-yyyy") — a format mismatch that caused
        // every cell to be empty.  Both sides now use yyyy-MM-dd consistently.
        _lookup = cells
            .GroupBy(c => c.EmpCode)
            .ToDictionary(g => g.Key, g =>
                g.ToDictionary(c => c.AttDate, c => c.CellCode));

        _dates = ReportService.DateRange(_fromDate, _toDate).ToList();

        // BUG 8 FIX: build _emps from ALL active employees, not only those that
        // appear in the cells list.  If no attendance was recorded for an employee
        // in the selected period they were previously invisible; now they show as a
        // row of blank cells so the user can see the gap.
        var empRepo = new EmployeeRepository(_dbFactory);
        var allActive = empRepo.GetAll(activeOnly: true)
            .Where(e => e.EmploymentStartDate <= _toDate &&
                        (e.EmploymentEndDate == null || e.EmploymentEndDate >= _fromDate))
            .OrderBy(e => e.EmpCode)
            .ToList();

        // Also honour any employees that appear in cells but might not be active
        // (edge-case: attendance recorded but employee deactivated since).
        var fromCells = cells
            .Select(c => (c.EmpCode, c.FullName))
            .Distinct()
            .Where(t => !allActive.Any(e => e.EmpCode == t.EmpCode));

        _emps = allActive.Select(e => (e.EmpCode, e.FullName))
            .Concat(fromCells)
            .OrderBy(t => t.EmpCode)
            .ToList();

        RebuildColumns();
        PopulateGrid();

        SetStatus(
            $"Period Grid: {_emps.Count} employee(s) | {_dates.Count} day(s) | " +
            "Press Enter on any cell to drill-down to Daily Attendance.",
            StatusType.Success);
        _reportGenerated = true;
    }

    private void RebuildColumns()
    {
        _grid.Columns.Clear();

        void Add(string name, string hdr, int w,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = hdr, Width = w,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = align, Padding = new Padding(2, 1, 2, 1) }
            });
        }

        Add("Code", "Code",  80);
        Add("Name", "Name", 160);

        foreach (var d in _dates)
            Add(d.ToString("dd-MM-yyyy"), d.ToString("dd-MM"), 46,
                DataGridViewContentAlignment.MiddleCenter);

        Add("TOTAL", "TOTAL", 54, DataGridViewContentAlignment.MiddleCenter);

        // Compact header height to allow readable columns
        _grid.ColumnHeadersHeight = 46;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.Columns["Name"].AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
    }

    private void PopulateGrid()
    {
        _grid.Rows.Clear();

        foreach (var (empCode, fullName) in _emps)
        {
            var values = new List<object> { empCode, fullName };
            int total  = 0;

            var empLookup = _lookup.GetValueOrDefault(empCode) ?? new();
            foreach (var d in _dates)
            {
                // BUG 8 FIX: use yyyy-MM-dd to match the key format stored in _lookup
                // (SQLite returns dates as YYYY-MM-DD text).  The old code used
                // d.ToString("dd-MM-yyyy") which never matched any key → all blank cells.
                string code = empLookup.GetValueOrDefault(d.ToString("yyyy-MM-dd"), "");
                values.Add(code);
                if (!string.IsNullOrEmpty(code)) total++;
            }
            values.Add(total);

            int idx = _grid.Rows.Add(values.ToArray());
            _grid.Rows[idx].Tag = empCode;
        }
    }

    // ── Cell formatting ───────────────────────────────────────────────────

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < FirstDayCol) return;
        int lastCol = _grid.Columns.Count - 1;
        if (e.ColumnIndex >= lastCol) return; // TOTAL column — no colour coding

        bool sel  = _grid.Rows[e.RowIndex].Selected;
        var  code = e.Value?.ToString() ?? "";

        if (sel) return;

        // Alternating row tint for non-day columns via row-level event would flicker,
        // so apply a subtle background for even rows here too.
        if (e.RowIndex % 2 == 1 && string.IsNullOrEmpty(code))
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        switch (code)
        {
            case "PL1":
                e.CellStyle.ForeColor       = Color.FromArgb(133, 100, 4);
                e.CellStyle.BackColor       = Color.FromArgb(255, 243, 205);
                e.CellStyle.Font            = new Font("Consolas", 9f, FontStyle.Bold);
                e.FormattingApplied         = true;
                break;
            case "PL2":
                e.CellStyle.ForeColor       = ErrorRed;
                e.CellStyle.BackColor       = Color.FromArgb(255, 228, 225);
                e.CellStyle.Font            = new Font("Consolas", 9f, FontStyle.Bold);
                e.FormattingApplied         = true;
                break;
            case "AB":
                e.CellStyle.ForeColor       = ErrorRed;
                e.CellStyle.Font            = new Font("Consolas", 9f, FontStyle.Bold);
                e.FormattingApplied         = true;
                break;
            case "AL": case "ML": case "MED": case "FL":
                e.CellStyle.ForeColor       = MidBlue;
                e.FormattingApplied         = true;
                break;
        }
    }

    // ── Enter → drill-down ────────────────────────────────────────────────

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return)
        {
            DrillDown();
            e.Handled = true;
        }
    }

    private void DrillDown()
    {
        if (_grid.CurrentCell == null || _grid.CurrentCell.ColumnIndex < FirstDayCol) return;
        int lastCol = _grid.Columns.Count - 1;
        if (_grid.CurrentCell.ColumnIndex >= lastCol) return;

        string colName = _grid.Columns[_grid.CurrentCell.ColumnIndex].Name;
        // BUG 8 FIX: column Names are stored as "dd-MM-yyyy"; use TryParseExact so
        // the format is unambiguous (TryParse with default culture could misinterpret).
        if (!DateOnly.TryParseExact(colName, "dd-MM-yyyy",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date)) return;

        using var frm = new DailyAttendanceForm(_dbFactory, date);
        frm.ShowDialog(this);
    }

    // ── Export ────────────────────────────────────────────────────────────

    protected override void OnExport()
    {
        var cells = _lookup
            .SelectMany(kvp => kvp.Value.Select(cell =>
                new PeriodGridCell
                {
                    EmpCode  = kvp.Key,
                    FullName = _emps.FirstOrDefault(e => e.EmpCode == kvp.Key).FullName ?? "",
                    // AttDate is already stored as yyyy-MM-dd (the DB format) in _lookup
                    AttDate  = cell.Key,
                    CellCode = cell.Value
                }))
            .ToList();

        ExportToExcel(
            () => ExcelExporter.ExportPeriodGrid(cells, _fromDate, _toDate),
            $"PeriodGrid_{_fromDate:yyyyMMdd}_{_toDate:yyyyMMdd}.xlsx");
    }

    // ── Print ─────────────────────────────────────────────────────────────

    protected override void OnPrint()
    {
        // Print each employee as one line with day codes space-separated
        var lines = new List<string>
        {
            "PERIOD GRID REPORT",
            $"Period: {_fromDate:dd-MM-yyyy} to {_toDate:dd-MM-yyyy}  |  Generated: {DateTime.Now:dd-MM-yyyy HH:mm}",
            ""
        };

        foreach (var (empCode, fullName) in _emps)
        {
            var empLookup = _lookup.GetValueOrDefault(empCode) ?? new();
            var codes = _dates.Select(d =>
            {
                string code = empLookup.GetValueOrDefault(d.ToString("dd-MM-yyyy"), "  ");
                return code.PadLeft(4);
            });
            lines.Add($"{empCode,-8} {fullName,-20} {string.Join(" ", codes)}");
        }

        PrintReport("Period Grid", lines);
    }
}
