using ClosedXML.Excel;
using AttendanceApp.Data.Repositories;

namespace AttendanceApp.Export;

/// <summary>
/// Generates .xlsx workbooks for all three report types using ClosedXML.
/// Each method returns a MemoryStream ready for SaveFileDialog write.
/// </summary>
public static class ExcelExporter
{
    // ── Shared colours ────────────────────────────────────────────────────
    private static readonly XLColor Navy       = XLColor.FromHtml("#1B3A6B");
    private static readonly XLColor HeaderFg   = XLColor.White;
    private static readonly XLColor TotalsRow  = XLColor.FromHtml("#FFF3CD");
    private static readonly XLColor NegBalance = XLColor.FromHtml("#FFE4E1");
    private static readonly XLColor AltRow     = XLColor.FromHtml("#D6E4F0");

    // ══════════════════════════════════════════════════════════════════════
    // PAYROLL SUMMARY
    // ══════════════════════════════════════════════════════════════════════

    public static MemoryStream ExportPayrollSummary(
        IReadOnlyList<PayrollSummaryRow> rows,
        DateOnly from, DateOnly to)
    {
        using var wb  = new XLWorkbook();
        var ws = wb.AddWorksheet("Payroll Summary");

        // ── Title ─────────────────────────────────────────────────────────
        ws.Cell(1, 1).Value = "PAYROLL SUMMARY REPORT";
        ws.Cell(1, 1).Style.Font.Bold      = true;
        ws.Cell(1, 1).Style.Font.FontSize  = 13;
        ws.Cell(1, 1).Style.Font.FontColor = Navy;
        ws.Range(1, 1, 1, 11).Merge();

        ws.Cell(2, 1).Value = $"Period: {from:yyyy-MM-dd} to {to:yyyy-MM-dd}  |  " +
                              $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm}";
        ws.Cell(2, 1).Style.Font.Italic   = true;
        ws.Cell(2, 1).Style.Font.FontSize = 9;
        ws.Range(2, 1, 2, 11).Merge();

        // ── Headers ───────────────────────────────────────────────────────
        int headerRow = 4;
        string[] headers = { "Emp Code", "Name", "Dept", "PR", "AB", "AL", "ML", "MED", "FL", "Total PL", "OT Hrs" };
        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(headerRow, c + 1);
            cell.Value = headers[c];
            cell.Style.Fill.BackgroundColor = Navy;
            cell.Style.Font.FontColor       = HeaderFg;
            cell.Style.Font.Bold            = true;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // ── Data rows ─────────────────────────────────────────────────────
        int dataRow = headerRow + 1;
        foreach (var r in rows)
        {
            ws.Cell(dataRow, 1).Value = r.EmpCode;
            ws.Cell(dataRow, 2).Value = r.FullName;
            ws.Cell(dataRow, 3).Value = r.Department;
            ws.Cell(dataRow, 4).Value = r.PresentDays;
            ws.Cell(dataRow, 5).Value = r.AbsentDays;
            ws.Cell(dataRow, 6).Value = r.AlDays;
            ws.Cell(dataRow, 7).Value = r.MlDays;
            ws.Cell(dataRow, 8).Value = r.MedDays;
            ws.Cell(dataRow, 9).Value = r.FlDays;
            ws.Cell(dataRow, 10).Value = r.TotalPl;
            ws.Cell(dataRow, 11).Value = r.OvertimeHours;

            // Alternate row tint
            if (dataRow % 2 == 0)
                ws.Range(dataRow, 1, dataRow, 11).Style.Fill.BackgroundColor = AltRow;

            // Highlight absent days in amber
            if (r.AbsentDays > 0)
                ws.Cell(dataRow, 5).Style.Font.FontColor = XLColor.FromHtml("#856404");

            dataRow++;
        }

        // ── Totals row ────────────────────────────────────────────────────
        int totRow = dataRow;
        ws.Cell(totRow, 2).Value = "TOTALS";
        ws.Cell(totRow, 2).Style.Font.Bold = true;
        for (int c = 4; c <= 11; c++)
        {
            ws.Cell(totRow, c).FormulaA1 =
                $"=SUM({ws.Cell(headerRow + 1, c).Address}:{ws.Cell(totRow - 1, c).Address})";
            ws.Cell(totRow, c).Style.Font.Bold = true;
        }
        ws.Range(totRow, 1, totRow, 11).Style.Fill.BackgroundColor = TotalsRow;

