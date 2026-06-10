using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Period Locking › Lock Date Range [ADMIN ONLY]
///
/// Per UX Spec §3.5 and Blueprint §4 Algorithm 4:
///   F5  = seed preview (shows count, no commit)
///   F9  = LOCK RANGE (irreversible — shows modal confirmation first)
///   Esc = back
///
/// The screen is intentionally sparse to force deliberate action.
/// </summary>
public class PeriodLockForm : BaseAppForm
{
    private readonly PeriodLockService _svc;
    private readonly string _currentUser;

    private readonly TextBox _txtFrom      = new();
    private readonly TextBox _txtTo        = new();
    private readonly Label   _seedPreview  = new();
    private readonly DataGridView _lockGrid = new();

    private int _lastSeedPreview = -1; // -1 = not yet previewed

    public PeriodLockForm(DbConnectionFactory factory, string currentUser = "admin")
        : base(factory, "PERIOD LOCKING › LOCK DATE RANGE [ADMIN ONLY]")
    {
        _currentUser = currentUser;
        var lockRepo = new PeriodLockRepository(factory);
        var audit    = new AuditRepository(factory);
        _svc         = new PeriodLockService(lockRepo, audit);

        Text = "Period Locking › Lock Date Range";
        BuildLayout();
        RegisterFKeys();
        LoadExistingLocks();
        SetStatus("Enter date range. F5 = Seed Preview. F9 = LOCK (irreversible).", StatusType.Warning);
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(32, 20, 32, 12);

        // ── Warning banner ────────────────────────────────────────────────
        var warnBanner = new Label
        {
            Text      = "⚠  THIS ACTION IS PERMANENT AND CANNOT BE REVERSED",
            Dock      = DockStyle.Top,
            Height    = 36,
            Font      = new Font("Arial", 10f, FontStyle.Bold),
            ForeColor = ErrorRed,
            BackColor = Color.FromArgb(255, 235, 235),
            TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle
        };

        // ── Form fields ───────────────────────────────────────────────────
        var form = new TableLayoutPanel
        {
            Dock        = DockStyle.Top,
            AutoSize    = true,
            ColumnCount = 2,
            RowCount    = 4,
            Padding     = new Padding(0, 16, 0, 16)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));

