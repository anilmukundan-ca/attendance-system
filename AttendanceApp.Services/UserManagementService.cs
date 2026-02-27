using AttendanceApp.Data.Repositories;
using System.Text.Json;

namespace AttendanceApp.Services;

public class UserManagementService
{
    private readonly UserRepository _repo;
    private readonly AuditRepository _audit;

    public static readonly string[] ValidRoles = { "ADMIN", "HR", "VIEWER" };

    public UserManagementService(UserRepository repo, AuditRepository audit)
    {
        _repo  = repo;
        _audit = audit;
    }

    public IReadOnlyList<AppUserRow> GetAll() => _repo.GetAll();

    // ── Save (insert or update) ───────────────────────────────────────────

    public (bool ok, string error) Save(AppUserRow user, bool isNew, string byUser)
    {
        // Username required
        var username = user.Username.Trim();
        if (string.IsNullOrEmpty(username))
            return (false, "Username is required.");

        // Username format: alphanumeric + underscores only
        if (!System.Text.RegularExpressions.Regex.IsMatch(username, @"^[a-zA-Z0-9_]+$"))
            return (false, "Username must contain only letters, digits, and underscores.");

        // Role valid
        if (!ValidRoles.Contains(user.Role))
            return (false, $"Role must be ADMIN, HR, or VIEWER.");

        if (isNew)
        {
            if (_repo.UsernameExists(username))
                return (false, $"Username '{username}' is already taken.");

            user.Username = username;
            user.IsActive = true;
            _repo.Insert(user);

            _audit.Log(byUser, "app_users", "INSERT",
                JsonSerializer.Serialize(new { username, role = user.Role }));
        }
        else
        {
            user.Username = username;
            _repo.Update(user);

            _audit.Log(byUser, "app_users", "UPDATE",
                JsonSerializer.Serialize(new { username, role = user.Role, active = user.IsActive }));
        }

        return (true, "");
    }

    // ── Deactivate ────────────────────────────────────────────────────────

    public (bool ok, string error) Deactivate(string username, string byUser)
    {
        var user = _repo.GetByUsername(username);
        if (user == null)
            return (false, "User not found.");

        if (!user.IsActive)
            return (false, $"User '{username}' is already inactive.");

        // Last-admin guard: cannot deactivate the only remaining active ADMIN
        if (user.Role == "ADMIN" && _repo.CountActiveAdmins() <= 1)
            return (false, "Cannot deactivate — this is the only active ADMIN account.");

        _repo.SetActive(username, false);
        _audit.Log(byUser, "app_users", "DEACTIVATE",
            JsonSerializer.Serialize(new { username }));

        return (true, "");
    }
}
