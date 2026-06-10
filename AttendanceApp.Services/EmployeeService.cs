using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using System.Text.Json;

namespace AttendanceApp.Services;

public class EmployeeService
{
    private readonly EmployeeRepository _repo;
    private readonly AuditRepository _audit;

    public EmployeeService(EmployeeRepository repo, AuditRepository audit)
    {
        _repo  = repo;
        _audit = audit;
    }

    public IReadOnlyList<Employee> GetAll(bool? activeOnly = true) => _repo.GetAll(activeOnly);

    public Employee? GetById(int id) => _repo.GetById(id);

    /// <summary>Validate and save a new employee. Returns the new ID.</summary>
    public (bool ok, string error, int newId) Add(Employee emp, string byUser)
    {
        var (ok, err) = Validate(emp, isNew: true);
        if (!ok) return (false, err, 0);

        var id = _repo.Insert(emp);
        _audit.Log(byUser, "employees", "INSERT",
            JsonSerializer.Serialize(new { emp.EmpCode, emp.FullName, emp.Department }));
        return (true, "", id);
    }

    /// <summary>Validate and save changes to an existing employee.</summary>
    public (bool ok, string error) Update(Employee emp, Employee before, string byUser)
    {
        var (ok, err) = Validate(emp, isNew: false);
        if (!ok) return (false, err);

        _repo.Update(emp);
        _audit.Log(byUser, "employees", "UPDATE",
            JsonSerializer.Serialize(new
            {
                before = new { before.FullName, before.Department, before.EmploymentStartDate, before.EmploymentEndDate },
                after  = new { emp.FullName, emp.Department, emp.EmploymentStartDate, emp.EmploymentEndDate }
            }));
        return (true, "");
    }

    /// <summary>Permanently delete an employee — only allowed if no attendance records exist.</summary>
    public (bool ok, string error) Delete(int id, string byUser)
    {
        var emp = _repo.GetById(id);
        if (emp == null) return (false, "Employee not found.");

        if (_repo.HasAttendanceRecords(id))
            return (false, $"{emp.EmpCode} has attendance records and cannot be deleted. Use Deactivate instead.");

        _audit.Log(byUser, "employees", "DELETE",
            JsonSerializer.Serialize(new { emp.EmpCode, emp.FullName, emp.Department }));
        _repo.Delete(id);
        return (true, "");
    }

    /// <summary>Deactivate an employee (sets Active=N, optionally sets EndDate).</summary>
    public (bool ok, string error) Deactivate(int id, DateOnly? endDate, string byUser)
    {
        var emp = _repo.GetById(id);
        if (emp == null) return (false, "Employee not found.");

        _repo.Deactivate(id, endDate);
        _audit.Log(byUser, "employees", "DEACTIVATE",
            JsonSerializer.Serialize(new { emp.EmpCode, emp.FullName, endDate }));
        return (true, "");
    }

    public bool EmpCodeExists(string code, int? excludeId = null) =>
        _repo.EmpCodeExists(code, excludeId);

    public bool HasAttendanceRecords(int id) =>
        _repo.HasAttendanceRecords(id);

    // ── Validation ────────────────────────────────────────────────────────
    private (bool ok, string error) Validate(Employee emp, bool isNew)
    {
        if (string.IsNullOrWhiteSpace(emp.EmpCode))
            return (false, "Emp Code is required.");

        if (emp.EmpCode.Length > 20)
            return (false, "Emp Code must be 20 characters or fewer.");

        if (_repo.EmpCodeExists(emp.EmpCode, isNew ? null : emp.Id))
            return (false, $"Emp Code '{emp.EmpCode}' already exists. Choose a different code.");

        if (string.IsNullOrWhiteSpace(emp.FullName))
            return (false, "Name is required.");

        if (emp.EmploymentStartDate == default)
            return (false, "Start Date is required (DD-MM-YYYY)."); // BUG 1 FIX

        if (emp.EmploymentEndDate.HasValue && emp.EmploymentEndDate.Value < emp.EmploymentStartDate)
            return (false, "End Date cannot be before Start Date.");

        return (true, "");
    }
}