        void AddRow(int row, string label, Control ctrl)
        {
            var lbl = new Label
            {
                Text      = label,
                Font      = new Font("Arial", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(74, 85, 104),
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Padding   = new Padding(0, 0, 12, 0)
            };
            form.Controls.Add(lbl, 0, row);

            if (ctrl is TextBox tb)
            {
                tb.Font        = new Font("Consolas", 10f);
                tb.BackColor   = CreamInput;
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.Width       = 160;
            }
            var wrap = new Panel { Dock = DockStyle.Fill, Height = 32, Padding = new Padding(0, 3, 0, 3) };
            wrap.Controls.Add(ctrl);
            form.Controls.Add(wrap, 1, row);
        }

        // BUG 1 FIX: display format is DD-MM-YYYY, not YYYY-MM-DD
        SetPlaceholder(_txtFrom, "DD-MM-YYYY");
        SetPlaceholder(_txtTo,   "DD-MM-YYYY");

        AddRow(0, "From Date :", _txtFrom);
        AddRow(1, "To Date :",   _txtTo);

        // Seed preview row
        _seedPreview.Text      = "[ Press F5 to preview how many missing PR days will be seeded ]";
        _seedPreview.Font      = new Font("Consolas", 9f);
        _seedPreview.ForeColor = Color.Gray;
        _seedPreview.AutoSize  = false;
        _seedPreview.Dock      = DockStyle.Fill;
        _seedPreview.Height    = 28;
        _seedPreview.TextAlign = ContentAlignment.MiddleLeft;
        AddRow(2, "Seed Preview :", _seedPreview);

        // ── Existing locked periods grid ──────────────────────────────────
        var gridLabel = new Label
        {
            Text      = "EXISTING LOCKED PERIODS",
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = NavyBlue,
            Dock      = DockStyle.Top,
            Height    = 24,
            Padding   = new Padding(0, 8, 0, 0)
        };

        _lockGrid.Dock                  = DockStyle.Fill;
        _lockGrid.ReadOnly              = true;
        _lockGrid.AllowUserToAddRows    = false;
        _lockGrid.AllowUserToDeleteRows = false;
        _lockGrid.MultiSelect           = false;
        _lockGrid.SelectionMode         = DataGridViewSelectionMode.FullRowSelect;
        _lockGrid.RowHeadersVisible     = false;
        _lockGrid.Font                  = new Font("Consolas", 9f);
        _lockGrid.BackgroundColor       = NearWhite;
        _lockGrid.BorderStyle           = BorderStyle.FixedSingle;
        _lockGrid.ColumnHeadersHeight   = 26;

        _lockGrid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _lockGrid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _lockGrid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _lockGrid.EnableHeadersVisualStyles = false;
        _lockGrid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _lockGrid.DefaultCellStyle.SelectionForeColor = Color.Black;

        _lockGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "From",     HeaderText = "From Date",  Width = 110 });
        _lockGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "To",       HeaderText = "To Date",    Width = 110 });
        _lockGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LockedBy", HeaderText = "Locked By",  Width = 120 });
        _lockGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "LockedAt", HeaderText = "Locked At",  AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        ContentPanel.Controls.Add(_lockGrid);
        ContentPanel.Controls.Add(gridLabel);
        ContentPanel.Controls.Add(form);
        ContentPanel.Controls.Add(warnBanner);
    }

    private void RegisterFKeys()
    {
        AddFKey("Esc", "Back",             onClick: Close);
        AddFKey("F9",  "LOCK RANGE (final)", onClick: InitiateLock);
        AddFKey("F5",  "Seed Preview",       onClick: RunSeedPreview);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════════

    private void LoadExistingLocks()
    {
        _lockGrid.Rows.Clear();
        foreach (var (from, to, by, at) in _svc.GetAllLockedPeriods())
        {
            _lockGrid.Rows.Add(
                from.ToString("dd-MM-yyyy"),
                to.ToString("dd-MM-yyyy"),
                by,
                at);
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5:
                RunSeedPreview();
                return true;
            case Keys.F9:
                InitiateLock();
                return true;
            case Keys.Escape:
                Close();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ══════════════════════════════════════════════════════════════════════
    // F5 — SEED PREVIEW
    // ══════════════════════════════════════════════════════════════════════

    private void RunSeedPreview()
    {
        if (!TryParseDates(out var from, out var to)) return;

        var (count, error) = _svc.PreviewSeed(from, to);
        if (!string.IsNullOrEmpty(error)) { SetStatus(error, StatusType.Error); return; }

        _lastSeedPreview = count;
        _seedPreview.Text      = $"{count} PR record(s) will be inserted for missing employed days.";
        _seedPreview.ForeColor = count > 0 ? WarnAmber : SuccessGreen;
        SetStatus($"Seed preview: {count} PR records will be inserted for {from:dd-MM-yyyy} to {to:dd-MM-yyyy}", StatusType.Warning);
    }

    // ══════════════════════════════════════════════════════════════════════
    // F9 — LOCK (with modal confirmation)
    // ══════════════════════════════════════════════════════════════════════

    private void InitiateLock()
    {
        if (!TryParseDates(out var from, out var to)) return;

        // Check for overlap before showing modal
        var lockRepo = new PeriodLockRepository(DbFactory);
        if (lockRepo.HasOverlap(from, to))
        {
            SetStatus("Error: This date range overlaps an existing locked period.", StatusType.Error);
            return;
        }

        // Show modal confirmation
        using var modal = new LockConfirmModal(from, to, _lastSeedPreview);
        var result = modal.ShowDialog(this);

        if (result != DialogResult.OK) return;

        // Execute
        var (ok, error, seeded, reviewed) = _svc.LockRange(from, to, _currentUser);
        if (!ok)
        {
            SetStatus(error, StatusType.Error);
            return;
        }

        // Reset form
        _txtFrom.Text      = "";
        _txtTo.Text        = "";
        _seedPreview.Text  = "[ Press F5 to preview how many missing PR days will be seeded ]";
        _seedPreview.ForeColor = Color.Gray;
        _lastSeedPreview   = -1;

        SetStatus($"Locked successfully: {seeded} day(s) seeded, {reviewed} row(s) reviewed.", StatusType.Success);
        LoadExistingLocks();
    }

    // ══════════════════════════════════════════════════════════════════════
    // HELPERS
    // ══════════════════════════════════════════════════════════════════════

    private bool TryParseDates(out DateOnly from, out DateOnly to)
    {
        from = default; to = default;
        var fromText = _txtFrom.Text.Trim();
        var toText   = _txtTo.Text.Trim();

        if (fromText == "DD-MM-YYYY" || string.IsNullOrWhiteSpace(fromText))
        {
            SetStatus("From Date is required (DD-MM-YYYY).", StatusType.Error);
            _txtFrom.Focus(); return false;
        }
        if (toText == "DD-MM-YYYY" || string.IsNullOrWhiteSpace(toText))
        {
            SetStatus("To Date is required (DD-MM-YYYY).", StatusType.Error);
            _txtTo.Focus(); return false;
        }
        if (!DateOnly.TryParseExact(fromText, "dd-MM-yyyy", null,
            System.Globalization.DateTimeStyles.None, out from))
        {
            SetStatus("From Date format must be DD-MM-YYYY.", StatusType.Error);
            _txtFrom.Focus(); return false;
        }
        if (!DateOnly.TryParseExact(toText, "dd-MM-yyyy", null,
            System.Globalization.DateTimeStyles.None, out to))
        {
            SetStatus("To Date format must be DD-MM-YYYY.", StatusType.Error);
            _txtTo.Focus(); return false;
        }
        if (to < from)
        {
            SetStatus("To Date cannot be before From Date.", StatusType.Error);
            return false;
        }
        return true;
    }

    private static void SetPlaceholder(TextBox tb, string placeholder)
    {
        tb.ForeColor = Color.Gray;
        tb.Text      = placeholder;
        tb.GotFocus  += (_, _) => { if (tb.Text == placeholder) { tb.Text = ""; tb.ForeColor = Color.Black; } };
        tb.LostFocus += (_, _) => { if (string.IsNullOrEmpty(tb.Text)) { tb.Text = placeholder; tb.ForeColor = Color.Gray; } };
    }
}

// ══════════════════════════════════════════════════════════════════════════
// LOCK CONFIRMATION MODAL
// Per UX Spec §2.2: centred, greyed background, Enter=confirm, Esc=cancel
// ══════════════════════════════════════════════════════════════════════════

public class LockConfirmModal : Form
{
    public LockConfirmModal(DateOnly from, DateOnly to, int seedCount)
    {
        Text            = "CONFIRM LOCK RANGE";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox     = false;
        MinimizeBox     = false;
        StartPosition   = FormStartPosition.CenterParent;
        Size            = new Size(420, 240);
        BackColor       = Color.White;

        var title = new Label
        {
            Text      = "CONFIRM LOCK RANGE",
            Dock      = DockStyle.Top,
            Height    = 36,
            Font      = new Font("Arial", 11f, FontStyle.Bold),
            ForeColor = ColorTranslator.FromHtml("#1B3A6B"),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(240, 244, 252)
        };

        var warning = new Label
        {
            Text      = "This action is IRREVERSIBLE.",
            Dock      = DockStyle.Top,
            Height    = 28,
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            ForeColor = ColorTranslator.FromHtml("#8B0000"),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var details = new Label
        {
            Text = $"Lock {from:dd-MM-yyyy}  to  {to:dd-MM-yyyy}?\n\n" +
                   (seedCount >= 0
                       ? $"{seedCount} missing PR day(s) will be seeded."
                       : "Missing PR days will be seeded automatically."),
            Dock      = DockStyle.Top,
            Height    = 60,
            Font      = new Font("Consolas", 9f),
            ForeColor = Color.FromArgb(30, 30, 30),
            TextAlign = ContentAlignment.MiddleCenter
        };

        var btnPanel = new Panel { Dock = DockStyle.Bottom, Height = 48 };

        var btnConfirm = new Button
        {
            Text         = "[ Enter ]  Confirm",
            Width        = 150, Height = 34,
            Left         = 40, Top = 7,
            Font         = new Font("Consolas", 9f, FontStyle.Bold),
            BackColor    = ColorTranslator.FromHtml("#1B3A6B"),
            ForeColor    = Color.White,
            FlatStyle    = FlatStyle.Flat,
            DialogResult = DialogResult.OK
        };
        btnConfirm.FlatAppearance.BorderSize = 0;

        var btnCancel = new Button
        {
            Text         = "[ Esc ]  Cancel",
            Width        = 140, Height = 34,
            Left         = 210, Top = 7,
            Font         = new Font("Consolas", 9f),
            BackColor    = Color.FromArgb(220, 220, 220),
            FlatStyle    = FlatStyle.Flat,
            DialogResult = DialogResult.Cancel
        };
        btnCancel.FlatAppearance.BorderSize = 0;

        btnPanel.Controls.AddRange(new Control[] { btnConfirm, btnCancel });

        AcceptButton = btnConfirm;
        CancelButton = btnCancel;

        Controls.AddRange(new Control[] { btnPanel, details, warning, title });
    }
}
