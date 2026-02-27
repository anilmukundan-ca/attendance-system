namespace AttendanceApp.Domain.Entities;

public enum AttendanceStatus
{
    PR,   // Present
    AB,   // Absent
    AL,   // Annual Leave
    ML,   // Maternity Leave
    MED,  // Medical Leave
    FL    // Family Leave
}

public enum UserRole
{
    ADMIN,
    HR,
    VIEWER
}
