using AttendanceApp.Data;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Base form implementing the 4-zone layout defined in the UX Specification:
///   Zone 1 – Title bar (navy top + mid-blue path row)
///   Zone 2 – Main content area (75% width, near-white background)
///   Zone 3 – F-key sidebar (25% right panel)
///   Zone 4 – Status bar (full-width, dark background)
/// All screens inherit from this class.
/// </summary>
public class BaseAppForm : Form
{
    // ── Colours (from UX Spec §1.2) ─────────────────────────────────────
    protected static readonly Color NavyBlue    = ColorTranslator.FromHtml("#1B3A6B");
    protected static readonly Color MidBlue     = ColorTranslator.FromHtml("#2E5F9E");
    protected static readonly Color GoldAccent  = ColorTranslator.FromHtml("#F0A500");
    protected static readonly Color NearWhite   = ColorTranslator.FromHtml("#F5F7FA");
    protected static readonly Color DarkPanel   = ColorTranslator.FromHtml("#2C3E50");
    protected static readonly Color ErrorRed    = ColorTranslator.FromHtml("#8B0000");
    protected static readonly Color SuccessGreen = ColorTranslator.FromHtml("#1E7E34");
    protected static readonly Color WarnAmber   = ColorTranslator.FromHtml("#856404");
    protected static readonly Color CreamInput  = ColorTranslator.FromHtml("#FFFACD");

    // ── Layout panels ───────────────────────────────────────────────────
    protected Panel TitleBarPanel    { get; } = new() { Dock = DockStyle.Top, Height = 56, BackColor = NavyBlue };
    protected Panel SubTitlePanel    { get; } = new() { Dock = DockStyle.Top, Height = 28, BackColor = MidBlue };
    protected Panel ContentPanel     { get; } = new() { Dock = DockStyle.Fill, BackColor = NearWhite };
    protected Panel FKeySidebar      { get; } = new() { Dock = DockStyle.Right, Width = 180, BackColor = DarkPanel };
    protected Panel StatusBarPanel   { get; } = new() { Dock = DockStyle.Bottom, Height = 24, BackColor = DarkPanel };

    // ── Common controls ─────────────────────────────────────────────────
    protected Label AppTitleLabel    { get; } = new();
    protected Label ScreenPathLabel  { get; } = new();
    protected Label UserContextLabel { get; } = new();
    protected Label StatusLabel      { get; } = new();

    protected DbConnectionFactory DbFactory { get; }

    public BaseAppForm(DbConnectionFactory factory, string screenPath)
    {
        DbFactory = factory;
        InitializeLayout(screenPath);
    }

    private void InitializeLayout(string screenPath)
    {
        // Form defaults
        Font          = new Font("Arial", 9f);
        BackColor     = NearWhite;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize   = new Size(1024, 640);
        Size          = new Size(1280, 768);

        // ── Zone 1: Navy title bar ──────────────────────────────────────
        AppTitleLabel.Text      = "EMPLOYEE ATTENDANCE & ANNUAL LEAVE SYSTEM";
        AppTitleLabel.ForeColor = Color.White;
        AppTitleLabel.Font      = new Font("Arial", 11f, FontStyle.Bold);
        AppTitleLabel.AutoSize  = false;
        AppTitleLabel.Dock      = DockStyle.Left;
        AppTitleLabel.Width     = 700;
        AppTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        AppTitleLabel.Padding   = new Padding(12, 0, 0, 0);

        UserContextLabel.ForeColor = Color.White;
        UserContextLabel.Font      = new Font("Arial", 8f);
        UserContextLabel.AutoSize  = false;
        UserContextLabel.Dock      = DockStyle.Right;
        UserContextLabel.Width     = 360;
        UserContextLabel.TextAlign = ContentAlignment.MiddleRight;
        UserContextLabel.Padding   = new Padding(0, 0, 12, 0);

        TitleBarPanel.Controls.Add(AppTitleLabel);
        TitleBarPanel.Controls.Add(UserContextLabel);

        // ── Zone 1b: Mid-blue screen path row ──────────────────────────
        ScreenPathLabel.Text      = screenPath;
        ScreenPathLabel.ForeColor = Color.White;
        ScreenPathLabel.Font      = new Font("Consolas", 10f, FontStyle.Bold);
        ScreenPathLabel.Dock      = DockStyle.Fill;
        ScreenPathLabel.TextAlign = ContentAlignment.MiddleLeft;
        ScreenPathLabel.Padding   = new Padding(12, 0, 0, 0);

        SubTitlePanel.Controls.Add(ScreenPathLabel);

        // ── Zone 4: Status bar ─────────────────────────────────────────
        StatusLabel.ForeColor  = Color.White;
        StatusLabel.Font       = new Font("Consolas", 9f);
        StatusLabel.Dock       = DockStyle.Fill;
        StatusLabel.TextAlign  = ContentAlignment.MiddleLeft;
        StatusLabel.Padding    = new Padding(8, 0, 0, 0);

        StatusBarPanel.Controls.Add(StatusLabel);

        // ── Zone 3: F-key sidebar (placeholder rows added by subclass) ─
        FKeySidebar.Padding = new Padding(4);

        // ── Zone 2: Content area wraps remaining space ─────────────────
        var middleContainer = new Panel { Dock = DockStyle.Fill };
        middleContainer.Controls.Add(ContentPanel);
        middleContainer.Controls.Add(FKeySidebar);

        // ── Wire up form ───────────────────────────────────────────────
        Controls.Add(middleContainer);
        Controls.Add(SubTitlePanel);
        Controls.Add(TitleBarPanel);
        Controls.Add(StatusBarPanel);

        UpdateUserContext();
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    protected virtual void UpdateUserContext()
    {
        UserContextLabel.Text = $"DATE: {DateTime.Today:ddd, dd MMM yyyy}   F3: Change User";
    }

    /// <summary>Show a success message (green) in the status bar.</summary>
    protected void SetStatus(string message, StatusType type = StatusType.Info)
    {
        StatusLabel.ForeColor = type switch
        {
            StatusType.Success => ColorTranslator.FromHtml("#28A745"),
            StatusType.Warning => GoldAccent,
            StatusType.Error   => ErrorRed,
            StatusType.Locked  => ErrorRed,
            _                  => Color.White
        };
        StatusLabel.Text = message;
    }

    /// <summary>Add an F-key row to the sidebar.</summary>
    protected void AddFKey(string key, string label, bool enabled = true)
    {
        var row = new Panel { Dock = DockStyle.Top, Height = 28, Padding = new Padding(2) };

        var keyLbl = new Label
        {
            Text      = key,
            Width     = 32,
            Dock      = DockStyle.Left,
            ForeColor = enabled ? GoldAccent : Color.Gray,
            Font      = new Font("Consolas", 9f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        var descLbl = new Label
        {
            Text      = label,
            Dock      = DockStyle.Fill,
            ForeColor = enabled ? Color.White : Color.Gray,
            Font      = new Font("Consolas", 9f),
            TextAlign = ContentAlignment.MiddleLeft
        };

        row.Controls.Add(descLbl);
        row.Controls.Add(keyLbl);
        FKeySidebar.Controls.Add(row);
        // Sidebar stacks top-down; insert at top so items appear in order
        FKeySidebar.Controls.SetChildIndex(row, 0);
    }
}

public enum StatusType { Info, Success, Warning, Error, Locked }
