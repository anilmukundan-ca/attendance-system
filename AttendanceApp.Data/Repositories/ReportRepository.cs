using Dapper;

namespace AttendanceApp.Data.Repositories;

// ── Projection types ──────────────────────────────────────────────────────

public class PayrollSummaryRow
{
    public string EmpCode      { get; set; } = "";
    public string FullName     { get; set; } = "";
    public string Department   { get; set; } = "";
    public long   PresentDays  { get; set; }   // SQLite SUM returns long
    public long   AbsentDays   { get; set; }
    public long   AlDays       { get; set; }
    public long   MlDays       { get; set; }
    public long   MedDays      { get; set; }
    public long   FlDays       { get; set; }
    public long   TotalPl      { get; set; }
    public long   OvertimeHours{ get; set; }
}

public class PeriodGridCell
{
    public string  EmpCode       { get; set; } = "";
    public string  FullName      { get; set; } = "";
    public string  AttDate       { get; set; } = "";   // YYYY-MM-DD string
    public string  CellCode      { get; set; } = "";   // PR, PL1, PL2, AB, AL, ML, MED, FL
    public int     LateAm        { get; set; }
    public int     LatePm        { get; set; }
    public int     OvertimeHours { get; set; }
}

public class ReportRepository
{
    private readonly DbConnectionFactory _factory;

    public ReportRepository(DbConnectionFactory factory) => _factory = factory;

    // ── Payroll Summary (Blueprint §7.2) ─────────────────────────────────

    public IReadOnlyList<PayrollSummaryRow> GetPayrollSummary(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<PayrollSummaryRow>(@"
            WITH emp_in_scope AS (
                SELECT id, emp_code, full_name, department
                FROM employees
                WHERE employment_start <= @dateTo
                  AND (employment_end IS NULL OR employment_end >= @dateFrom)
                  AND is_active = 1
            )
            SELECT
                e.emp_code      AS EmpCode,
                e.full_name     AS FullName,
                e.department    AS Department,
                SUM(CASE WHEN a.status='PR'  THEN 1 ELSE 0 END) AS PresentDays,
                SUM(CASE WHEN a.status='AB'  THEN 1 ELSE 0 END) AS AbsentDays,
                SUM(CASE WHEN a.status='AL'  THEN 1 ELSE 0 END) AS AlDays,
                SUM(CASE WHEN a.status='ML'  THEN 1 ELSE 0 END) AS MlDays,
                SUM(CASE WHEN a.status='MED' THEN 1 ELSE 0 END) AS MedDays,
                SUM(CASE WHEN a.status='FL'  THEN 1 ELSE 0 END) AS FlDays,
                SUM(COALESCE(a.late_am, 0) + COALESCE(a.late_pm, 0)) AS TotalPl,
                SUM(COALESCE(a.overtime_hours, 0))                    AS OvertimeHours
            FROM emp_in_scope e
            LEFT JOIN attendance_day a
                ON a.employee_id = e.id
               AND a.attendance_date BETWEEN @dateFrom AND @dateTo
            GROUP BY e.emp_code, e.full_name, e.department
            ORDER BY e.emp_code",
            new
            {
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo   = to.ToString("yyyy-MM-dd")
            }).ToList();
    }

    // ── Period Grid (Blueprint §7.3) ─────────────────────────────────────

    public IReadOnlyList<PeriodGridCell> GetPeriodGrid(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<PeriodGridCell>(@"
            WITH emp_in_scope AS (
                SELECT id, emp_code, full_name
                FROM employees
                WHERE employment_start <= @dateTo
                  AND (employment_end IS NULL OR employment_end >= @dateFrom)
                  AND is_active = 1
            )
            SELECT
                e.emp_code  AS EmpCode,
                e.full_name AS FullName,
                a.attendance_date AS AttDate,
                CASE
                    WHEN a.status = 'PR' AND (COALESCE(a.late_am,0) + COALESCE(a.late_pm,0)) = 0 THEN 'PR'
                    WHEN a.status = 'PR' AND (COALESCE(a.late_am,0) + COALESCE(a.late_pm,0)) = 1 THEN 'PL1'
                    WHEN a.status = 'PR' AND (COALESCE(a.late_am,0) + COALESCE(a.late_pm,0)) = 2 THEN 'PL2'
                    ELSE COALESCE(a.status, '')
                END AS CellCode,
                COALESCE(a.late_am, 0)         AS LateAm,
                COALESCE(a.late_pm, 0)         AS LatePm,
                COALESCE(a.overtime_hours, 0)  AS OvertimeHours
            FROM emp_in_scope e
            LEFT JOIN attendance_day a
                ON a.employee_id = e.id
               AND a.attendance_date BETWEEN @dateFrom AND @dateTo
            WHERE a.attendance_date IS NOT NULL
            ORDER BY e.emp_code, a.attendance_date",
            new
            {
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo   = to.ToString("yyyy-MM-dd")
            }).ToList();
    }
}
