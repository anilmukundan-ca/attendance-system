using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Export;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Reports › Annual Leave Balance (As-Of)
///
/// Per UX Spec §3.8, Blueprint §4.12, §7.4:
///   - Single As-Of Date input
///   - Grid: Code | Name | Dept | Opening | Accrued | Adj | Credit Total | Taken | Balance
///   - Negative balances: red bold on pink (#FFE4E1) — warning only, no block
///   - Formula note shown above grid
///   - F5 = Generate, F6 = Export Excel, F7 = Print, Esc = Back
/// </summary>
public class AlBalanceReportForm : BaseReportForm
{
    private readonly ReportService _svc;
    private List<AlBalanceRow> _rows = new();
    private DateOnly _asOf;

    // Column indices
    private const int ColCode    = 0;
    private const int ColName    = 1;
    private const int ColDept    = 2;
    private const int ColOpen    = 3;
    private const int ColAccrue  = 4;
    private const int ColAdj     = 5;
    private const int ColCredit  = 6;
    private const int ColTaken   = 7;
    private const int ColBalance = 8;

    public AlBalanceReportForm(DbConnectionFactory factory)
        : base(factory, "REPORTS › ANNUAL LEAVE BALANCE (AS-OF)")
    {
        Text = "AL Balance Report";
        var repo    = new ReportRepository(factory);
        var balRepo = new AlBalanceRepository(factory);
        var attRepo = new AttendanceRepository(factory);
        var audit   = new AuditRepository(factory);
        _svc = new ReportService(repo, new AlBalanceService(balRepo, attRepo, audit));

        BuildLayout();
        RegisterReportFKeys();
        SetStatus("Enter As of Date, then press F5 to generate.");
        _txtFrom.Focus();
    }

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(0);

        var header = BuildDateRangeHeader(asOfOnly: true);
        ContentPanel.Controls.Add(header);

        // Formula note
        var note = new Label
        {
            Text      = "  Formula: Opening Credit + Accrued (2.5/30 per employed day from opening date) " +
                        "+ Adjustments − Taken.   Negative balances shown in red — warning only.",
            Dock      = DockStyle.Top,
            Height    = 22,
            Font      = new Font("Arial", 7.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(74, 85, 104),
            BackColor = Color.FromArgb(240, 244, 252),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding   = new Padding(8, 0, 0, 0)
        };
        ContentPanel.Controls.Add(note);

        BuildSharedGrid();
        AddColumns();
        _grid.CellFormatting += Grid_CellFormatting;
        ContentPanel.Controls.Add(_grid);
    }

    private void AddColumns()
    {
        void Col(string name, string hdr, int w, bool fill = false,
            DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleRight)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = hdr, Width = w,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = align, Padding = new Padding(4, 1, 4, 1) }
            });
        }

        Col("Code",    "Code",         80,  align: DataGridViewContentAlignment.MiddleLeft);
        Col("Name",    "Name",        180,  fill: true, align: DataGridViewContentAlignment.MiddleLeft);
        Col("Dept",    "Dept",         60,  align: DataGridViewContentAlignment.MiddleLeft);
        Col("Open",    "Opening",      75);
        Col("Accrue",  "Accrued",      75);
        Col("Adj",     "Adj",          65);
        Col("Credit",  "Credit Total", 90);
        Col("Taken",   "Taken",        65);
        Col("Balance", "Balance",      80);
    }

    // ── Generate ──────────────────────────────────────────────────────────

    protected override void OnGenerate()
    {
        if (!TryParseDate(_txtFrom.Text, "As of Date", out _asOf)) return;

        var (rows, error) = _svc.GetAlBalance(_asOf);
        if (rows == null) { SetStatus(error, StatusType.Error); return; }

        _rows = rows.ToList();
        PopulateGrid();

        int negCount = _rows.Count(r => r.IsNegative);
        string negMsg = negCount > 0 ? $" | ⚠ {negCount} negative balance(s)" : "";
        SetStatus(
            $"AL Balance report generated as of {_asOf:yyyy-MM-dd} | {_rows.Count} employee(s){negMsg}",
            negCount > 0 ? StatusType.Warning : StatusType.Success);
        _reportGenerated = true;
    }

    private void PopulateGrid()
    {
        _grid.Rows.Clear();

        foreach (var r in _rows)
        {
            int idx = _grid.Rows.Add(
                r.EmpCode, r.FullName, r.Department,
                $"{r.OpeningCreditDays:F2}",
                $"{r.AccruedCreditDays:F2}",
                $"{r.AdjustmentDays:F2}",
                $"{r.CreditTotal:F2}",
                $"{r.TakenDays:F2}",
                $"{r.Balance:F2}");
            _grid.Rows[idx].Tag = r;
        }
    }

    // ── Cell formatting ───────────────────────────────────────────────────

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex].Tag as AlBalanceRow;
        if (row == null) return;

        bool sel = _grid.Rows[e.RowIndex].Selected;

        if (!sel && e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        // Negative balance — red bold on pink
        if (!sel && e.ColumnIndex == ColBalance && row.IsNegative)
        {
            e.CellStyle.ForeColor = ErrorRed;
            e.CellStyle.BackColor = Color.FromArgb(255, 228, 225);
            e.CellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            e.FormattingApplied   = true;
        }

        // Positive adjustments — mid-blue
        if (!sel && e.ColumnIndex == ColAdj && row.AdjustmentDays > 0)
        {
            e.CellStyle.ForeColor = MidBlue;
            e.FormattingApplied   = true;
        }

        // Taken days > credit total — amber warning
        if (!sel && e.ColumnIndex == ColTaken && row.TakenDays > row.CreditTotal)
        {
            e.CellStyle.ForeColor = Color.FromArgb(133, 100, 4);
            e.FormattingApplied   = true;
        }
    }

    // ── Export ────────────────────────────────────────────────────────────

    protected override void OnExport() =>
        ExportToExcel(
            () => ExcelExporter.ExportAlBalance(_rows, _asOf),
            $"ALBalance_{_asOf:yyyyMMdd}.xlsx");

    // ── Print ─────────────────────────────────────────────────────────────

    protected override void OnPrint()
    {
        var lines = new List<string>
        {
            "ANNUAL LEAVE BALANCE REPORT (AS-OF)",
            $"As of: {_asOf:yyyy-MM-dd}  |  Generated: {DateTime.Now:yyyy-MM-dd HH:mm}",
            "Formula: Opening + Accrued (2.5/30/day) + Adj − Taken",
            "",
            $"{"Code",-8} {"Name",-22} {"Dept",-6} {"Opening",8} {"Accrued",8} {"Adj",7} {"Credit",8} {"Taken",7} {"Balance",8}",
            new string('-', 86)
        };

        foreach (var r in _rows)
        {
            string balStr = r.IsNegative ? $"**{r.Balance:F2}**" : $"{r.Balance:F2}";
            lines.Add(
                $"{r.EmpCode,-8} {r.FullName,-22} {r.Department,-6} " +
                $"{r.OpeningCreditDays,8:F2} {r.AccruedCreditDays,8:F2} " +
                $"{r.AdjustmentDays,7:F2} {r.CreditTotal,8:F2} " +
                $"{r.TakenDays,7:F2} {balStr,8}");
        }

        PrintReport("AL Balance Report", lines);
    }
}
