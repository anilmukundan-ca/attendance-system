using Dapper;
using AttendanceApp.Domain.Entities;

namespace AttendanceApp.Data.Repositories;

public class EmployeeRepository
{
    private readonly DbConnectionFactory _factory;

    public EmployeeRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // Reusable column list with explicit aliases: snake_case DB → PascalCase entity
    private const string SelectCols = @"
        id                AS Id,
        emp_code          AS EmpCode,
        full_name         AS FullName,
        department        AS Department,
        employment_start  AS EmploymentStartDate,
        employment_end    AS EmploymentEndDate,
        biometric_id      AS BiometricId,
        is_active         AS IsActive";

    public IReadOnlyList<Employee> GetAll(bool? activeOnly = true)
    {
        using var conn = _factory.CreateConnection();
        var where = activeOnly switch
        {
            true  => "WHERE is_active = 1",
            false => "WHERE is_active = 0",
            null  => ""
        };
        return conn.Query<Employee>(
            $"SELECT {SelectCols} FROM employees {where} ORDER BY emp_code").ToList();
    }

    public Employee? GetById(int id)
    {
        using var conn = _factory.CreateConnection();
        return conn.QuerySingleOrDefault<Employee>(
            $"SELECT {SelectCols} FROM employees WHERE id = @id", new { id });
    }

    public bool EmpCodeExists(string empCode, int? excludeId = null)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM employees WHERE emp_code = @empCode AND (@excludeId IS NULL OR id != @excludeId)",
            new { empCode, excludeId }) > 0;
    }

    public bool HasAttendanceRecords(int employeeId)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM attendance_day WHERE employee_id = @employeeId LIMIT 1",
            new { employeeId }) > 0;
    }

    public int Insert(Employee emp)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(@"
            INSERT INTO employees (emp_code, full_name, department, employment_start, employment_end, biometric_id, is_active)
            VALUES (@EmpCode, @FullName, @Department, @EmploymentStartDate, @EmploymentEndDate, @BiometricId, @IsActive);
            SELECT last_insert_rowid();", emp);
    }

    public void Update(Employee emp)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            UPDATE employees SET
                full_name         = @FullName,
                department        = @Department,
                employment_start  = @EmploymentStartDate,
                employment_end    = @EmploymentEndDate,
                biometric_id      = @BiometricId,
                is_active         = @IsActive
            WHERE id = @Id", emp);
    }

    public void Deactivate(int id, DateOnly? endDate)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            UPDATE employees SET is_active = 0, employment_end = @endDate WHERE id = @id",
            new { id, endDate });
    }

    public void Delete(int id)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute("DELETE FROM employees WHERE id = @id", new { id });
    }
}
