using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using System.Reflection;

namespace AttendanceApp.UI.Forms;

public class GatewayForm : BaseAppForm
{
    private string _currentUser = "admin";
    private Label  _openPeriodsContent   = new();
    private Label  _lockedPeriodsContent = new();
    private Panel  _absenteePanel        = new();

    public GatewayForm(DbConnectionFactory factory) : base(factory, "GATEWAY OF ATTENDANCE")
    {
        Text = "Employee Attendance & Annual Leave System v1.0";
        BuildLayout();
        AddFKey("F1",  "User Manual",onClick: OpenUserManual);
        AddFKey("F3",  "Change User", onClick: ChangeUser);
        AddFKey("Esc", "Quit",        onClick: ConfirmQuit);
        RefreshPeriodStatus();
        SetStatus("Ready");
    }

    private void RefreshPeriodStatus()
    {
        try
        {
            var repo   = new PeriodLockRepository(DbFactory);
            var locked = repo.GetAll();
            if (locked.Count == 0)
            {
                _lockedPeriodsContent.Text      = "None";
                _lockedPeriodsContent.ForeColor = Color.FromArgb(120, 140, 160);
                _openPeriodsContent.Text        = "All periods open  [ OPEN ]";
                _openPeriodsContent.ForeColor   = Color.FromArgb(30, 126, 52);
            }
            else
            {
                var lines = locked.Select(l => $"{l.From:dd MMM yyyy} - {l.To:dd MMM yyyy}\n[ LOCKED ]");
                _lockedPeriodsContent.Text      = string.Join("\n\n", lines);
                _lockedPeriodsContent.ForeColor = Color.FromArgb(139, 0, 0);
                _lockedPeriodsContent.Height    = Math.Max(44, locked.Count * 44);
                var latestTo = locked.Max(l => l.To);
                _openPeriodsContent.Text      = $"{latestTo.AddDays(1):dd MMM yyyy} onwards\n[ OPEN ]";
                _openPeriodsContent.ForeColor = Color.FromArgb(30, 126, 52);
            }
        }
        catch
        {
            _openPeriodsContent.Text   = "—";
            _lockedPeriodsContent.Text = "—";
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            ColumnCount = 2,
            RowCount    = 1,
            BackColor   = NearWhite,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.None
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220f));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.Controls.Add(BuildLeftSidebar(), 0, 0);
        root.Controls.Add(BuildCentrePanel(), 1, 0);
        ContentPanel.Controls.Add(root);
        AddSidebarSupportInfo();
    }

    private Panel BuildLeftSidebar()
    {
        var sidebar = new Panel
        {
            Dock      = DockStyle.Fill,
            BackColor = Color.FromArgb(232, 239, 248),
            Padding   = new Padding(10, 10, 10, 10)
        };

        // Logo
        var logoPb = new PictureBox
        {
            Dock     = DockStyle.Top,
            Height   = 118,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent
        };
        try
        {
            var asm    = System.Reflection.Assembly.GetExecutingAssembly();
            var stream = asm.GetManifestResourceStream("AttendanceApp.UI.Resources.logo.jpg");
            if (stream != null) logoPb.Image = Image.FromStream(stream);
        }
        catch { }

        // Open periods
        var openHdr = MakeHdr("OPEN PERIODS", NavyBlue);
        var openDiv = MakeDiv(MidBlue);
        _openPeriodsContent.Font      = new Font("Consolas", 8.5f);
        _openPeriodsContent.Dock      = DockStyle.Top;
        _openPeriodsContent.Height    = 44;
        _openPeriodsContent.TextAlign = ContentAlignment.MiddleLeft;

        // Locked periods
        var lockedHdr = MakeHdr("LOCKED PERIODS", NavyBlue);
        var lockedDiv = MakeDiv(Color.FromArgb(139, 0, 0));
        _lockedPeriodsContent.Font      = new Font("Consolas", 8.5f);
        _lockedPeriodsContent.Dock      = DockStyle.Top;
        _lockedPeriodsContent.Height    = 44;
        _lockedPeriodsContent.TextAlign = ContentAlignment.MiddleLeft;

        // Version at bottom
        var ver = new Label
        {
            Text      = "Production Version 1.0\nGo-Live: 22 Feb 2026",
            Font      = new Font("Arial", 7.5f, FontStyle.Italic),
            ForeColor = Color.FromArgb(110, 130, 155),
            Dock      = DockStyle.Bottom,
            Height    = 36,
            TextAlign = ContentAlignment.MiddleLeft
        };

        // Add in reverse dock order (Top stacks top-down in order added)
        sidebar.Controls.Add(ver);
        sidebar.Controls.Add(_lockedPeriodsContent);
        sidebar.Controls.Add(lockedDiv);
        sidebar.Controls.Add(lockedHdr);
        sidebar.Controls.Add(Spacer(10));
        sidebar.Controls.Add(_openPeriodsContent);
        sidebar.Controls.Add(openDiv);
        sidebar.Controls.Add(openHdr);
        sidebar.Controls.Add(Spacer(8));
        sidebar.Controls.Add(logoPb);
        return sidebar;
    }

    private Label MakeHdr(string text, Color c) => new Label
    {
        Text = text, Font = new Font("Arial", 8f, FontStyle.Bold),
        ForeColor = c, Dock = DockStyle.Top, Height = 22,
        TextAlign = ContentAlignment.BottomLeft
    };
    private Panel MakeDiv(Color c) => new Panel { Dock = DockStyle.Top, Height = 2, BackColor = c };
    private Panel Spacer(int h)    => new Panel { Dock = DockStyle.Top, Height = h, BackColor = Color.Transparent };

    private Panel BuildCentrePanel()
    {
        var centre = new Panel { Dock = DockStyle.Fill, BackColor = NearWhite };

        var gatewayLbl = new Label
        {
            Text      = "GATEWAY",
            Font      = new Font("Arial", 26f, FontStyle.Bold),
            ForeColor = NavyBlue,
            Dock      = DockStyle.Top,
            Height    = 64,
            TextAlign = ContentAlignment.MiddleCenter
        };

        var underline = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = GoldAccent };

        // Layout: 8% spacer | 48% menu | 44% absentee panel
        var centreGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = NearWhite
        };
        centreGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 8f));
        centreGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48f));
        centreGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));

        var menuFlow = new FlowLayoutPanel
        {
            Dock          = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents  = false,
            // BUG 4 FIX: AutoScroll must be true so that the Utilities section
            // (and any other items near the bottom) is not clipped when the window
            // height is less than the total menu height (~520 px).
            AutoScroll    = true,
            BackColor     = NearWhite,
            Padding       = new Padding(0, 16, 0, 16)
        };

        AddSection(menuFlow, "MASTERS",         new[] { ("Employees",(Action)OpenEmployees), ("AL Opening Balance",(Action)OpenAlOpening), ("User Management",(Action)OpenUserMgmt) });
        AddSection(menuFlow, "TRANSACTIONS",    new[] { ("Daily Attendance Update",(Action)OpenDailyAttendance), ("Planned Leave Entry",(Action)OpenPlannedLeave), ("AL Adjustment",(Action)OpenAdjustment) });
        AddSection(menuFlow, "PERIOD LOCKING",  new[] { ("Lock Date Range",(Action)OpenPeriodLock) });
        AddSection(menuFlow, "REPORTS",         new[] { ("Period Grid",(Action)OpenReportDaily), ("AL Balance",(Action)OpenReportAl), ("Payroll Summary",(Action)OpenReportPayroll) });
        AddSection(menuFlow, "UTILITIES",       new[] { ("Audit Log Viewer",(Action)OpenAuditLog), ("Biometric CSV Import ⊘",(Action)OpenBiometricStub) });

        _absenteePanel = BuildAbsenteePanel();

        centreGrid.Controls.Add(new Panel { BackColor = NearWhite }, 0, 0);
        centreGrid.Controls.Add(menuFlow, 1, 0);
        centreGrid.Controls.Add(_absenteePanel, 2, 0);

        centre.Controls.Add(centreGrid);
        centre.Controls.Add(underline);
        centre.Controls.Add(gatewayLbl);
        return centre;
    }

    private void AddSection(FlowLayoutPanel parent, string heading, (string label, Action action)[] items)
    {
        parent.Controls.Add(new Label
        {
            Text = heading, Font = new Font("Arial", 10f, FontStyle.Bold), ForeColor = NavyBlue,
            AutoSize = false, Width = 380, Height = 30, TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0, 8, 0, 0)
        });
        parent.Controls.Add(new Panel { Width = 380, Height = 1, BackColor = Color.FromArgb(190, 208, 228), Margin = new Padding(0, 0, 0, 3) });

        foreach (var (label, action) in items)
        {
            var p2          = label.Contains('⊘');
            var displayText = label.Replace(" ⊘", "");

            var lnk = new LinkLabel
            {
                Text         = displayText,
                Width        = 380,
                Height       = 26,
                Font         = new Font("Consolas", 10f),
                BackColor    = NearWhite,
                TextAlign    = ContentAlignment.MiddleLeft,
                Padding      = new Padding(10, 0, 0, 0),
                Enabled      = !p2,
                Margin       = new Padding(0, 0, 0, 1),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Cursor       = p2 ? Cursors.Default : Cursors.Hand
            };
            lnk.LinkColor        = p2 ? Color.Gray : MidBlue;
            lnk.ActiveLinkColor  = NavyBlue;
            lnk.VisitedLinkColor = MidBlue;
            lnk.Links.Clear();
            lnk.Links.Add(0, displayText.Length);

            if (!p2) lnk.LinkClicked += (_, _) => action();
            else     new ToolTip().SetToolTip(lnk, "Available in Phase 2");

            parent.Controls.Add(lnk);
        }
        parent.Controls.Add(new Panel { Width = 380, Height = 4, BackColor = NearWhite, Margin = new Padding(0) });
    }

    private void OpenUserManual()
    {
        // BUG 5 FIX: The HANDOFF specifies that UserManual.pdf is embedded as a
        // manifest resource (AttendanceApp.UI/Resources/UserManual.pdf via
        // EmbeddedResource in the .csproj).  The old code only searched the
        // filesystem and never attempted to extract the embedded resource, so it
        // always reported "User Manual not found" on production installs.
        //
        // Strategy: (1) try embedded resource first — extract to a temp file and
        // open it; (2) fall back to the legacy docs\manual.pdf filesystem walk.

        // ── 1. Embedded resource ──────────────────────────────────────────
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        var resourceName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("UserManual.pdf",
                StringComparison.OrdinalIgnoreCase));

        if (resourceName != null)
        {
            try
            {
                using var stream = asm.GetManifestResourceStream(resourceName)!;
                var tempPath = Path.Combine(
                    Path.GetTempPath(), "AttendanceApp_UserManual.pdf");

                using (var file = File.Create(tempPath))
                    stream.CopyTo(file);

                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo
                    {
                        FileName        = tempPath,
                        UseShellExecute = true
                    });
                SetStatus("Opening User Manual...", StatusType.Info);
                return;
            }
            catch (Exception ex)
            {
                SetStatus($"Could not open embedded User Manual: {ex.Message}",
                    StatusType.Error);
                return;
            }
        }

        // ── 2. Filesystem fallback (dev / custom installs) ────────────────
        var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        string? found = null;
        while (dir != null && dir.Parent != null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "manual.pdf");
            if (File.Exists(candidate)) { found = candidate; break; }
            dir = dir.Parent;
        }

        if (found != null)
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo
                    {
                        FileName        = found,
                        UseShellExecute = true
                    });
                SetStatus("Opening User Manual...", StatusType.Info);
            }
            catch (Exception ex)
            {
                SetStatus($"Could not open manual: {ex.Message}", StatusType.Error);
            }
        }
        else
        {
            SetStatus(
                @"User Manual not found. " +
                @"Ensure UserManual.pdf is embedded as a resource in the project, " +
                @"or place manual.pdf in a docs\ folder alongside the app.",
                StatusType.Warning);
        }
    }

    private void AddSidebarSupportInfo()
    {
        var manualLbl = new Label
        {
            Text = "📄 User Manual\nclick to open", Dock = DockStyle.Bottom, Height = 36,
            ForeColor = Color.FromArgb(160, 185, 210), Font = new Font("Arial", 7.5f, FontStyle.Italic),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 2, 2, 2), Cursor = Cursors.Hand
        };
        manualLbl.Click += (_, _) => OpenUserManual();
        FKeySidebar.Controls.Add(manualLbl);
        FKeySidebar.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Color.FromArgb(60, 80, 100) });
        var emailLbl = new Label
        {
            Text = "📧 Queries:\nanil@jabanasfz.dj", Dock = DockStyle.Bottom, Height = 36,
            ForeColor = Color.FromArgb(160, 185, 210), Font = new Font("Arial", 7.5f),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 2, 2, 2), Cursor = Cursors.Hand
        };
        emailLbl.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = "mailto:anil@jabanasfz.dj", UseShellExecute = true }); } catch { } };
        FKeySidebar.Controls.Add(emailLbl);
        FKeySidebar.Controls.Add(new Label
        {
            Text = "-- SUPPORT --", Dock = DockStyle.Bottom, Height = 20,
            ForeColor = GoldAccent, Font = new Font("Consolas", 7.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        });
    }

    private Panel BuildAbsenteePanel()
    {
        // Outer container with margin
        var outer = new Panel
        {
            Dock      = DockStyle.Fill,
            BackColor = NearWhite,
            Padding   = new Padding(0, 16, 16, 16)
        };

        // Card with border
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        card.Paint += (s, e) =>
            e.Graphics.DrawRectangle(new Pen(Color.FromArgb(180, 200, 220), 1),
                new Rectangle(0, 0, card.Width - 1, card.Height - 1));

        // Navy header bar
        var hdrBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = NavyBlue, Padding = new Padding(10, 0, 10, 0) };
        var hdrLabel = new Label
        {
            Text = "TODAY'S ATTENDANCE", Font = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = Color.White, Dock = DockStyle.Left, Width = 200,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var dateLabel = new Label
        {
            Text = $"{DateTime.Today:ddd, dd MMM yyyy}", Font = new Font("Arial", 8f),
            ForeColor = GoldAccent, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight
        };
        hdrBar.Controls.Add(dateLabel);
        hdrBar.Controls.Add(hdrLabel);

        // Scrollable list
        var listPanel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White, Padding = new Padding(10, 8, 10, 8) };

        // Footer
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = Color.FromArgb(240, 244, 250), Padding = new Padding(10, 0, 10, 0) };
        footer.Paint += (s, e) =>
            e.Graphics.DrawLine(new Pen(Color.FromArgb(180, 200, 220), 1), 0, 0, footer.Width, 0);

        var summaryLabel = new Label
        {
            Name = "summaryLabel", Text = "", Font = new Font("Consolas", 7.5f),
            ForeColor = Color.FromArgb(80, 100, 130), Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var refreshLnk = new LinkLabel
        {
            Text = "↻ Refresh", Font = new Font("Arial", 8f), Dock = DockStyle.Right,
            Width = 65, LinkBehavior = LinkBehavior.HoverUnderline,
            Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleRight
        };
        refreshLnk.LinkColor = MidBlue;
        refreshLnk.Links.Clear();
        refreshLnk.Links.Add(0, 9);
        refreshLnk.LinkClicked += (_, _) => RefreshAbsentees(listPanel, summaryLabel);

        var copyLnk = new LinkLabel
        {
            Text         = "⎘ Copy",
            Font         = new Font("Arial", 8f),
            Dock         = DockStyle.Right,
            Width        = 55,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Cursor       = Cursors.Hand,
            TextAlign    = ContentAlignment.MiddleRight
        };
        copyLnk.LinkColor = MidBlue;
        copyLnk.Links.Clear();
        copyLnk.Links.Add(0, 6);
        copyLnk.LinkClicked += (_, _) => CopyAttendanceToClipboard(summaryLabel.Text);

        footer.Controls.Add(summaryLabel);
        footer.Controls.Add(refreshLnk);
        footer.Controls.Add(copyLnk);

        card.Controls.Add(listPanel);
        card.Controls.Add(footer);
        card.Controls.Add(hdrBar);
        outer.Controls.Add(card);

        RefreshAbsentees(listPanel, summaryLabel);
        return outer;
    }

    private void RefreshAbsentees(Panel listPanel, Label summaryLabel)
    {
        listPanel.Controls.Clear();
        try
        {
            var empRepo  = new EmployeeRepository(DbFactory);
            var attRepo  = new AttendanceRepository(DbFactory);
            var today    = DateOnly.FromDateTime(DateTime.Today);
            var active   = empRepo.GetAll(activeOnly: true).ToList();
            var records  = attRepo.GetForDate(today).ToDictionary(r => r.EmployeeId);

            // Group employees by status
            var byStatus = new Dictionary<string, List<Employee>>();
            var notEntered = new List<Employee>();

            foreach (var e in active)
            {
                if (records.TryGetValue(e.Id, out var r))
                {
                    var key = r.Status.ToString();
                    if (key != "PR") // exclude present
                    {
                        if (!byStatus.ContainsKey(key)) byStatus[key] = new();
                        byStatus[key].Add(e);
                    }
                }
                else
                {
                    notEntered.Add(e);
                }
            }

            var totalNonPresent = byStatus.Values.Sum(v => v.Count) + notEntered.Count;
            var present = active.Count - totalNonPresent;

            // Use a FlowLayoutPanel so width doesn't matter at construction time
            var flow = new FlowLayoutPanel
            {
                Dock          = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                AutoSize      = false,
                BackColor     = Color.White
            };
            listPanel.Controls.Add(flow);

            void AddGroupHeader(string text, Color color)
            {
                flow.Controls.Add(new Label
                {
                    Text      = text,
                    Font      = new Font("Arial", 8f, FontStyle.Bold),
                    ForeColor = color,
                    Width     = 300,
                    Height    = 20,
                    Margin    = new Padding(0, 6, 0, 0)
                });
            }

            void AddEmployeeRow(string empCode, string name, Color color)
            {
                flow.Controls.Add(new Label
                {
                    Text      = $"  {empCode}  {name}",
                    Font      = new Font("Consolas", 8.5f),
                    ForeColor = color,
                    Width     = 300,
                    Height    = 19,
                    Margin    = new Padding(4, 0, 0, 0)
                });
            }

            // Define display order, labels and colours for each status
            var statusConfig = new (string key, string label, Color hdrColor, Color rowColor)[]
            {
                ("AB",  "ABSENT",          Color.FromArgb(139, 0,   0),   Color.FromArgb(180, 0,   0)),
                ("AL",  "ANNUAL LEAVE",    Color.FromArgb(0,   90,  160),  Color.FromArgb(0,   110, 190)),
                ("ML",  "MATERNITY LEAVE", Color.FromArgb(120, 0,   120),  Color.FromArgb(150, 0,   150)),
                ("MED", "MEDICAL LEAVE",   Color.FromArgb(0,   110, 80),   Color.FromArgb(0,   140, 100)),
                ("FL",  "FAMILY LEAVE",    Color.FromArgb(130, 80,  0),    Color.FromArgb(160, 100, 0)),
            };

            foreach (var (key, label, hdrColor, rowColor) in statusConfig)
            {
                if (!byStatus.TryGetValue(key, out var group) || group.Count == 0) continue;
                AddGroupHeader($"{label} ({key}) — {group.Count}", hdrColor);
                foreach (var e in group)
                    AddEmployeeRow(e.EmpCode, e.FullName, rowColor);
            }

            if (notEntered.Count > 0)
            {
                AddGroupHeader($"NOT YET ENTERED — {notEntered.Count}", Color.FromArgb(100, 100, 100));
                foreach (var e in notEntered)
                    AddEmployeeRow(e.EmpCode, e.FullName, Color.FromArgb(130, 130, 130));
            }

            if (totalNonPresent == 0 && notEntered.Count == 0)
            {
                flow.Controls.Add(new Label
                {
                    Text      = "✓ All employees present",
                    Font      = new Font("Arial", 8.5f, FontStyle.Italic),
                    ForeColor = Color.FromArgb(30, 126, 52),
                    Width     = 300,
                    Height    = 24,
                    Margin    = new Padding(0, 10, 0, 0)
                });
            }

            summaryLabel.Text = $"{byStatus.GetValueOrDefault("AB")?.Count ?? 0} absent  |  {notEntered.Count} not entered  |  {present} present";
        }
        catch (Exception ex)
        {
            var errLbl = new Label
            {
                Text = $"Could not load: {ex.Message}",
                Font = new Font("Arial", 8f), ForeColor = Color.Gray,
                Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.TopLeft
            };
            listPanel.Controls.Add(errLbl);
        }
    }

    private void CopyAttendanceToClipboard(string summary)
    {
        try
        {
            var empRepo    = new EmployeeRepository(DbFactory);
            var attRepo    = new AttendanceRepository(DbFactory);
            var today      = DateOnly.FromDateTime(DateTime.Today);
            var active     = empRepo.GetAll(activeOnly: true).ToList();
            var records    = attRepo.GetForDate(today).ToDictionary(r => r.EmployeeId);

            var byStatus   = new Dictionary<string, List<Employee>>();
            var notEntered = new List<Employee>();

            foreach (var e in active)
            {
                if (records.TryGetValue(e.Id, out var r))
                {
                    var key = r.Status.ToString();
                    if (key != "PR") { if (!byStatus.ContainsKey(key)) byStatus[key] = new(); byStatus[key].Add(e); }
                }
                else notEntered.Add(e);
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"JABAN'AS FREE ZONE FZE");
            sb.AppendLine($"ATTENDANCE SUMMARY — {today:dddd, dd MMM yyyy}");
            sb.AppendLine(new string('─', 40));

            var statusConfig = new (string key, string label)[]
            {
                ("AB",  "ABSENT"),
                ("AL",  "ANNUAL LEAVE"),
                ("ML",  "MATERNITY LEAVE"),
                ("MED", "MEDICAL LEAVE"),
                ("FL",  "FAMILY LEAVE"),
            };

            foreach (var (key, label) in statusConfig)
            {
                if (!byStatus.TryGetValue(key, out var group) || group.Count == 0) continue;
                sb.AppendLine($"\n{label} ({key}) — {group.Count}");
                foreach (var e in group)
                    sb.AppendLine($"  {e.EmpCode,-8}  {e.FullName}");
            }

            if (notEntered.Count > 0)
            {
                sb.AppendLine($"\nNOT YET ENTERED — {notEntered.Count}");
                foreach (var e in notEntered)
                    sb.AppendLine($"  {e.EmpCode,-8}  {e.FullName}");
            }

            sb.AppendLine($"\n{new string('─', 40)}");
            sb.AppendLine(summary);

            Clipboard.SetText(sb.ToString());
            SetStatus("✓ Attendance summary copied to clipboard", StatusType.Success);
        }
        catch (Exception ex)
        {
            SetStatus($"Copy failed: {ex.Message}", StatusType.Error);
        }
    }

    private void OpenEmployees()       { using var f = new EmployeesForm(DbFactory, _currentUser);      f.ShowDialog(this); }
    private void OpenAlOpening()       { using var f = new AlOpeningBalanceForm(DbFactory, _currentUser); f.ShowDialog(this); }
    private void OpenUserMgmt()
    {
        if (!_currentUser.Equals("admin", StringComparison.OrdinalIgnoreCase))
        { SetStatus("User Management is restricted to ADMIN role.", StatusType.Error); return; }
        using var f = new UserManagementForm(DbFactory, _currentUser); f.ShowDialog(this);
    }
    private void OpenDailyAttendance() { using var f = new DailyAttendanceForm(DbFactory, _currentUser); f.ShowDialog(this); }
    private void OpenPlannedLeave()    { using var f = new PlannedLeaveForm(DbFactory, _currentUser);    f.ShowDialog(this); }
    private void OpenAdjustment()      { using var f = new AlAdjustmentForm(DbFactory, _currentUser);    f.ShowDialog(this); }
    private void OpenPeriodLock()      { using var f = new PeriodLockForm(DbFactory, _currentUser);      f.ShowDialog(this); }
    private void OpenReportDaily()     { using var f = new PeriodGridForm(DbFactory);                    f.ShowDialog(this); }
    private void OpenReportAl()        { using var f = new AlBalanceReportForm(DbFactory);               f.ShowDialog(this); }
    private void OpenReportPayroll()   { using var f = new PayrollSummaryForm(DbFactory);                f.ShowDialog(this); }
    private void OpenAuditLog()        { using var f = new AuditLogViewerForm(DbFactory);                f.ShowDialog(this); }
    private void OpenBiometricStub()   { /* Phase 2 */ }

    private void ChangeUser()
    {
        using var f = new UserSelectionForm(DbFactory);
        if (f.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(f.SelectedUser))
        {
            _currentUser = f.SelectedUser;
            UpdateUserContext();
            SetStatus($"Session started as: {_currentUser}", StatusType.Success);
        }
    }

    private void ConfirmQuit()
    {
        using var dlg = new QuitConfirmForm();
        if (dlg.ShowDialog(this) == DialogResult.Yes)
            Application.Exit();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F1)     { OpenUserManual(); return true; }
        if (keyData == Keys.F3)     { ChangeUser();     return true; }
        if (keyData == Keys.Escape) { ConfirmQuit();    return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

}
