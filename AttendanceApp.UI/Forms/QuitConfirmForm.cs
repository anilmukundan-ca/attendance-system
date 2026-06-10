namespace AttendanceApp.UI.Forms;

/// <summary>
/// Small confirmation dialog shown when user presses Esc or clicks Quit on Gateway.
/// Returns DialogResult.Yes to quit, DialogResult.No to cancel.
/// </summary>
public class QuitConfirmForm : Form
{
    private static readonly Color NavyBlue   = ColorTranslator.FromHtml("#1B3A6B");
    private static readonly Color MidBlue    = ColorTranslator.FromHtml("#2E5F9E");
    private static readonly Color GoldAccent = ColorTranslator.FromHtml("#F0A500");
    private static readonly Color DarkPanel  = ColorTranslator.FromHtml("#2C3E50");
    private static readonly Color NearWhite  = ColorTranslator.FromHtml("#F5F7FA");

    public QuitConfirmForm()
    {
        Text            = "Quit";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition   = FormStartPosition.CenterParent;
        Size            = new Size(320, 160);
        MaximizeBox     = false;
        MinimizeBox     = false;
        BackColor       = NearWhite;

        BuildLayout();
    }

    private void BuildLayout()
    {
        // Navy header
        var header = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 36,
            BackColor = NavyBlue
        };
        var title = new Label
        {
            Text      = "CONFIRM QUIT",
            Dock      = DockStyle.Fill,
            ForeColor = Color.White,
            Font      = new Font("Consolas", 10f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        header.Controls.Add(title);

        // Message
        var msg = new Label
        {
            Text      = "Are you sure you want to quit?",
            Dock      = DockStyle.Fill,
            Font      = new Font("Arial", 10f),
            ForeColor = NavyBlue,
            TextAlign = ContentAlignment.MiddleCenter
        };

        // Button bar
        var btnPanel = new Panel
        {
            Dock      = DockStyle.Bottom,
            Height    = 46,
            BackColor = DarkPanel,
            Padding   = new Padding(12, 8, 12, 8)
        };

        var btnYes = new Button
        {
            Text      = "Yes, Quit",
            Width     = 100,
            Height    = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(139, 0, 0),
            ForeColor = Color.White,
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            Dock      = DockStyle.Right,
            Cursor    = Cursors.Hand,
            DialogResult = DialogResult.Yes
        };
        btnYes.FlatAppearance.BorderSize = 0;

        var btnNo = new Button
        {
            Text      = "Cancel",
            Width     = 90,
            Height    = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = MidBlue,
            ForeColor = Color.White,
            Font      = new Font("Arial", 9f),
            Dock      = DockStyle.Left,
            Cursor    = Cursors.Hand,
            DialogResult = DialogResult.No
        };
        btnNo.FlatAppearance.BorderSize = 0;

        btnPanel.Controls.Add(btnYes);
        btnPanel.Controls.Add(btnNo);

        Controls.Add(msg);
        Controls.Add(btnPanel);
        Controls.Add(header);

        AcceptButton = btnNo;   // Enter = Cancel (safe default)
        CancelButton = btnNo;   // Esc   = Cancel
    }
}
