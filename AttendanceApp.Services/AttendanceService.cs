using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using System.Text.Json;

namespace AttendanceApp.Services;

public class AttendanceService
{
    private readonly AttendanceRepository _repo;
    private readonly AuditRepository      _audit;

    public AttendanceService(AttendanceRepository repo, AuditRepository audit)
    {
        _repo  = repo;
        _audit = audit;
    }

    public IReadOnlyList<AttendanceDayRow> GetForDate(DateOnly date) =>
        _repo.GetForDate(date);

    public bool IsDateLocked(DateOnly date) =>
        _repo.IsDateLocked(date);

    /// <summary>
    /// Persist all dirty rows for the given date.
    /// Returns (savedCount, errorMessage).
    /// </summary>
    public (int saved, string error) SaveDay(
        DateOnly date,
        IEnumerable<AttendanceDayRow> rows,
        string byUser)
    {
        if (IsDateLocked(date))
            return (0, "LOCKED PERIOD — edits not allowed.");

        int count = 0;
        foreach (var row in rows)
        {
            if (!row.IsEmployedOn(date)) continue;

            // Business rule: PL and OT only on PR rows
            var lateAm = row.Status == AttendanceStatus.PR && row.LateAm == 1;
            var latePm = row.Status == AttendanceStatus.PR && row.LatePm == 1;
            var ot     = row.Status == AttendanceStatus.PR ? Math.Clamp(row.OvertimeHours, 0, 8) : 0;

            try
            {
                _repo.Upsert(row.EmployeeId, date, row.Status, lateAm, latePm, ot, row.Notes ?? "");
                count++;
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("LOCKED_PERIOD"))
            {
                return (0, "Error: Attendance date is in a locked period.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("DATE_AFTER_EMPLOYMENT_END"))
            {
                return (0, $"Error: Attendance date is outside employment dates for {row.EmpCode}.");
            }
        }

        if (count > 0)
            _audit.Log(byUser, "attendance_day", "SAVE",
                JsonSerializer.Serialize(new { date = date.ToString("yyyy-MM-dd"), rowsSaved = count }));

        return (count, "");
    }

    /// <summary>
    /// Returns the cycle of statuses allowed for a given date.
    /// Future dates skip PR and AB per spec.
    /// </summary>
    public static AttendanceStatus[] GetStatusCycle(DateOnly date)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return date > today
            ? new[] { AttendanceStatus.AL, AttendanceStatus.ML, AttendanceStatus.MED, AttendanceStatus.FL }
            : new[] { AttendanceStatus.PR, AttendanceStatus.AB, AttendanceStatus.AL, AttendanceStatus.ML, AttendanceStatus.MED, AttendanceStatus.FL };
    }

    public static AttendanceStatus CycleStatus(AttendanceStatus current, DateOnly date)
    {
        var cycle = GetStatusCycle(date);
        var idx   = Array.IndexOf(cycle, current);
        return cycle[(idx + 1) % cycle.Length];
    }
}
