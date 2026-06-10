using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using System.Text.Json;

namespace AttendanceApp.Services;

public class PlannedLeaveService
{
    private readonly AttendanceRepository _attRepo;
    private readonly EmployeeRepository   _empRepo;
    private readonly AuditRepository      _audit;

    // Leave types allowed through this screen — AB and PR are excluded
    public static readonly AttendanceStatus[] AllowedTypes =
    {
        AttendanceStatus.AL,
        AttendanceStatus.ML,
        AttendanceStatus.MED,
        AttendanceStatus.FL
    };

    public static readonly Dictionary<AttendanceStatus, string> TypeLabels = new()
    {
        { AttendanceStatus.AL,  "AL — Annual Leave"   },
        { AttendanceStatus.ML,  "ML — Maternity Leave"},
        { AttendanceStatus.MED, "MED — Medical Leave" },
        { AttendanceStatus.FL,  "FL — Family Leave"   },
    };

    public PlannedLeaveService(
        AttendanceRepository attRepo,
        EmployeeRepository empRepo,
        AuditRepository audit)
    {
        _attRepo = attRepo;
        _empRepo = empRepo;
        _audit   = audit;
    }

    public IReadOnlyList<Employee> GetActiveEmployees() =>
        _empRepo.GetAll(activeOnly: true);

    /// <summary>
    /// Apply a leave block for one employee across a date range.
    /// Algorithm 2 (Blueprint §5.3):
    ///   - Validate type in (AL, ML, MED, FL)
    ///   - Check entire range for locked periods — reject whole operation if any locked day found
    ///   - For each day in range: skip if outside employment dates
    ///   - Upsert attendance_day with the leave status, late_am=0, late_pm=0, OT=0
    ///   - Write one batch audit entry
    /// Returns (appliedCount, skippedCount, errorMessage)
    /// </summary>
    public (int applied, int skipped, string error) Apply(
        int employeeId,
        DateOnly from,
        DateOnly to,
        AttendanceStatus leaveType,
        string notes,
        string byUser)
    {
        // ── Validate inputs ──────────────────────────────────────────────
        if (employeeId <= 0)
            return (0, 0, "Employee is required.");

        if (!AllowedTypes.Contains(leaveType))
            return (0, 0, $"Leave type must be AL, ML, MED, or FL. Got: {leaveType}");

        if (from == default)
            return (0, 0, "From Date is required (DD-MM-YYYY)."); // BUG 1 FIX

        if (to == default)
            return (0, 0, "To Date is required (DD-MM-YYYY)."); // BUG 1 FIX

        if (to < from)
            return (0, 0, "To Date cannot be before From Date.");

        var emp = _empRepo.GetById(employeeId);
        if (emp == null)
            return (0, 0, "Employee not found.");

        // ── Check entire range for locked periods FIRST ──────────────────
        // Per spec: if ANY day is locked, reject the entire operation
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (_attRepo.IsDateLocked(d))
                return (0, 0, $"Error: Date range overlaps locked period on {d:yyyy-MM-dd}. " +
                              "Split the entry to avoid locked dates and retry.");
        }

        // ── Apply day by day ─────────────────────────────────────────────
        int applied = 0;
        int skipped = 0;

        for (var d = from; d <= to; d = d.AddDays(1))
        {
            // Skip days outside employment dates (silently, per blueprint)
            if (d < emp.EmploymentStartDate ||
                (emp.EmploymentEndDate.HasValue && d > emp.EmploymentEndDate.Value))
            {
                skipped++;
                continue;
            }

            try
            {
                _attRepo.Upsert(employeeId, d, leaveType,
                    lateAm: false, latePm: false,
                    overtimeHours: 0,
                    notes: notes);
                applied++;
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
                when (ex.Message.Contains("LOCKED_PERIOD"))
            {
                // Shouldn't reach here (we pre-checked) but handle defensively
                return (0, 0, $"Error: Attendance date {d:yyyy-MM-dd} is in a locked period.");
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex)
                when (ex.Message.Contains("DATE_AFTER_EMPLOYMENT_END"))
            {
                skipped++;
            }
        }

        // ── Audit ────────────────────────────────────────────────────────
        if (applied > 0)
        {
            _audit.Log(byUser, "attendance_day", "PLANNED_LEAVE",
                JsonSerializer.Serialize(new
                {
                    empCode  = emp.EmpCode,
                    from     = from.ToString("yyyy-MM-dd"),
                    to       = to.ToString("yyyy-MM-dd"),
                    type     = leaveType.ToString(),
                    applied,
                    skipped,
                    notes
                }));
        }

        return (applied, skipped, "");
    }
}
