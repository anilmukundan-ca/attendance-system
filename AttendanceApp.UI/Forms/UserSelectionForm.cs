using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Simple modal dialog for selecting the current user (F3 Change User).
/// Lists all active users. Arrow keys + Enter or double-click to select.
/// </summary>
public class UserSelectionForm : Form
{
    private readonly UserRepository _repo;
    private readonly ListBox        _list = new();

    public string SelectedUser { get; private set; } = "";

    private static readonly Color NavyBlue  = ColorTranslator.FromHtml("#1B3A6B");
    private static readonly Color MidBlue   = ColorTranslator.FromHtml("#2E5F9E");
    private static readonly Color GoldAccent = ColorTranslator.FromHtml("#F0A500");
    private static readonly Color NearWhite = ColorTranslator.FromHtml("#F5F7FA");
    private static readonly Color DarkPanel = ColorTranslator.FromHtml("#2C3E50");

    public UserSelectionForm(DbConnectionFactory factory)
    {
        _repo = new UserRepository(factory);

        // Form settings
        Text            = "Select User";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition   = FormStartPosition.CenterParent;
        Size            = new Size(340, 320);
        MaximizeBox     = false;
        MinimizeBox     = false;
        BackColor       = NearWhite;

        BuildLayout();
        LoadUsers();
    }

    private void BuildLayout()
    {
        // Title bar
        var title = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 40,
            BackColor = NavyBlue
        };
        var titleLbl = new Label
        {
            Text      = "SELECT USER",
            Dock      = DockStyle.Fill,
            ForeColor = Color.White,
            Font      = new Font("Consolas", 10f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        title.Controls.Add(titleLbl);

        // List box
        _list.Dock          = DockStyle.Fill;
        _list.Font          = new Font("Consolas", 10f);
        _list.BackColor     = NearWhite;
        _list.BorderStyle   = BorderStyle.None;
        _list.ItemHeight    = 28;
        _list.Padding       = new Padding(8);

        // Selected item colours
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.DrawItem += (s, e) =>
        {
            e.DrawBackground();
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bg = selected ? GoldAccent : NearWhite;
            var fg = selected ? Color.Black : Color.FromArgb(30, 60, 100);
            e.Graphics.FillRectangle(new SolidBrush(bg), e.Bounds);
            if (e.Index >= 0 && e.Index < _list.Items.Count)
                e.Graphics.DrawString(_list.Items[e.Index]?.ToString(),
                    e.Font ?? _list.Font, new SolidBrush(fg),
                    e.Bounds.X + 12, e.Bounds.Y + 4);
        };

        _list.DoubleClick += (_, _) => SelectAndClose();
        _list.KeyDown     += (_, e) => { if (e.KeyCode == Keys.Return) SelectAndClose(); };

        // Button bar
        var btnPanel = new Panel
        {
            Dock      = DockStyle.Bottom,
            Height    = 44,
            BackColor = DarkPanel,
            Padding   = new Padding(8, 6, 8, 6)
        };

        var btnOk = new Button
        {
            Text      = "Select",
            Width     = 90,
            Height    = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = MidBlue,
            ForeColor = Color.White,
            Font      = new Font("Arial", 9f, FontStyle.Bold),
            Dock      = DockStyle.Right,
            Cursor    = Cursors.Hand
        };
        btnOk.FlatAppearance.BorderSize = 0;
        btnOk.Click += (_, _) => SelectAndClose();

        var btnCancel = new Button
        {
            Text      = "Cancel",
            Width     = 80,
            Height    = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(80, 80, 80),
            ForeColor = Color.White,
            Font      = new Font("Arial", 9f),
            Dock      = DockStyle.Left,
            Cursor    = Cursors.Hand
        };
        btnCancel.FlatAppearance.BorderSize = 0;
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        var hint = new Label
        {
            Text      = "↑↓ = Navigate   Enter = Select",
            Dock      = DockStyle.Fill,
            ForeColor = Color.FromArgb(160, 185, 210),
            Font      = new Font("Consolas", 8f),
            TextAlign = ContentAlignment.MiddleCenter
        };

        btnPanel.Controls.Add(hint);
        btnPanel.Controls.Add(btnOk);
        btnPanel.Controls.Add(btnCancel);

        Controls.Add(_list);
        Controls.Add(btnPanel);
        Controls.Add(title);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    private void LoadUsers()
    {
        _list.Items.Clear();
        var users = _repo.GetAll().Where(u => u.IsActive).ToList();
        foreach (var u in users)
            _list.Items.Add($"{u.Username}  [{u.Role}]");

        if (_list.Items.Count > 0)
            _list.SelectedIndex = 0;
    }

    private void SelectAndClose()
    {
        if (_list.SelectedIndex < 0) return;

        // Extract username (before the spaces)
        var selected = _list.SelectedItem?.ToString() ?? "";
        SelectedUser  = selected.Split(' ')[0].Trim();
        DialogResult  = DialogResult.OK;
        Close();
    }
}
