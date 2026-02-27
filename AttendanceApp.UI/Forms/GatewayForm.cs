using AttendanceApp.Data;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Gateway of Attendance — the main menu screen.
/// UX Spec §3.1: left panel shows session context + open periods;
/// right panel shows navigation grouped by MASTERS / TRANSACTIONS / REPORTS / UTILITIES.
/// </summary>
public class GatewayForm : BaseAppForm
{
    private string _currentUser = "admin";

    public GatewayForm(DbConnectionFactory factory) : base(factory, "GATEWAY OF ATTENDANCE")
    {
        Text = "Employee Attendance & Annual Leave System v1.0";
        BuildMenu();
        AddFKey("F3", "Change User");
        AddFKey("Esc", "Quit");
        SetStatus("Ready");
    }

    private void BuildMenu()
    {
        // Split content into welcome panel (left) + nav panel (right)
        var welcomePanel = new Panel { Dock = DockStyle.Fill, BackColor = NearWhite, Padding = new Padding(20) };
        var navPanel     = new Panel { Dock = DockStyle.Right, Width = 280, BackColor = NearWhite, Padding = new Padding(12) };

        // ── Welcome / period status (left) ──────────────────────────────
        var titleLbl = new Label
        {
            Text      = "Employee Attendance &\nAnnual Leave System v1.0",
            Font      = new Font("Arial", 14f, FontStyle.Bold),
            ForeColor = NavyBlue,
            AutoSize  = true,
            Location  = new Point(20, 20)
        };
        welcomePanel.Controls.Add(titleLbl);

        // Period status will be loaded from DB; placeholder for now
        var periodsLbl = new Label
        {
            Text      = "OPEN PERIODS\n─────────────────────",
            Font      = new Font("Consolas", 9f, FontStyle.Bold),
            ForeColor = MidBlue,
            AutoSize  = true,
            Location  = new Point(20, 100)
        };
        welcomePanel.Controls.Add(periodsLbl);

        // ── Navigation (right) ──────────────────────────────────────────
        AddNavSection(navPanel, "MASTERS", new[]
        {
            ("Employees",        (Action)OpenEmployees),
            ("AL Opening Balance",(Action)OpenAlOpening),
            ("User Management",  (Action)OpenUserMgmt),
        });

        AddNavSection(navPanel, "TRANSACTIONS", new[]
        {
            ("Daily Attendance Update",   (Action)OpenDailyAttendance),
            ("Planned Leave Entry",       (Action)OpenPlannedLeave),
            ("AL Adjustment",             (Action)OpenAdjustment),
            ("Period Lock",               (Action)OpenPeriodLock),
        });

        AddNavSection(navPanel, "REPORTS", new[]
        {
            ("Period Grid",       (Action)OpenReportDaily),
            ("AL Balance",       (Action)OpenReportAl),
            ("Payroll Summary",  (Action)OpenReportPayroll),
        });

        AddNavSection(navPanel, "UTILITIES", new[]
        {
            ("Audit Log Viewer",          (Action)OpenAuditLog),
            ("Biometric CSV Import ⊘",    (Action)OpenBiometricStub), // Phase 2
        });

        ContentPanel.Controls.Add(welcomePanel);
        ContentPanel.Controls.Add(navPanel);
    }

    private void AddNavSection(Panel parent, string heading, (string label, Action action)[] items)
    {
        var sectionPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };

        var headLbl = new Label
        {
            Text      = heading,
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = NavyBlue,
            AutoSize  = true,
            Dock      = DockStyle.Top,
            Padding   = new Padding(0, 8, 0, 2)
        };
        sectionPanel.Controls.Add(headLbl);

        foreach (var (label, action) in items.Reverse()) // Reverse because DockStyle.Top stacks bottom-up
        {
            var isPhase2 = label.Contains('⊘');
            var btn = new Button
            {
                Text      = label.Replace(" ⊘", ""),
                Dock      = DockStyle.Top,
                Height    = 28,
                FlatStyle = FlatStyle.Flat,
                ForeColor = isPhase2 ? Color.Gray : MidBlue,
                BackColor = NearWhite,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding   = new Padding(8, 0, 0, 0),
                Enabled   = !isPhase2,
                Font      = new Font("Consolas", 9f)
            };
            btn.FlatAppearance.BorderSize = 0;
            if (!isPhase2)
                btn.Click += (_, _) => action();
            else
                new ToolTip().SetToolTip(btn, "Available in Phase 2");

            sectionPanel.Controls.Add(btn);
        }

        parent.Controls.Add(sectionPanel);
        parent.Controls.SetChildIndex(sectionPanel, 0);
    }

    // ── Navigation handlers (open child forms) ───────────────────────────
    private void OpenEmployees()
    {
        using var frm = new EmployeesForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenAlOpening()
    {
        using var frm = new AlOpeningBalanceForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenUserMgmt()
    {
        // Admin-only guard — grey nav item for other roles, but double-check here
        if (!_currentUser.Equals("admin", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("User Management is restricted to ADMIN role.", StatusType.Error);
            return;
        }
        using var frm = new UserManagementForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenDailyAttendance()
    {
        using var frm = new DailyAttendanceForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenPlannedLeave()
    {
        using var frm = new PlannedLeaveForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }

    private void OpenAdjustment()
    {
        using var frm = new AlAdjustmentForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenPeriodLock()
    {
        using var frm = new PeriodLockForm(DbFactory, _currentUser);
        frm.ShowDialog(this);
    }
    private void OpenReportDaily()
    {
        using var frm = new PeriodGridForm(DbFactory);
        frm.ShowDialog(this);
    }

    private void OpenReportAl()
    {
        using var frm = new AlBalanceReportForm(DbFactory);
        frm.ShowDialog(this);
    }

    private void OpenReportPayroll()
    {
        using var frm = new PayrollSummaryForm(DbFactory);
        frm.ShowDialog(this);
    }
    private void OpenAuditLog()
    {
        using var frm = new AuditLogViewerForm(DbFactory);
        frm.ShowDialog(this);
    }
    private void OpenBiometricStub()      { /* disabled */ }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Application.Exit(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
