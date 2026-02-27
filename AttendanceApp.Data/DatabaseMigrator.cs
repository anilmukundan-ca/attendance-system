using Microsoft.Data.Sqlite;

namespace AttendanceApp.Data;

/// <summary>
/// Runs DDL migrations on startup. Idempotent — safe to call every launch.
/// Add new migration steps at the bottom; never modify existing ones.
/// </summary>
public class DatabaseMigrator
{
    private readonly DbConnectionFactory _factory;

    public DatabaseMigrator(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    public void Migrate()
    {
        using var conn = _factory.CreateConnection();
        RunMigration001_InitialSchema(conn);
    }

    private static void RunMigration001_InitialSchema(SqliteConnection conn)
    {
        const string sql = @"
            -- ── employees ────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS employees (
                id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                emp_code            TEXT    NOT NULL UNIQUE,
                full_name           TEXT    NOT NULL,
                department          TEXT    NOT NULL DEFAULT '',
                employment_start    TEXT    NOT NULL,   -- ISO date YYYY-MM-DD
                employment_end      TEXT,               -- NULL = still employed
                biometric_id        TEXT    UNIQUE,     -- v7.2 Phase 2
                is_active           INTEGER NOT NULL DEFAULT 1
            );

            -- ── app_users ────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS app_users (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                username     TEXT    NOT NULL UNIQUE,
                display_name TEXT    NOT NULL DEFAULT '',
                role         TEXT    NOT NULL CHECK(role IN ('ADMIN','HR','VIEWER')),
                is_active    INTEGER NOT NULL DEFAULT 1,
                created_at   TEXT    NOT NULL DEFAULT (date('now'))
            );

            -- Seed a default admin if none exists
            INSERT OR IGNORE INTO app_users (username, display_name, role)
            VALUES ('admin', 'Administrator', 'ADMIN');

            -- ── locked_periods ───────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS locked_periods (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                from_date       TEXT    NOT NULL,
                to_date         TEXT    NOT NULL,
                locked_by_user  TEXT    NOT NULL,
                locked_at       TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            -- ── attendance_day ───────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS attendance_day (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id     INTEGER NOT NULL REFERENCES employees(id),
                attendance_date TEXT    NOT NULL,
                status          TEXT    NOT NULL CHECK(status IN ('PR','AB','AL','ML','MED','FL')),
                late_am         INTEGER NOT NULL DEFAULT 0,
                late_pm         INTEGER NOT NULL DEFAULT 0,
                overtime_hours  INTEGER NOT NULL DEFAULT 0 CHECK(overtime_hours BETWEEN 0 AND 8),
                notes           TEXT    NOT NULL DEFAULT '',
                input_source    TEXT    NOT NULL DEFAULT 'MANUAL' CHECK(input_source IN ('MANUAL','BIOMETRIC')),
                created_at      TEXT    NOT NULL DEFAULT (datetime('now')),
                updated_at      TEXT,
                UNIQUE(employee_id, attendance_date)
            );

            -- Prevent edits on locked periods via a trigger
            CREATE TRIGGER IF NOT EXISTS trg_no_edit_locked_attendance
            BEFORE UPDATE ON attendance_day
            BEGIN
                SELECT RAISE(ABORT, 'LOCKED_PERIOD')
                WHERE EXISTS (
                    SELECT 1 FROM locked_periods
                    WHERE NEW.attendance_date BETWEEN from_date AND to_date
                );
            END;

            CREATE TRIGGER IF NOT EXISTS trg_no_insert_locked_attendance
            BEFORE INSERT ON attendance_day
            BEGIN
                SELECT RAISE(ABORT, 'LOCKED_PERIOD')
                WHERE EXISTS (
                    SELECT 1 FROM locked_periods
                    WHERE NEW.attendance_date BETWEEN from_date AND to_date
                );
            END;

            -- Prevent attendance records after employment end date
            CREATE TRIGGER IF NOT EXISTS trg_no_attendance_after_end
            BEFORE INSERT ON attendance_day
            BEGIN
                SELECT RAISE(ABORT, 'DATE_AFTER_EMPLOYMENT_END')
                WHERE EXISTS (
                    SELECT 1 FROM employees
                    WHERE id = NEW.employee_id
                      AND employment_end IS NOT NULL
                      AND NEW.attendance_date > employment_end
                );
            END;

            -- ── al_adjustment ────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS al_adjustment (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id     INTEGER NOT NULL REFERENCES employees(id),
                adjustment_date TEXT    NOT NULL,
                days            REAL    NOT NULL,   -- positive=credit, negative=debit
                reason          TEXT    NOT NULL DEFAULT '',
                created_by_user TEXT    NOT NULL,
                created_at      TEXT    NOT NULL DEFAULT (datetime('now'))
            );

            -- Prevent al_adjustment deletes in locked periods
            CREATE TRIGGER IF NOT EXISTS trg_no_delete_adj_locked
            BEFORE DELETE ON al_adjustment
            BEGIN
                SELECT RAISE(ABORT, 'LOCKED_PERIOD')
                WHERE EXISTS (
                    SELECT 1 FROM locked_periods
                    WHERE OLD.adjustment_date BETWEEN from_date AND to_date
                );
            END;

            -- Prevent overlapping locked periods
            CREATE TRIGGER IF NOT EXISTS trg_locked_no_overlap
            BEFORE INSERT ON locked_periods
            BEGIN
                SELECT RAISE(ABORT, 'Locked periods cannot overlap')
                WHERE EXISTS (
                    SELECT 1 FROM locked_periods lp
                    WHERE NOT (NEW.to_date < lp.from_date OR NEW.from_date > lp.to_date)
                );
            END;

            -- ── al_opening_balance ──────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS al_opening_balance (
                id                  INTEGER PRIMARY KEY AUTOINCREMENT,
                employee_id         INTEGER NOT NULL UNIQUE REFERENCES employees(id),
                opening_date        TEXT    NOT NULL DEFAULT '2026-01-01',
                opening_credit_days REAL    NOT NULL DEFAULT 0
                    CHECK(opening_credit_days >= 0)
            );

            -- ── audit_log ────────────────────────────────────────────────────
            CREATE TABLE IF NOT EXISTS audit_log (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                event_at    TEXT    NOT NULL DEFAULT (datetime('now')),
                username    TEXT    NOT NULL,
                entity      TEXT    NOT NULL,
                action      TEXT    NOT NULL,
                detail_json TEXT    NOT NULL DEFAULT '{}'
            );
        ";

        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
