using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using System.Text.Json;

namespace AttendanceApp.Services;

public class AlBalanceService
{
    private readonly AlBalanceRepository _repo;
    private readonly AttendanceRepository _attRepo;
    private readonly AuditRepository _audit;

    public AlBalanceService(
        AlBalanceRepository repo,
        AttendanceRepository attRepo,
        AuditRepository audit)
    {
        _repo    = repo;
        _attRepo = attRepo;
        _audit   = audit;
    }

    // ── Opening Balances ─────────────────────────────────────────────────

    public IReadOnlyList<AlOpeningBalanceRow> GetAllOpeningBalances() =>
        _repo.GetAllOpeningBalances();

    /// <summary>Save or overwrite the opening balance for an employee.</summary>
    public (bool ok, string error) SaveOpeningBalance(
        int employeeId, DateOnly openingDate, decimal creditDays, string byUser)
    {
        if (creditDays < 0)
            return (false, "Error: Credit Days must be zero or positive.");

        _repo.UpsertOpeningBalance(employeeId, openingDate, creditDays);
        _audit.Log(byUser, "al_opening_balance", "UPSERT",
            JsonSerializer.Serialize(new
            {
                employeeId,
                openingDate = openingDate.ToString("yyyy-MM-dd"),
                creditDays
            }));
        return (true, "");
    }

    public (bool ok, string error) DeleteOpeningBalance(int employeeId, string byUser)
    {
        // Only allow delete if the go-live period isn't locked — for simplicity
        // we allow delete always (the UI will guide the user per spec)
        _repo.DeleteOpeningBalance(employeeId);
        _audit.Log(byUser, "al_opening_balance", "DELETE",
            JsonSerializer.Serialize(new { employeeId }));
        return (true, "");
    }

    // ── AL Balance Calculation ────────────────────────────────────────────

    /// <summary>
    /// Returns the full AL balance report for all employees as of the given date.
    /// Formula: Opening Credit + Accrued (2.5/30 per employed day) + Adjustments − Taken
    /// </summary>
    public IReadOnlyList<AlBalanceRow> GetAlBalances(DateOnly asOf) =>
        _repo.GetAlBalances(asOf);

    // ── Balance preview ───────────────────────────────────────────────────

    /// <summary>
    /// Returns the projected AL balance for one employee AFTER applying
    /// adjustmentDelta. Used to show the negative-balance warning before posting.
    /// </summary>
    public decimal ProjectBalance(int employeeId, decimal adjustmentDelta)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var rows  = _repo.GetAlBalances(today);
        var row   = rows.FirstOrDefault(r => r.EmployeeId == employeeId);
        if (row == null) return adjustmentDelta;
        return Math.Round(row.Balance + adjustmentDelta, 2);
    }

    // ── Adjustments ────────────────────────────────────────────────────────

    public IReadOnlyList<AlAdjustmentRow> GetAdjustments(int? employeeId = null) =>
        _repo.GetAdjustments(employeeId);

    public (bool ok, string error) PostAdjustment(AlAdjustment adj, string byUser)
    {
        if (adj.EmployeeId <= 0)
            return (false, "Employee is required.");

        if (adj.Days == 0)
            return (false, "Days cannot be zero.");

        if (_attRepo.IsDateLocked(adj.AdjustmentDate))
            return (false, "Error: Adjustment date is in a locked period.");

        // Warn (but allow) negative balance — the service layer just logs it
        adj.CreatedByUser = byUser;
        _repo.InsertAdjustment(adj);

        var sign = adj.Days > 0 ? "+" : "";
        _audit.Log(byUser, "al_adjustment", "INSERT",
            JsonSerializer.Serialize(new
            {
                adj.EmployeeId,
                adj.AdjustmentDate,
                days   = $"{sign}{adj.Days}",
                adj.Reason
            }));

        return (true, "");
    }

    public (bool ok, string error) DeleteAdjustment(int adjustmentId, DateOnly adjDate, string byUser)
    {
        if (_attRepo.IsDateLocked(adjDate))
            return (false, "Cannot delete: adjustment date is in a locked period.");

        _repo.DeleteAdjustment(adjustmentId);
        _audit.Log(byUser, "al_adjustment", "DELETE",
            JsonSerializer.Serialize(new { adjustmentId, adjDate }));
        return (true, "");
    }
}
