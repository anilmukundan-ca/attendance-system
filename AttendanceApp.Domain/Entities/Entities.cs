namespace AttendanceApp.Domain.Entities;

public class Employee
{
    public int Id { get; set; }
    public string EmpCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Department { get; set; } = "";
    public DateOnly EmploymentStartDate { get; set; }
    public DateOnly? EmploymentEndDate { get; set; }
    public string? BiometricId { get; set; }       // v7.2: reserved for Phase 2
    public bool IsActive { get; set; } = true;
}

public class AttendanceDay
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public DateOnly AttendanceDate { get; set; }
    public AttendanceStatus Status { get; set; }
    public bool LateAm { get; set; }
    public bool LatePm { get; set; }
    public int OvertimeHours { get; set; }          // 0–8; DB CHECK constraint enforces
    public string InputSource { get; set; } = "MANUAL"; // v7.2: MANUAL | BIOMETRIC
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class LockedPeriod
{
    public int Id { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public string LockedByUser { get; set; } = "";
    public DateTime LockedAt { get; set; }
}

public class AlAdjustment
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public DateOnly AdjustmentDate { get; set; }
    public decimal Days { get; set; }               // positive = credit, negative = debit
    public string Reason { get; set; } = "";
    public string CreatedByUser { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class AlOpeningBalance
{
    public int      Id                { get; set; }
    public int      EmployeeId        { get; set; }
    public DateOnly OpeningDate       { get; set; }
    public decimal  OpeningCreditDays { get; set; }
}

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AuditLog
{
    public int Id { get; set; }
    public DateTime EventAt { get; set; }
    public string Username { get; set; } = "";
    public string Entity { get; set; } = "";
    public string Action { get; set; } = "";
    public string DetailJson { get; set; } = "{}";
}
