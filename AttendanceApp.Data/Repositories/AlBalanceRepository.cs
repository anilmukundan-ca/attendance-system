using Dapper;
using AttendanceApp.Domain.Entities;

namespace AttendanceApp.Data.Repositories;

public class AlBalanceRepository
{
    private readonly DbConnectionFactory _factory;

    public AlBalanceRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // ── Opening Balances ─────────────────────────────────────────────────

    public IReadOnlyList<AlOpeningBalanceRow> GetAllOpeningBalances()
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<AlOpeningBalanceRow>(@"
            SELECT
                e.id                    AS EmployeeId,
                e.emp_code              AS EmpCode,
                e.full_name             AS FullName,
                e.employment_start      AS EmploymentStart,
                ob.id                   AS OpeningBalanceId,
                ob.opening_date         AS OpeningDate,
                ob.opening_credit_days  AS OpeningCreditDays
            FROM employees e
            LEFT JOIN al_opening_balance ob ON ob.employee_id = e.id
            WHERE e.is_active = 1
            ORDER BY e.emp_code").ToList();
    }

    public void UpsertOpeningBalance(int employeeId, DateOnly openingDate, decimal creditDays)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO al_opening_balance (employee_id, opening_date, opening_credit_days)
            VALUES (@employeeId, @openingDate, @creditDays)
            ON CONFLICT(employee_id) DO UPDATE SET
                opening_date        = excluded.opening_date,
                opening_credit_days = excluded.opening_credit_days",
            new { employeeId, openingDate = openingDate.ToString("yyyy-MM-dd"), creditDays });
    }

    public void DeleteOpeningBalance(int employeeId)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute("DELETE FROM al_opening_balance WHERE employee_id = @employeeId",
            new { employeeId });
    }

    // ── AL Balance As-Of (pure SQL calculation) ───────────────────────────

    /// <summary>
    /// Calculates AL balance for all active employees as of a given date.
    /// Formula: Opening Credit + Accrued (2.5/30 per employed day from employment_start)
    ///          + Adjustments - Days Taken (count of AL status rows)
    /// </summary>
    public IReadOnlyList<AlBalanceRow> GetAlBalances(DateOnly asOf)
    {
        using var conn = _factory.CreateConnection();
        const string sql = @"
            WITH
            base AS (
                SELECT
                    e.id                AS employee_id,
                    e.emp_code,
                    e.full_name,
                    e.department,
                    -- BUG 3 FIX: accrual must not start before go-live (2026-01-01).
                    -- If an opening balance exists use its opening_date; otherwise default
                    -- to 2026-01-01 (system go-live) rather than employment_start, which
                    -- could be years in the past and would inflate accrual incorrectly.
                    COALESCE(ob.opening_date, '2026-01-01') AS start_date,
                    CASE
                        WHEN e.employment_end IS NOT NULL AND e.employment_end < @asOf
                        THEN e.employment_end
                        ELSE @asOf
                    END                 AS end_date,
                    COALESCE(ob.opening_credit_days, 0) AS opening_credit_days
                FROM employees e
                LEFT JOIN al_opening_balance ob ON ob.employee_id = e.id
                -- BUG 6 FIX: only report active employees
                WHERE e.is_active = 1
                  AND e.employment_start <= @asOf
            ),
            accrued AS (
                SELECT
                    b.*,
                    -- BUG 3 FIX: accrued days = only the days earned since start_date.
                    -- opening_credit_days is reported in its own column and must NOT be
                    -- added here; the old formula was double-counting it.
                    ROUND(
                        MAX(julianday(b.end_date) - julianday(b.start_date) + 1, 0)
                        * (2.5 / 30.0)
                    , 2) AS al_accrued_credit_days
                FROM base b
            ),
            taken AS (
                SELECT
                    employee_id,
                    -- BUG 6 FIX: cast to REAL so Dapper maps correctly to decimal;
                    -- SQLite SUM() returns INTEGER (long) which fails decimal binding.
                    CAST(SUM(CASE WHEN status = 'AL' THEN 1 ELSE 0 END) AS REAL) AS al_taken_days
                FROM attendance_day
                WHERE attendance_date <= @asOf
                GROUP BY employee_id
            ),
            adj AS (
                SELECT
                    employee_id,
                    ROUND(SUM(days), 2) AS al_adjustment_days
                FROM al_adjustment
                WHERE adjustment_date <= @asOf
                GROUP BY employee_id
            )
            SELECT
                a.employee_id,
                a.emp_code          AS EmpCode,
                a.full_name         AS FullName,
                a.department        AS Department,
                a.opening_credit_days                                AS OpeningCreditDays,
                a.al_accrued_credit_days                             AS AccruedCreditDays,
                COALESCE(adj.al_adjustment_days, 0.0)                AS AdjustmentDays,
                ROUND(
                    a.opening_credit_days
                    + a.al_accrued_credit_days
                    + COALESCE(adj.al_adjustment_days, 0.0)
                , 2)                                                 AS CreditTotal,
                COALESCE(t.al_taken_days, 0.0)                      AS TakenDays,
                ROUND(
                    a.opening_credit_days
                    + a.al_accrued_credit_days
                    + COALESCE(adj.al_adjustment_days, 0.0)
                    - COALESCE(t.al_taken_days, 0.0)
                , 2)                                                 AS Balance
            FROM accrued a
            LEFT JOIN taken t   ON t.employee_id = a.employee_id
            LEFT JOIN adj       ON adj.employee_id = a.employee_id
            ORDER BY a.emp_code";

        return conn.Query<AlBalanceRow>(sql, new { asOf = asOf.ToString("yyyy-MM-dd") }).ToList();
    }

    // ── Adjustments ────────────────────────────────────────────────────────

    public IReadOnlyList<AlAdjustmentRow> GetAdjustments(int? employeeId = null)
    {
        using var conn = _factory.CreateConnection();
        var where = employeeId.HasValue ? "WHERE a.employee_id = @employeeId" : "";
        return conn.Query<AlAdjustmentRow>($@"
            SELECT
                a.id, e.emp_code AS EmpCode, e.full_name AS FullName,
                a.adjustment_date AS AdjustmentDate, a.days AS Days,
                a.reason AS Reason, a.created_by_user AS CreatedByUser,
                a.created_at AS CreatedAt
            FROM al_adjustment a
            JOIN employees e ON e.id = a.employee_id
            {where}
            ORDER BY a.adjustment_date DESC, e.emp_code",
            new { employeeId }).ToList();
    }

    public void InsertAdjustment(AlAdjustment adj)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO al_adjustment (employee_id, adjustment_date, days, reason, created_by_user)
            VALUES (@EmployeeId, @AdjustmentDate, @Days, @Reason, @CreatedByUser)",
            new
            {
                adj.EmployeeId,
                AdjustmentDate = adj.AdjustmentDate.ToString("yyyy-MM-dd"),
                adj.Days,
                adj.Reason,
                adj.CreatedByUser
            });
    }

    public void DeleteAdjustment(int id)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute("DELETE FROM al_adjustment WHERE id = @id", new { id });
    }
}

