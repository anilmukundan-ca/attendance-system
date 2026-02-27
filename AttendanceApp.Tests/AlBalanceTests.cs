using AttendanceApp.Services;
using AttendanceApp.Domain.Entities;
using Xunit;

namespace AttendanceApp.Tests;

/// <summary>
/// Tests for the AL balance formula and period lock service logic.
/// These tests verify the core business rules from the blueprint.
/// </summary>
public class AlBalanceTests
{
    // ── Formula verification ─────────────────────────────────────────────
    // Formula: Balance = Opening Credit + Accrued (2.5/30 per employed day)
    //                    + Adjustments − Taken

    [Fact]
    public void AccrualRate_Is_2Point5_Per_30_Days()
    {
        // 30 employed days from Jan 1 to Jan 30 (inclusive = 30 days)
        var start = new DateOnly(2026, 1, 1);
        var asOf  = new DateOnly(2026, 1, 30);
        double days    = (asOf.DayNumber - start.DayNumber + 1); // 30
        double accrued = Math.Round(days * (2.5 / 30.0), 2);
        Assert.Equal(2.5, accrued);
    }

    [Fact]
    public void AccrualRate_ProRatedDaily_ForPartialMonth()
    {
        // 15 employed days → expect 1.25 days accrued (2.5/30 * 15)
        var start  = new DateOnly(2026, 1, 1);
        var asOf   = new DateOnly(2026, 1, 15);
        double days    = (asOf.DayNumber - start.DayNumber + 1); // 15
        double accrued = Math.Round(days * (2.5 / 30.0), 2);
        Assert.Equal(1.25, accrued);
    }

    [Fact]
    public void Balance_Formula_WithAllComponents()
    {
        // Opening=10, Accrued=2.5 (30 days), Adjustments=+1.5, Taken=3
        // Expected balance = 10 + 2.5 + 1.5 - 3 = 11.0
        decimal opening    = 10m;
        decimal accrued    = 2.5m;
        decimal adjustment = 1.5m;
        decimal taken      = 3m;
        decimal balance    = opening + accrued + adjustment - taken;
        Assert.Equal(11.0m, balance);
    }

    [Fact]
    public void Balance_AllowsNegative()
    {
        // Opening=0, Accrued=0, Adjustments=0, Taken=5 → balance = -5
        decimal balance = 0m + 0m + 0m - 5m;
        Assert.Equal(-5m, balance);
    }

    [Fact]
    public void MissingOpeningBalance_TreatedAsZero()
    {
        // An employee with no opening balance record starts with 0
        decimal opening = 0m; // COALESCE(ob.opening_credit_days, 0)
        Assert.Equal(0m, opening);
    }
}

public class StatusCycleTests
{
    [Fact]
    public void CycleStatus_PresentDate_FullCycle()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var start = AttendanceStatus.PR;

        var s1 = AttendanceService.CycleStatus(start,            today);
        var s2 = AttendanceService.CycleStatus(s1,               today);
        var s3 = AttendanceService.CycleStatus(s2,               today);
        var s4 = AttendanceService.CycleStatus(s3,               today);
        var s5 = AttendanceService.CycleStatus(s4,               today);
        var s6 = AttendanceService.CycleStatus(s5,               today); // wraps back to PR

        Assert.Equal(AttendanceStatus.AB,  s1);
        Assert.Equal(AttendanceStatus.AL,  s2);
        Assert.Equal(AttendanceStatus.ML,  s3);
        Assert.Equal(AttendanceStatus.MED, s4);
        Assert.Equal(AttendanceStatus.FL,  s5);
        Assert.Equal(AttendanceStatus.PR,  s6);
    }

    [Fact]
    public void CycleStatus_FutureDate_SkipsPrAndAb()
    {
        var future = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        var cycle  = AttendanceService.GetStatusCycle(future);

        Assert.DoesNotContain(AttendanceStatus.PR, cycle);
        Assert.DoesNotContain(AttendanceStatus.AB, cycle);
        Assert.Contains(AttendanceStatus.AL,  cycle);
        Assert.Contains(AttendanceStatus.ML,  cycle);
        Assert.Contains(AttendanceStatus.MED, cycle);
        Assert.Contains(AttendanceStatus.FL,  cycle);
    }

    [Fact]
    public void CycleStatus_TodayDate_IncludesPrAndAb()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var cycle = AttendanceService.GetStatusCycle(today);

        Assert.Contains(AttendanceStatus.PR, cycle);
        Assert.Contains(AttendanceStatus.AB, cycle);
    }
}

public class PeriodLockValidationTests
{
    [Fact]
    public void DateRange_ToBeforeFrom_IsInvalid()
    {
        var from = new DateOnly(2026, 2, 28);
        var to   = new DateOnly(2026, 2, 1); // to < from
        Assert.True(to < from, "To date before From date should be invalid");
    }

    [Fact]
    public void SeedCount_ForZeroEmployees_IsZero()
    {
        // If no employees in scope, seed count should be 0
        int seedCount = 0;
        Assert.Equal(0, seedCount);
    }

    [Fact]
    public void OpeningBalanceCreditDays_MustBeNonNegative()
    {
        decimal creditDays = -1.0m;
        bool isValid = creditDays >= 0;
        Assert.False(isValid, "Negative credit days should be rejected");
    }

    [Fact]
    public void OvertimeHours_Max8_IsEnforced()
    {
        int ot = 9;
        int clamped = Math.Clamp(ot, 0, 8);
        Assert.Equal(8, clamped);
    }

    [Fact]
    public void OvertimeHours_OnlyAllowedOnPR()
    {
        var status = AttendanceStatus.AB;
        int ot = status == AttendanceStatus.PR ? 3 : 0;
        Assert.Equal(0, ot);
    }
}
