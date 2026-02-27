using AttendanceApp.Data.Repositories;
using System.Text.Json;

namespace AttendanceApp.Services;

public class PeriodLockService
{
    private readonly PeriodLockRepository _repo;
    private readonly AuditRepository      _audit;

    public PeriodLockService(PeriodLockRepository repo, AuditRepository audit)
    {
        _repo  = repo;
        _audit = audit;
    }

    /// <summary>
    /// Preview: returns how many PR rows would be seeded for the given range.
    /// Does NOT modify any data.
    /// </summary>
    public (int seedCount, string error) PreviewSeed(DateOnly from, DateOnly to)
    {
        var (ok, err) = ValidateRange(from, to);
        if (!ok) return (0, err);

        int count = _repo.PreviewSeedCount(from, to);
        return (count, "");
    }

    /// <summary>
    /// Seed missing PR days immediately (shown in the UI as the F5 step).
    /// Safe to call multiple times — INSERT OR IGNORE prevents duplicates.
    /// </summary>
    public (int seeded, string error) SeedMissingDays(DateOnly from, DateOnly to)
    {
        var (ok, err) = ValidateRange(from, to);
        if (!ok) return (0, err);

        int seeded = _repo.SeedMissingPrDays(from, to);
        return (seeded, "");
    }

    /// <summary>
    /// Final lock: seed remaining gaps, record locked_period, write audit.
    /// This is irreversible.
    /// </summary>
    public (bool ok, string error, int seeded, int reviewed) LockRange(
        DateOnly from, DateOnly to, string byUser)
    {
        var (ok, err) = ValidateRange(from, to);
        if (!ok) return (false, err, 0, 0);

        if (_repo.HasOverlap(from, to))
            return (false, "Error: This date range overlaps an existing locked period.", 0, 0);

        try
        {
            var (seeded, reviewed) = _repo.Lock(from, to, byUser);

            _audit.Log(byUser, "locked_periods", "LOCK",
                JsonSerializer.Serialize(new
                {
                    from     = from.ToString("yyyy-MM-dd"),
                    to       = to.ToString("yyyy-MM-dd"),
                    seeded,
                    reviewed
                }));

            return (true, "", seeded, reviewed);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex)
            when (ex.Message.Contains("Locked periods cannot overlap"))
        {
            return (false, "Error: This date range overlaps an existing locked period.", 0, 0);
        }
    }

    public IReadOnlyList<(DateOnly From, DateOnly To, string LockedBy, string LockedAt)>
        GetAllLockedPeriods() => _repo.GetAll();

    // ── Validation ────────────────────────────────────────────────────────

    private static (bool ok, string error) ValidateRange(DateOnly from, DateOnly to)
    {
        if (from == default)
            return (false, "From Date is required (YYYY-MM-DD).");
        if (to == default)
            return (false, "To Date is required (YYYY-MM-DD).");
        if (to < from)
            return (false, "To Date cannot be before From Date.");
        return (true, "");
    }
}