// ── Projection types ─────────────────────────────────────────────────────

public class AlOpeningBalanceRow
{
    public int      EmployeeId        { get; set; }
    public string   EmpCode           { get; set; } = "";
    public string   FullName          { get; set; } = "";
    public DateOnly EmploymentStart   { get; set; }
    public int?     OpeningBalanceId  { get; set; }
    public DateOnly? OpeningDate      { get; set; }
    public decimal? OpeningCreditDays { get; set; }
    public bool     HasBalance        => OpeningBalanceId.HasValue;
}

public class AlBalanceRow
{
    public int     EmployeeId        { get; set; }
    public string  EmpCode           { get; set; } = "";
    public string  FullName          { get; set; } = "";
    public string  Department        { get; set; } = "";
    public decimal OpeningCreditDays { get; set; }
    public decimal AccruedCreditDays { get; set; }
    public decimal AdjustmentDays    { get; set; }
    public decimal CreditTotal       { get; set; }
    public decimal TakenDays         { get; set; }
    public decimal Balance           { get; set; }
    public bool    IsNegative        => Balance < 0;
}

public class AlAdjustmentRow
{
    public int     Id              { get; set; }
    public string  EmpCode         { get; set; } = "";
    public string  FullName        { get; set; } = "";
    public DateOnly AdjustmentDate { get; set; }
    public decimal Days            { get; set; }
    public string  Reason          { get; set; } = "";
    public string  CreatedByUser   { get; set; } = "";
    public string  CreatedAt       { get; set; } = "";
}