        // ── Formatting ────────────────────────────────────────────────────
        ws.Columns(1, 3).AdjustToContents();
        for (int c = 4; c <= 11; c++)
        {
            ws.Column(c).Width = 8;
            ws.Range(headerRow, c, totRow, c).Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Center;
        }
        ws.SheetView.FreezeRows(headerRow);

        return ToStream(wb);
    }

    // ══════════════════════════════════════════════════════════════════════
    // PERIOD GRID
    // ══════════════════════════════════════════════════════════════════════

    public static MemoryStream ExportPeriodGrid(
        IReadOnlyList<PeriodGridCell> cells,
        DateOnly from, DateOnly to)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Period Grid");

        // Build lookup: [empCode][dateStr] = cellCode
        var lookup = cells
            .GroupBy(c => c.EmpCode)
            .ToDictionary(g => g.Key, g => g.ToDictionary(c => c.AttDate, c => c.CellCode));

        var dates  = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
                               .Select(i => from.AddDays(i))
                               .ToList();
        var emps   = cells.Select(c => (c.EmpCode, c.FullName))
                          .Distinct()
                          .OrderBy(t => t.EmpCode)
                          .ToList();

        // ── Title ─────────────────────────────────────────────────────────
        int totalCols = 3 + dates.Count + 1; // Code + Name + ... + TOTAL
        ws.Cell(1, 1).Value = "PERIOD GRID REPORT";
        ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Cell(1, 1).Style.Font.FontColor = Navy;
        ws.Range(1, 1, 1, totalCols).Merge();

        ws.Cell(2, 1).Value = $"Period: {from:yyyy-MM-dd} to {to:yyyy-MM-dd}  |  Generated: {DateTime.Now:yyyy-MM-dd HH:mm}";
        ws.Cell(2, 1).Style.Font.Italic = true; ws.Cell(2, 1).Style.Font.FontSize = 9;
        ws.Range(2, 1, 2, totalCols).Merge();

        // ── Headers ───────────────────────────────────────────────────────
        int hRow = 4;
        ws.Cell(hRow, 1).Value = "Code";
        ws.Cell(hRow, 2).Value = "Name";
        for (int i = 0; i < dates.Count; i++)
        {
            var cell = ws.Cell(hRow, 3 + i);
            cell.Value = dates[i].ToString("MM-dd");
            cell.Style.Alignment.TextRotation = 90;
        }
        ws.Cell(hRow, 3 + dates.Count).Value = "TOTAL";

        ws.Range(hRow, 1, hRow, totalCols).Style.Fill.BackgroundColor = Navy;
        ws.Range(hRow, 1, hRow, totalCols).Style.Font.FontColor       = HeaderFg;
        ws.Range(hRow, 1, hRow, totalCols).Style.Font.Bold            = true;

        // ── Data rows ─────────────────────────────────────────────────────
        int dRow = hRow + 1;
        foreach (var (empCode, fullName) in emps)
        {
            ws.Cell(dRow, 1).Value = empCode;
            ws.Cell(dRow, 2).Value = fullName;

            var empLookup = lookup.GetValueOrDefault(empCode) ?? new();
            int totalDays = 0;

            for (int i = 0; i < dates.Count; i++)
            {
                string dStr = dates[i].ToString("yyyy-MM-dd");
                string code = empLookup.GetValueOrDefault(dStr, "");
                var cell    = ws.Cell(dRow, 3 + i);
                cell.Value  = code;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                // Colour coding
                switch (code)
                {
                    case "PL1":
                        cell.Style.Font.FontColor       = XLColor.FromHtml("#856404");
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF3CD");
                        break;
                    case "PL2":
                        cell.Style.Font.Bold            = true;
                        cell.Style.Font.FontColor       = XLColor.Red;
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFE4E1");
                        break;
                    case "AB":
                        cell.Style.Font.Bold            = true;
                        cell.Style.Font.FontColor       = XLColor.Red;
                        break;
                    case "AL": case "ML": case "MED": case "FL":
                        cell.Style.Font.FontColor = XLColor.FromHtml("#1B3A6B");
                        break;
                }

                if (!string.IsNullOrEmpty(code)) totalDays++;
            }

            ws.Cell(dRow, 3 + dates.Count).Value = totalDays;
            ws.Cell(dRow, 3 + dates.Count).Style.Font.Bold = true;

            if (dRow % 2 == 0)
                ws.Range(dRow, 1, dRow, 2).Style.Fill.BackgroundColor = AltRow;

            dRow++;
        }

        // ── Column widths ─────────────────────────────────────────────────
        ws.Column(1).Width = 10;
        ws.Column(2).Width = 22;
        for (int i = 0; i < dates.Count; i++) ws.Column(3 + i).Width = 5.5;
        ws.Column(3 + dates.Count).Width = 8;
        ws.SheetView.FreezeRows(hRow);
        ws.SheetView.FreezeColumns(2);

        return ToStream(wb);
    }

    // ══════════════════════════════════════════════════════════════════════
    // AL BALANCE (AS-OF)
    // ══════════════════════════════════════════════════════════════════════

    public static MemoryStream ExportAlBalance(
        IReadOnlyList<AlBalanceRow> rows, DateOnly asOf)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("AL Balance");

        // ── Title ─────────────────────────────────────────────────────────
        ws.Cell(1, 1).Value = "ANNUAL LEAVE BALANCE REPORT (AS-OF)";
        ws.Cell(1, 1).Style.Font.Bold = true; ws.Cell(1, 1).Style.Font.FontSize = 13;
        ws.Cell(1, 1).Style.Font.FontColor = Navy;
        ws.Range(1, 1, 1, 9).Merge();

        ws.Cell(2, 1).Value = $"As of: {asOf:yyyy-MM-dd}  |  Generated: {DateTime.Now:yyyy-MM-dd HH:mm}";
        ws.Cell(2, 1).Style.Font.Italic = true; ws.Cell(2, 1).Style.Font.FontSize = 9;
        ws.Range(2, 1, 2, 9).Merge();

        // ── Note ─────────────────────────────────────────────────────────
        ws.Cell(3, 1).Value = "Formula: Opening Credit + Accrued (2.5/30 per employed day from opening date) + Adjustments − Taken";
        ws.Cell(3, 1).Style.Font.Italic = true; ws.Cell(3, 1).Style.Font.FontColor = XLColor.Gray;
        ws.Range(3, 1, 3, 9).Merge();

        // ── Headers ───────────────────────────────────────────────────────
        int hRow = 5;
        string[] headers = { "Code", "Name", "Dept", "Opening", "Accrued", "Adj", "Credit Total", "Taken", "Balance" };
        for (int c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(hRow, c + 1);
            cell.Value = headers[c];
            cell.Style.Fill.BackgroundColor = Navy;
            cell.Style.Font.FontColor       = HeaderFg;
            cell.Style.Font.Bold            = true;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // ── Data rows ─────────────────────────────────────────────────────
        int dRow = hRow + 1;
        foreach (var r in rows)
        {
            ws.Cell(dRow, 1).Value = r.EmpCode;
            ws.Cell(dRow, 2).Value = r.FullName;
            ws.Cell(dRow, 3).Value = r.Department;
            ws.Cell(dRow, 4).Value = (double)r.OpeningCreditDays;
            ws.Cell(dRow, 5).Value = (double)r.AccruedCreditDays;
            ws.Cell(dRow, 6).Value = (double)r.AdjustmentDays;
            ws.Cell(dRow, 7).Value = (double)r.CreditTotal;
            ws.Cell(dRow, 8).Value = (double)r.TakenDays;
            ws.Cell(dRow, 9).Value = (double)r.Balance;

            // Format decimal columns
            for (int c = 4; c <= 9; c++)
                ws.Cell(dRow, c).Style.NumberFormat.Format = "0.00";

            // Negative balance: red on pink
            if (r.IsNegative)
            {
                ws.Cell(dRow, 9).Style.Font.Bold            = true;
                ws.Cell(dRow, 9).Style.Font.FontColor       = XLColor.Red;
                ws.Cell(dRow, 9).Style.Fill.BackgroundColor = NegBalance;
            }

            if (dRow % 2 == 0)
                ws.Range(dRow, 1, dRow, 9).Style.Fill.BackgroundColor = AltRow;

            dRow++;
        }

        // ── Formatting ────────────────────────────────────────────────────
        ws.Columns(1, 3).AdjustToContents();
        for (int c = 4; c <= 9; c++)
        {
            ws.Column(c).Width = 12;
            ws.Range(hRow, c, dRow - 1, c).Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Right;
        }
        ws.SheetView.FreezeRows(hRow);

        return ToStream(wb);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static MemoryStream ToStream(XLWorkbook wb)
    {
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }
}
