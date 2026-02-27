using Dapper;

namespace AttendanceApp.Data.Repositories;

public class PeriodLockRepository
{
    private readonly DbConnectionFactory _factory;

    public PeriodLockRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    public bool HasOverlap(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM locked_periods
            WHERE NOT (to_date < @from OR from_date > @to)",
            new { from = from.ToString("yyyy-MM-dd"), to = to.ToString("yyyy-MM-dd") }) > 0;
    }

    /// <summary>
    /// Seed missing attendance_day rows as PR for the given range.
    /// Uses INSERT OR IGNORE so existing records (any status) are preserved.
    /// Returns number of rows newly inserted.
    /// </summary>
    public int SeedMissingPrDays(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();

        // Generate a series of dates between from and to using a recursive CTE,
        // cross-joined with employees whose employment overlaps the range.
        const string sql = @"
            WITH RECURSIVE dates(d) AS (
                SELECT @from
                UNION ALL
                SELECT date(d, '+1 day') FROM dates WHERE d < @to
            )
            INSERT OR IGNORE INTO attendance_day
                (employee_id, attendance_date, status, late_am, late_pm,
                 overtime_hours, notes, input_source, created_at)
            SELECT
                e.id,
                dates.d,
                'PR',
                0, 0, 0, '',
                'MANUAL',
                datetime('now')
            FROM dates
            CROSS JOIN employees e
            WHERE e.is_active = 1
              AND e.employment_start <= dates.d
              AND (e.employment_end IS NULL OR e.employment_end >= dates.d)";

        return conn.Execute(sql, new
        {
            from = from.ToString("yyyy-MM-dd"),
            to   = to.ToString("yyyy-MM-dd")
        });
    }

    /// <summary>Count how many rows would be seeded (preview, no insert).</summary>
    public int PreviewSeedCount(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();
        const string sql = @"
            WITH RECURSIVE dates(d) AS (
                SELECT @from
                UNION ALL
                SELECT date(d, '+1 day') FROM dates WHERE d < @to
            )
            SELECT COUNT(*) FROM dates
            CROSS JOIN employees e
            WHERE e.is_active = 1
              AND e.employment_start <= dates.d
              AND (e.employment_end IS NULL OR e.employment_end >= dates.d)
              AND NOT EXISTS (
                  SELECT 1 FROM attendance_day a
                  WHERE a.employee_id = e.id AND a.attendance_date = dates.d
              )";

        return conn.ExecuteScalar<int>(sql, new
        {
            from = from.ToString("yyyy-MM-dd"),
            to   = to.ToString("yyyy-MM-dd")
        });
    }

    /// <summary>Count all attendance_day rows in the range (for reviewed count).</summary>
    public int CountRowsInRange(DateOnly from, DateOnly to)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM attendance_day
            WHERE attendance_date BETWEEN @from AND @to",
            new { from = from.ToString("yyyy-MM-dd"), to = to.ToString("yyyy-MM-dd") });
    }

    /// <summary>Finalize: seed, then insert locked_period record. Returns (seeded, reviewed).</summary>
    public (int seeded, int reviewed) Lock(DateOnly from, DateOnly to, string byUser)
    {
        int seeded   = SeedMissingPrDays(from, to);
        int reviewed = CountRowsInRange(from, to);

        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO locked_periods (from_date, to_date, locked_by_user, locked_at)
            VALUES (@from, @to, @byUser, datetime('now'))",
            new
            {
                from   = from.ToString("yyyy-MM-dd"),
                to     = to.ToString("yyyy-MM-dd"),
                byUser
            });

        return (seeded, reviewed);
    }

    public IReadOnlyList<(DateOnly From, DateOnly To, string LockedBy, string LockedAt)> GetAll()
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<(string From, string To, string LockedBy, string LockedAt)>(@"
            SELECT from_date, to_date, locked_by_user, locked_at
            FROM locked_periods ORDER BY from_date DESC")
            .Select(r => (
                DateOnly.ParseExact(r.From, "yyyy-MM-dd"),
                DateOnly.ParseExact(r.To,   "yyyy-MM-dd"),
                r.LockedBy,
                r.LockedAt))
            .ToList();
    }
}
