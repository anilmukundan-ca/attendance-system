using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Export;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Reports › Payroll Summary
///
/// Per UX Spec §3.6, Blueprint §4.10, §7.2:
///   - From Dt / To Dt header
///   - Grid: Code | Name | Dept | PR | AB | AL | ML | MED | FL | Total PL | OT Hrs
///   - Bold TOTALS row at bottom
///   - F5 = Generate, F6 = Export Excel, F7 = Print, Esc = Back
/// </summary>
public class PayrollSummaryForm : BaseReportForm
{
    private readonly ReportService _svc;
    private List<PayrollSummaryRow> _rows = new();
    private DateOnly _fromDate, _toDate;

    // Column indices
    private const int ColCode  = 0;
    private const int ColName  = 1;
    private const int ColDept  = 2;
    private const int ColPR    = 3;
    private const int ColAB    = 4;
    private const int ColAL    = 5;
    private const int ColML    = 6;
    private const int ColMED   = 7;
    private const int ColFL    = 8;
    private const int ColPL    = 9;
    private const int ColOT    = 10;

    public PayrollSummaryForm(DbConnectionFactory factory)
        : base(factory, "REPORTS › PAYROLL SUMMARY")
    {
        Text = "Payroll Summary";
        var repo    = new ReportRepository(factory);
        var balRepo = new AlBalanceRepository(factory);
        var attRepo = new AttendanceRepository(factory);
        var audit   = new AuditRepository(factory);
        _svc = new ReportService(repo, new AlBalanceService(balRepo, attRepo, audit));

        BuildLayout();
        RegisterReportFKeys();
        SetStatus("Enter From Dt and To Dt, then press F5 to generate.");
        _txtFrom.Focus();
    }

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(0);

        // Header strip — fixed height, docked to top
        var header = BuildDateRangeHeader(asOfOnly: false);
        header.Dock = DockStyle.Top;
        ContentPanel.Controls.Add(header);

        // Grid fills remaining space below the header
        BuildSharedGrid();
        _grid.Dock = DockStyle.Fill;
        AddColumns();
        _grid.CellFormatting += Grid_CellFormatting;
        _grid.DataError      += (s, e) => e.ThrowException = false;

