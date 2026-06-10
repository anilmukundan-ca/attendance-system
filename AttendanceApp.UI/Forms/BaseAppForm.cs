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
    protected Panel TitleBarPanel    { get; } = new() { Dock = DockStyle.Top, Height = 64, BackColor = NavyBlue };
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
        AppTitleLabel.Text      = "JABAN'AS FREE ZONE FZE\nEMPLOYEE ATTENDANCE AND LEAVE SYSTEM";
        AppTitleLabel.ForeColor = Color.White;
        AppTitleLabel.Font      = new Font("Arial", 11f, FontStyle.Bold);
        AppTitleLabel.AutoSize  = false;
        AppTitleLabel.Dock      = DockStyle.Left;
        AppTitleLabel.Width     = 700;
        AppTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
        AppTitleLabel.Padding   = new Padding(12, 6, 0, 6);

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
        UserContextLabel.Text = $"DATE: {DateTime.Today:ddd, dd MMM yyyy}";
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

    /// <summary>Add an F-key row to the sidebar. Pass an action to make it clickable.</summary>
    protected void AddFKey(string key, string label, bool enabled = true, Action? onClick = null)
    {
        var clickable = enabled && onClick != null;

        var row = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 30,
            Padding   = new Padding(4, 2, 4, 2),
            BackColor = DarkPanel,
            Cursor    = clickable ? Cursors.Hand : Cursors.Default
        };

        // Key badge — styled as a box with border
        var keyBadge = new Panel
        {
            Width     = 58,
            Height    = 22,
            Left      = 4,
            Top       = 4,
            BackColor = Color.FromArgb(45, 65, 88),
            Cursor    = clickable ? Cursors.Hand : Cursors.Default
        };
        keyBadge.Paint += (s, e) =>
        {
            // Draw border around badge
            var pen = new Pen(enabled ? GoldAccent : Color.Gray, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, keyBadge.Width - 1, keyBadge.Height - 1);
            pen.Dispose();
            // Draw key text centred
            var brush = new SolidBrush(enabled ? GoldAccent : Color.Gray);
            var fmt   = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            e.Graphics.DrawString(key, new Font("Consolas", 8f, FontStyle.Bold),
                brush, new RectangleF(0, 0, keyBadge.Width, keyBadge.Height), fmt);
            brush.Dispose();
        };

        // Description label
        var descLbl = new Label
        {
            Text      = label,
            Left      = 68,
            Top       = 4,
            Width     = row.Width - 72,
            Height    = 22,
            Anchor    = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top,
            ForeColor = enabled ? Color.White : Color.Gray,
            Font      = new Font("Consolas", 8.5f),
            TextAlign = ContentAlignment.MiddleLeft,
            Cursor    = clickable ? Cursors.Hand : Cursors.Default,
            BackColor = Color.Transparent
        };

        // Hover highlight when clickable
        if (clickable)
        {
            var normalBack  = DarkPanel;
            var badgeNormal = Color.FromArgb(45, 65, 88);
            var hoverBack   = Color.FromArgb(55, 85, 115);
            var badgeHover  = Color.FromArgb(30, 80, 130);

            void SetHover(bool hover)
            {
                row.BackColor     = hover ? hoverBack  : normalBack;
                keyBadge.BackColor = hover ? badgeHover : badgeNormal;
                keyBadge.Invalidate(); // repaint border/text
            }

            row.MouseEnter     += (_, _) => SetHover(true);
            row.MouseLeave     += (_, _) => SetHover(false);
            keyBadge.MouseEnter += (_, _) => SetHover(true);
            keyBadge.MouseLeave += (_, _) => SetHover(false);
            descLbl.MouseEnter += (_, _) => SetHover(true);
            descLbl.MouseLeave += (_, _) => SetHover(false);

            row.Click      += (_, _) => onClick!();
            keyBadge.Click += (_, _) => onClick!();
            descLbl.Click  += (_, _) => onClick!();
        }

        row.Controls.Add(keyBadge);
        row.Controls.Add(descLbl);
        FKeySidebar.Controls.Add(row);
        FKeySidebar.Controls.SetChildIndex(row, 0);
    }
}

public enum StatusType { Info, Success, Warning, Error, Locked }
