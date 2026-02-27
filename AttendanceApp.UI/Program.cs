using AttendanceApp.Data;
using AttendanceApp.UI.Forms;

namespace AttendanceApp.UI;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        // ── Bootstrap ──────────────────────────────────────────────────────
        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AttendanceApp", "attendance.db");

        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        // Register Dapper type handlers before any DB access
        AttendanceApp.Data.DapperTypeHandlers.Register();

        var factory = new DbConnectionFactory(dbPath);
        var migrator = new DatabaseMigrator(factory);
        migrator.Migrate();

        // ── Launch main window ─────────────────────────────────────────────
        Application.Run(new GatewayForm(factory));
    }
}
