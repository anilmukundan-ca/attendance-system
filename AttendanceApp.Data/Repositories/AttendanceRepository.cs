using Dapper;
using AttendanceApp.Domain.Entities;

namespace AttendanceApp.Data.Repositories;

public class AttendanceRepository
{
    private readonly DbConnectionFactory _factory;

    public AttendanceRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    /// <summary>Get all attendance rows for a given date, joined with employee info.</summary>
    public IReadOnlyList<AttendanceDayRow> GetForDate(DateOnly date)
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<AttendanceDayRow>(@"
            SELECT
                e.id            AS EmployeeId,
                e.emp_code      AS EmpCode,
                e.full_name     AS FullName,
                e.department    AS Department,
                e.employment_start AS EmploymentStart,
                e.employment_end   AS EmploymentEnd,
                a.id            AS AttendanceId,
                a.status        AS StatusText,
                a.late_am       AS LateAm,
                a.late_pm       AS LatePm,
                a.overtime_hours AS OvertimeHours,
                a.notes         AS Notes
            FROM employees e
            LEFT JOIN attendance_day a
                ON a.employee_id = e.id AND a.attendance_date = @date
            WHERE e.is_active = 1
            ORDER BY e.emp_code",
            new { date = date.ToString("yyyy-MM-dd") }).ToList();
    }

    public bool IsDateLocked(DateOnly date)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM locked_periods
            WHERE @date BETWEEN from_date AND to_date",
            new { date = date.ToString("yyyy-MM-dd") }) > 0;
    }

    public void Upsert(int employeeId, DateOnly date, AttendanceStatus status,
        bool lateAm, bool latePm, int overtimeHours, string notes)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO attendance_day
                (employee_id, attendance_date, status, late_am, late_pm, overtime_hours, notes, input_source, created_at)
            VALUES
                (@employeeId, @date, @status, @lateAm, @latePm, @overtimeHours, @notes, 'MANUAL', datetime('now'))
            ON CONFLICT(employee_id, attendance_date) DO UPDATE SET
                status         = excluded.status,
                late_am        = excluded.late_am,
                late_pm        = excluded.late_pm,
                overtime_hours = excluded.overtime_hours,
                notes          = excluded.notes,
                updated_at     = datetime('now')",
            new
            {
                employeeId,
                date           = date.ToString("yyyy-MM-dd"),
                status         = status.ToString(),
                lateAm         = lateAm ? 1 : 0,
                latePm         = latePm ? 1 : 0,
                overtimeHours,
                notes
            });
    }
}

/// <summary>Flat projection used by the Daily Attendance Update grid.</summary>
public class AttendanceDayRow
{
    public int     EmployeeId      { get; set; }
    public string  EmpCode         { get; set; } = "";
    public string  FullName        { get; set; } = "";
    public string  Department      { get; set; } = "";
    public DateOnly EmploymentStart { get; set; }
    public DateOnly? EmploymentEnd  { get; set; }

    // Nullable — null means no record exists yet for this date
    public int?    AttendanceId    { get; set; }
    public string? StatusText      { get; set; }
    public int     LateAm          { get; set; }
    public int     LatePm          { get; set; }
    public int     OvertimeHours   { get; set; }
    public string  Notes           { get; set; } = "";

    // Resolved status — defaults to PR if no record
    public AttendanceStatus Status =>
        StatusText != null && Enum.TryParse<AttendanceStatus>(StatusText, out var s) ? s : AttendanceStatus.PR;

    // Whether this employee is employed on the given date
    public bool IsEmployedOn(DateOnly date) =>
        date >= EmploymentStart && (EmploymentEnd == null || date <= EmploymentEnd.Value);
}