        // Add grid BEFORE header so DockStyle.Fill works correctly
        ContentPanel.Controls.Add(_grid);
        ContentPanel.Controls.Add(header);
    }

    private void AddColumns()
    {
        void Col(string name, string hdr, int w,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleCenter)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = hdr, Width = w,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = align, Padding = new Padding(4, 1, 4, 1)
                }
            });
        }

        Col("Code", "Code",  80,  DataGridViewContentAlignment.MiddleLeft);
        Col("Name", "Name",  180, DataGridViewContentAlignment.MiddleLeft);
        Col("Dept", "Dept",  70,  DataGridViewContentAlignment.MiddleLeft);
        Col("PR",   "PR",    46);
        Col("AB",   "AB",    46);
        Col("AL",   "AL",    46);
        Col("ML",   "ML",    46);
        Col("MED",  "MED",   50);
        Col("FL",   "FL",    46);
        Col("PL",   "Tot PL", 60);
        Col("OT",   "OT Hrs", 60);
        _grid.Columns[ColName].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
    }

    // ── Generate ──────────────────────────────────────────────────────────

    protected override void OnGenerate()
    {
        if (!TryParseDate(_txtFrom.Text, "From Date", out _fromDate)) { MarkField(_txtFrom); return; }
        if (!TryParseDate(_txtTo.Text,   "To Date",   out _toDate))   { MarkField(_txtTo);   return; }
        ClearField(_txtFrom); ClearField(_txtTo);

        var (rows, error) = _svc.GetPayrollSummary(_fromDate, _toDate);
        if (rows == null) { SetStatus(error, StatusType.Error); return; }

        _rows = rows.ToList();
        PopulateGrid();

        SetStatus(
            $"Report generated: {_rows.Count} employee(s) | " +
            $"Period: {_fromDate:dd-MM-yyyy} to {_toDate:dd-MM-yyyy}",
            StatusType.Success);
        _reportGenerated = true;
    }

    private void PopulateGrid()
    {
        _grid.Rows.Clear();

        foreach (var r in _rows)
        {
            _grid.Rows.Add(
                r.EmpCode, r.FullName, r.Department,
                (int)r.PresentDays, (int)r.AbsentDays, (int)r.AlDays,
                (int)r.MlDays, (int)r.MedDays, (int)r.FlDays,
                (int)r.TotalPl, (int)r.OvertimeHours);
            _grid.Rows[^1].Tag = r;
        }

        // Totals row
        if (_rows.Count > 0)
        {
            var totRow = _grid.Rows[_grid.Rows.Add(
                "", "TOTALS", "",
                (int)_rows.Sum(r => r.PresentDays),
                (int)_rows.Sum(r => r.AbsentDays),
                (int)_rows.Sum(r => r.AlDays),
                (int)_rows.Sum(r => r.MlDays),
                (int)_rows.Sum(r => r.MedDays),
                (int)_rows.Sum(r => r.FlDays),
                (int)_rows.Sum(r => r.TotalPl),
                (int)_rows.Sum(r => r.OvertimeHours))];

            totRow.Tag = "TOTALS";
            totRow.DefaultCellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            totRow.DefaultCellStyle.BackColor = Color.FromArgb(255, 243, 205);
        }
    }

    // ── Cell formatting ───────────────────────────────────────────────────

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex];
        if (row.Tag is string) return; // totals row has its own style
        var r   = row.Tag as PayrollSummaryRow;
        if (r == null) return;

        bool sel = row.Selected;
        if (!sel && e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        if (!sel && e.ColumnIndex == ColAB && r.AbsentDays > 0)
        {
            e.CellStyle.ForeColor = ErrorRed;
            e.CellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            e.FormattingApplied   = true;
        }
        if (!sel && e.ColumnIndex >= ColAL && e.ColumnIndex <= ColFL)
        {
            long val = e.ColumnIndex switch
            {
                ColAL  => r.AlDays,  ColML  => r.MlDays,
                ColMED => r.MedDays, ColFL  => r.FlDays,
                _ => 0
            };
            if (val > 0) { e.CellStyle.ForeColor = MidBlue; e.FormattingApplied = true; }
        }
    }

    // ── Export ────────────────────────────────────────────────────────────

    protected override void OnExport() =>
        ExportToExcel(
            () => ExcelExporter.ExportPayrollSummary(_rows, _fromDate, _toDate),
            $"PayrollSummary_{_fromDate:yyyyMMdd}_{_toDate:yyyyMMdd}.xlsx");

    // ── Print ─────────────────────────────────────────────────────────────

    protected override void OnPrint()
    {
        var lines = new List<string>
        {
            $"PAYROLL SUMMARY REPORT",
            $"Period: {_fromDate:dd-MM-yyyy} to {_toDate:dd-MM-yyyy}",
            $"Generated: {DateTime.Now:dd-MM-yyyy HH:mm}",
            "",
            $"{"Code",-8} {"Name",-22} {"Dept",-6} {"PR",4} {"AB",4} {"AL",4} {"ML",4} {"MED",4} {"FL",4} {"PL",6} {"OT",6}",
            new string('-', 80)
        };
        foreach (var r in _rows)
            lines.Add(
                $"{r.EmpCode,-8} {r.FullName,-22} {r.Department,-6} " +
                $"{r.PresentDays,4} {r.AbsentDays,4} {r.AlDays,4} {r.MlDays,4} " +
                $"{r.MedDays,4} {r.FlDays,4} {r.TotalPl,6} {r.OvertimeHours,6}");

        lines.Add(new string('-', 80));
        lines.Add(
            $"{"TOTALS",-37} " +
            $"{_rows.Sum(r => r.PresentDays),4} {_rows.Sum(r => r.AbsentDays),4} " +
            $"{_rows.Sum(r => r.AlDays),4} {_rows.Sum(r => r.MlDays),4} " +
            $"{_rows.Sum(r => r.MedDays),4} {_rows.Sum(r => r.FlDays),4} " +
            $"{_rows.Sum(r => r.TotalPl),6} {_rows.Sum(r => r.OvertimeHours),6}");

        PrintReport("Payroll Summary", lines);
    }

    private static void MarkField(TextBox tb)  => tb.BackColor = Color.FromArgb(255, 228, 225);
    private static void ClearField(TextBox tb) => tb.BackColor = ColorTranslator.FromHtml("#FFFACD");
}
