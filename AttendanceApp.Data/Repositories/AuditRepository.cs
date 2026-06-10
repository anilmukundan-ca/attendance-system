using Dapper;
using AttendanceApp.Domain.Entities;

namespace AttendanceApp.Data.Repositories;

public class AuditRepository
{
    private readonly DbConnectionFactory _factory;

    public AuditRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    public void Log(string username, string entity, string action, string detailJson = "{}")
    {
        using var conn = _factory.CreateConnection();
        conn.Execute(@"
            INSERT INTO audit_log (username, entity, action, detail_json)
            VALUES (@username, @entity, @action, @detailJson)",
            new { username, entity, action, detailJson });
    }

    public IReadOnlyList<AuditLog> GetAll()
    {
        using var conn = _factory.CreateConnection();
        return conn.Query<AuditLog>(@"
            SELECT
                id          AS Id,
                event_at    AS EventAt,
                username    AS Username,
                entity      AS Entity,
                action      AS Action,
                detail_json AS DetailJson
            FROM audit_log
            ORDER BY event_at DESC").ToList();
    }
}
