using AttendanceApp.Data.Repositories;

namespace AttendanceApp.Services;

/// <summary>
/// Thin service layer that validates date inputs and delegates to
/// ReportRepository (Payroll, Period Grid) and AlBalanceService (AL Balance).
/// </summary>
public class ReportService
{
    private readonly ReportRepository  _reportRepo;
    private readonly AlBalanceService  _alBalanceSvc;

    public ReportService(ReportRepository reportRepo, AlBalanceService alBalanceSvc)
    {
        _reportRepo   = reportRepo;
        _alBalanceSvc = alBalanceSvc;
    }

    // ── Payroll Summary ───────────────────────────────────────────────────

    public (IReadOnlyList<PayrollSummaryRow>? rows, string error)
        GetPayrollSummary(DateOnly from, DateOnly to)
    {
        if (from == default) return (null, "From Date is required.");
        if (to   == default) return (null, "To Date is required.");
        if (to < from)       return (null, "To Date cannot be before From Date.");

        return (_reportRepo.GetPayrollSummary(from, to), "");
    }

    // ── Period Grid ───────────────────────────────────────────────────────

    public (IReadOnlyList<PeriodGridCell>? cells, string error)
        GetPeriodGrid(DateOnly from, DateOnly to)
    {
        if (from == default) return (null, "From Date is required.");
        if (to   == default) return (null, "To Date is required.");
        if (to < from)       return (null, "To Date cannot be before From Date.");

        // Cap to 62 days so the grid stays usable (one column per day)
        int span = to.DayNumber - from.DayNumber + 1;
        if (span > 62)
            return (null, "Period Grid range cannot exceed 62 days. Shorten the range and retry.");

        return (_reportRepo.GetPeriodGrid(from, to), "");
    }

    // ── AL Balance (As-Of) ────────────────────────────────────────────────

    public (IReadOnlyList<AlBalanceRow>? rows, string error)
        GetAlBalance(DateOnly asOf)
    {
        if (asOf == default) return (null, "As of Date is required.");
        return (_alBalanceSvc.GetAlBalances(asOf), "");
    }

    // ── Date enumeration helper ───────────────────────────────────────────

    public static IEnumerable<DateOnly> DateRange(DateOnly from, DateOnly to)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
            yield return d;
    }
}
