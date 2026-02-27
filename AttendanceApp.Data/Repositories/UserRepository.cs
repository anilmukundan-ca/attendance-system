using Dapper;

namespace AttendanceApp.Data.Repositories;

public class UserRepository
{
    private readonly DbConnectionFactory _factory;

    public UserRepository(DbConnectionFactory factory) => _factory = factory;

    // ── Queries ───────────────────────────────────────────────────────────

    public IReadOnlyList<AppUserRow> GetAll()
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<AppUserRow>(@"
            SELECT id, username, display_name AS DisplayName,
                   role, is_active AS IsActive, created_at AS CreatedAt
            FROM app_users
            ORDER BY CASE role WHEN 'ADMIN' THEN 0 WHEN 'HR' THEN 1 ELSE 2 END,
                     username").ToList();
    }

    public AppUserRow? GetByUsername(string username)
    {
        using var conn = _factory.CreateConnection();
        return conn.QueryFirstOrDefault<AppUserRow>(@"
            SELECT id, username, display_name AS DisplayName,
                   role, is_active AS IsActive, created_at AS CreatedAt
            FROM app_users WHERE username = @username",
            new { username });
    }

    public bool UsernameExists(string username)
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM app_users WHERE username = @username",
            new { username }) > 0;
    }

    public int CountActiveAdmins()
    {
        using var conn = _factory.CreateConnection();
        return conn.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM app_users WHERE role='ADMIN' AND is_active=1");
    }

    // ── Mutations ────────────────────────────────────────────────────────

    public void Insert(AppUserRow u)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO app_users (username, display_name, role, is_active)
            VALUES (@Username, @DisplayName, @Role, @IsActive)",
            u);
    }

    public void Update(AppUserRow u)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            UPDATE app_users
            SET display_name = @DisplayName,
                role         = @Role,
                is_active    = @IsActive
            WHERE username = @Username",
            u);
    }

    public void SetActive(string username, bool active)
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(
            "UPDATE app_users SET is_active = @active WHERE username = @username",
            new { active = active ? 1 : 0, username });
    }
}

// ── Projection ────────────────────────────────────────────────────────────

public class AppUserRow
{
    public int    Id          { get; set; }
    public string Username    { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Role        { get; set; } = "HR";
    public bool   IsActive    { get; set; } = true;
    public string CreatedAt   { get; set; } = "";

    public string ActiveLabel => IsActive ? "Y" : "N";
}
