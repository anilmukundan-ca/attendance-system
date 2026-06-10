using System.Text.Json;
using System.Text.Json.Nodes;
using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Utilities › Audit Log Viewer (Read-Only)
///
/// Per UX Spec §3.9, Blueprint §4.13, §8 Audit Log Contract:
///   - Read-only for all roles (ADMIN / HR / VIEWER)
///   - Grid columns: Event At | User | Entity | Action | Details (summary)
///   - Reverse chronological order (most recent first)
///   - Enter = expand full details_json in inline panel below grid
///   - Esc   = close panel (if open) or back to Utilities
///   - No delete, no filter, no edit controls — by design
///
/// Details summary column: human-readable extraction from detail_json,
/// e.g. "E003 | 2026-02-26 | PR→AL" for attendance updates,
///      "2026-01-01 to 2026-01-31 | seeded:248 | reviewed:620" for locks.
/// </summary>
public class AuditLogViewerForm : BaseAppForm
{
    private readonly AuditRepository _repo;

    // ── Grid ─────────────────────────────────────────────────────────────
    private readonly DataGridView _grid = new();
    private List<AuditLog> _allRows = new();

    // Grid column indices
    private const int ColEventAt  = 0;
    private const int ColUser     = 1;
    private const int ColEntity   = 2;
    private const int ColAction   = 3;
    private const int ColEmployee = 4;
    private const int ColDetails  = 5;

    // ── JSON expand panel ─────────────────────────────────────────────────
    private readonly Panel     _jsonPanel  = new() { Visible = false };
    private readonly Label     _jsonHeader = new();
    private readonly RichTextBox _jsonBox  = new();
    private bool _panelOpen = false;

    // ══════════════════════════════════════════════════════════════════════
    // CONSTRUCTOR
    // ══════════════════════════════════════════════════════════════════════

    public AuditLogViewerForm(DbConnectionFactory factory)
        : base(factory, "UTILITIES › AUDIT LOG VIEWER (READ-ONLY)")
    {
        _repo = new AuditRepository(factory);
        Text  = "Audit Log Viewer";

        BuildLayout();
        RegisterFKeys();
        LoadData();
    }

    // ══════════════════════════════════════════════════════════════════════
    // LAYOUT
    // ══════════════════════════════════════════════════════════════════════

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(0, 4, 0, 0);

        // ── Info banner ───────────────────────────────────────────────────
        var banner = new Label
        {
            Text      = "  Read-only — all entries shown, most recent first. " +
                        "Press Enter on a row to expand full details JSON.",
            Dock      = DockStyle.Top,
            Height    = 26,
            Font      = new Font("Arial", 8f, FontStyle.Italic),
            ForeColor = Color.FromArgb(74, 85, 104),
            BackColor = Color.FromArgb(240, 244, 252),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding   = new Padding(8, 0, 0, 0)
        };
        ContentPanel.Controls.Add(banner);

        // ── JSON expand panel (docked Bottom, hidden initially) ───────────
        BuildJsonPanel();
        ContentPanel.Controls.Add(_jsonPanel);

        // ── Grid (fills remaining space) ─────────────────────────────────
        BuildGrid();
        ContentPanel.Controls.Add(_grid);
    }

    private void BuildGrid()
    {
        _grid.Dock                  = DockStyle.Fill;
        _grid.ReadOnly              = true;
        _grid.AllowUserToAddRows    = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect           = false;
        _grid.SelectionMode         = DataGridViewSelectionMode.FullRowSelect;
        _grid.RowHeadersVisible     = false;
        _grid.Font                  = new Font("Consolas", 9f);
        _grid.BackgroundColor       = NearWhite;
        _grid.BorderStyle           = BorderStyle.None;
        _grid.CellBorderStyle       = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.GridColor             = Color.LightSteelBlue;
        _grid.ColumnHeadersHeight   = 28;
        _grid.RowTemplate.Height    = 22;

        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(6, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;

        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.DefaultCellStyle.Padding            = new Padding(4, 1, 4, 1);

        void Col(string name, string hdr, int w, bool fill = false)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name         = name,
                HeaderText   = hdr,
                Width        = w,
                AutoSizeMode = fill
                    ? DataGridViewAutoSizeColumnMode.Fill
                    : DataGridViewAutoSizeColumnMode.None,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Padding = new Padding(4, 1, 4, 1)
                }
            });
        }

        Col("EventAt",  "Event At",  145);
        Col("User",     "User",       85);
        Col("Entity",   "Entity",    115);
        Col("Action",   "Action",     85);
        Col("Employee", "Employee",  140);
        Col("Details",  "Details",   300, fill: true);

        _grid.CellFormatting  += Grid_CellFormatting;
        _grid.KeyDown         += Grid_KeyDown;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ToggleJsonPanel(); };
    }

    private void BuildJsonPanel()
    {
        _jsonPanel.Dock      = DockStyle.Bottom;
        _jsonPanel.Height    = 220;
        _jsonPanel.BackColor = Color.FromArgb(30, 30, 30);
        _jsonPanel.Padding   = new Padding(0);

        // Header bar
        _jsonHeader.Dock      = DockStyle.Top;
        _jsonHeader.Height    = 28;
        _jsonHeader.Font      = new Font("Consolas", 9f, FontStyle.Bold);
        _jsonHeader.ForeColor = Color.FromArgb(255, 200, 60);  // gold
        _jsonHeader.BackColor = Color.FromArgb(20, 20, 20);
        _jsonHeader.Padding   = new Padding(12, 0, 0, 0);
        _jsonHeader.TextAlign = ContentAlignment.MiddleLeft;
        _jsonHeader.Text      = "▼  DETAILS JSON — press Esc to close";

        // RichTextBox for pretty-printed JSON
        _jsonBox.Dock        = DockStyle.Fill;
        _jsonBox.Font        = new Font("Consolas", 9f);
        _jsonBox.BackColor   = Color.FromArgb(30, 30, 30);
        _jsonBox.ForeColor   = Color.FromArgb(200, 230, 200);   // soft green
        _jsonBox.ReadOnly    = true;
        _jsonBox.BorderStyle = BorderStyle.None;
        _jsonBox.ScrollBars  = RichTextBoxScrollBars.Vertical;
        _jsonBox.Padding     = new Padding(12, 4, 12, 4);
        _jsonBox.WordWrap    = false;
        _jsonBox.KeyDown    += (_, e) => { if (e.KeyCode == Keys.Escape) CloseJsonPanel(); };

        _jsonPanel.Controls.AddRange(new Control[] { _jsonBox, _jsonHeader });
    }

    private void RegisterFKeys()
    {
        AddFKey("Enter", "Expand Details", onClick: ToggleJsonPanel);
        AddFKey("Esc",   "Back",           onClick: Close);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATA
    // ══════════════════════════════════════════════════════════════════════

    private void LoadData()
    {
        _allRows = _repo.GetAll().ToList();
        _grid.Rows.Clear();

        foreach (var entry in _allRows)
        {
            var summary  = BuildSummary(entry.Entity, entry.Action, entry.DetailJson);
            var employee = ExtractEmployee(entry.DetailJson);
            var row      = _grid.Rows[_grid.Rows.Add(
                entry.EventAt.ToString("dd-MM-yyyy HH:mm"),
                entry.Username,
                entry.Entity,
                entry.Action,
                employee,
                summary)];
            row.Tag = entry;
        }

        SetStatus(
            $"{_allRows.Count} entr{(_allRows.Count == 1 ? "y" : "ies")} loaded | " +
            "Most recent first | Read-only — no edits possible");
    }

    // ══════════════════════════════════════════════════════════════════════
    // EMPLOYEE EXTRACTION FROM JSON
    // ══════════════════════════════════════════════════════════════════════

    private static string ExtractEmployee(string json)
    {
        try
        {
            var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;

            string Get(System.Text.Json.JsonElement el, params string[] keys)
            {
                foreach (var k in keys)
                    if (el.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String)
                        return v.GetString() ?? "";
                return "";
            }

            // Direct properties first
            var code = Get(root, "EmpCode", "empCode");
            var name = Get(root, "FullName", "fullName");

            // Fall back to nested "after" or "before"
            if (string.IsNullOrEmpty(code))
            {
                if (root.TryGetProperty("after",  out var after))  code = Get(after,  "EmpCode", "empCode");
                if (root.TryGetProperty("before", out var before)) code = Get(before, "EmpCode", "empCode");
            }
            if (string.IsNullOrEmpty(name))
            {
                if (root.TryGetProperty("after",  out var after))  name = Get(after,  "FullName", "fullName");
                if (root.TryGetProperty("before", out var before)) name = Get(before, "FullName", "fullName");
            }

            if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(name))
                return $"{code}  {name}";
            if (!string.IsNullOrEmpty(code)) return code;
            if (!string.IsNullOrEmpty(name)) return name;
            return "";
        }
        catch { return ""; }
    }

    // ══════════════════════════════════════════════════════════════════════
    // CELL FORMATTING — colour-code by Action type
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        var row = _grid.Rows[e.RowIndex].Tag as AuditLog;
        if (row == null) return;

        bool sel = _grid.Rows[e.RowIndex].Selected;

        // Alternating row tint
        if (!sel && e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        // Action column — colour by type
        if (e.ColumnIndex == ColAction && !sel)
        {
            (e.CellStyle.ForeColor, e.CellStyle.Font) = row.Action switch
            {
                "INSERT"          => (SuccessGreen, new Font("Consolas", 9f, FontStyle.Bold)),
                "UPDATE"          => (MidBlue,      new Font("Consolas", 9f, FontStyle.Bold)),
                "DELETE"          => (ErrorRed,     new Font("Consolas", 9f, FontStyle.Bold)),
                "DEACTIVATE"      => (Color.FromArgb(133, 100, 4), new Font("Consolas", 9f, FontStyle.Bold)),
                "LOCK"            => (Color.FromArgb(130, 60, 130), new Font("Consolas", 9f, FontStyle.Bold)),
                "PLANNED_LEAVE"   => (MidBlue,      new Font("Consolas", 9f, FontStyle.Bold)),
                "UPSERT"          => (MidBlue,      new Font("Consolas", 9f, FontStyle.Bold)),
                _                 => (Color.FromArgb(74, 85, 104), new Font("Consolas", 9f))
            };
            e.FormattingApplied = true;
        }

        // Entity column — subtle slate
        if (e.ColumnIndex == ColEntity && !sel)
        {
            e.CellStyle.ForeColor = Color.FromArgb(74, 85, 104);
            e.FormattingApplied   = true;
        }

        // Event At — slightly dimmed
        if (e.ColumnIndex == ColEventAt && !sel)
        {
            e.CellStyle.ForeColor = Color.FromArgb(50, 50, 50);
            e.FormattingApplied   = true;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return) { ToggleJsonPanel(); e.Handled = true; }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Return:
                ToggleJsonPanel();
                return true;
            case Keys.Escape when _panelOpen:
                CloseJsonPanel();
                return true;
            case Keys.Escape:
                Close();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ══════════════════════════════════════════════════════════════════════
    // JSON EXPAND PANEL
    // ══════════════════════════════════════════════════════════════════════

    private void ToggleJsonPanel()
    {
        if (_grid.SelectedRows.Count == 0) return;
        var entry = _grid.SelectedRows[0].Tag as AuditLog;
        if (entry == null) return;

        // Pretty-print the JSON
        string pretty;
        try
        {
            var node = JsonNode.Parse(entry.DetailJson);
            pretty = node?.ToJsonString(new JsonSerializerOptions { WriteIndented = true })
                     ?? entry.DetailJson;
        }
        catch
        {
            pretty = entry.DetailJson;
        }

        _jsonHeader.Text = $"▼  DETAILS JSON — {entry.Entity} | {entry.Action} | " +
                           $"{entry.EventAt:dd-MM-yyyy HH:mm} | by {entry.Username}" +
                           "  [Esc to close]";

        _jsonBox.Clear();
        RenderSyntaxColoured(pretty);

        _panelOpen       = true;
        _jsonPanel.Visible = true;
        _jsonBox.Focus();

        SetStatus($"Row {_grid.SelectedRows[0].Index + 1} of {_allRows.Count} | " +
                  "Press Esc to close the detail panel.");
    }

    private void CloseJsonPanel()
    {
        _panelOpen        = false;
        _jsonPanel.Visible = false;
        _grid.Focus();

        int total = _allRows.Count;
        SetStatus($"{total} entr{(total == 1 ? "y" : "ies")} loaded | Most recent first | Read-only — no edits possible");
    }

    /// <summary>
    /// Very lightweight JSON syntax colouring for the RichTextBox.
    /// Keys = gold, strings = soft green, numbers/booleans = cyan, braces = white.
    /// </summary>
    private void RenderSyntaxColoured(string json)
    {
        // Split into tokens: keys, strings, numbers, punctuation
        int i = 0;
        while (i < json.Length)
        {
            char c = json[i];

            if (c == '"')
            {
                // Read the full quoted string
                int start = i;
                i++;
                while (i < json.Length && !(json[i] == '"' && json[i - 1] != '\\')) i++;
                i++; // closing quote
                string token = json[start..i];

                // Peek ahead: if followed by whitespace+colon, it's a key
                int j = i;
                while (j < json.Length && json[j] == ' ') j++;
                bool isKey = j < json.Length && json[j] == ':';

                AppendColoured(token, isKey
                    ? Color.FromArgb(255, 200, 60)    // gold = key
                    : Color.FromArgb(152, 195, 121));  // green = string value
            }
            else if (char.IsDigit(c) || c == '-')
            {
                int start = i;
                while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '.' || json[i] == '-')) i++;
                AppendColoured(json[start..i], Color.FromArgb(209, 154, 102)); // orange = number
            }
            else if (json[i..].StartsWith("true") || json[i..].StartsWith("false") || json[i..].StartsWith("null"))
            {
                int len = json[i] == 't' ? 4 : json[i] == 'f' ? 5 : 4;
                AppendColoured(json[i..(i + len)], Color.FromArgb(86, 182, 194)); // cyan = keyword
                i += len;
            }
            else if (c is '{' or '}' or '[' or ']')
            {
                AppendColoured(c.ToString(), Color.FromArgb(220, 220, 220));
                i++;
            }
            else if (c == ':')
            {
                AppendColoured(": ", Color.FromArgb(180, 180, 180));
                i++;
            }
            else if (c == ',')
            {
                AppendColoured(",\n" + GetIndent(json, i), Color.FromArgb(180, 180, 180));
                i++;
                // Skip the actual newline/whitespace that follows (already added above)
                while (i < json.Length && (json[i] == '\n' || json[i] == '\r' || json[i] == ' ')) i++;
            }
            else
            {
                AppendColoured(c.ToString(), Color.FromArgb(200, 200, 200));
                i++;
            }
        }
    }

    private void AppendColoured(string text, Color colour)
    {
        _jsonBox.SelectionStart  = _jsonBox.TextLength;
        _jsonBox.SelectionLength = 0;
        _jsonBox.SelectionColor  = colour;
        _jsonBox.AppendText(text);
    }

    private static string GetIndent(string json, int pos)
    {
        // Count open braces/brackets before pos to calculate indent level
        int depth = 0;
        for (int k = 0; k < pos; k++)
        {
            if (json[k] is '{' or '[') depth++;
            else if (json[k] is '}' or ']') depth--;
        }
        return new string(' ', Math.Max(0, depth) * 2);
    }

    // ══════════════════════════════════════════════════════════════════════
    // DETAILS SUMMARY — human-readable one-liner from detail_json
    // ══════════════════════════════════════════════════════════════════════

    private static string BuildSummary(string entity, string action, string json)
    {
        try
        {
            var obj = JsonNode.Parse(json)?.AsObject();
            if (obj == null) return TruncateJson(json);

            return (entity, action) switch
            {
                // Attendance update
                ("attendance_day", "UPDATE" or "INSERT" or "PLANNED_LEAVE") =>
                    BuildAttendanceSummary(obj),

                // Period lock
                ("locked_periods", "LOCK") =>
                    BuildLockSummary(obj),

                // AL adjustment
                ("al_adjustment", "INSERT") =>
                    BuildAdjSummary(obj),
                ("al_adjustment", "DELETE") =>
                    $"Deleted adjustment ID {SafeStr(obj, "adjustmentId")}",

                // AL opening balance
                ("al_opening_balance", "UPSERT") =>
                    $"{SafeStr(obj, "employeeId")} | {SafeStr(obj, "creditDays")} days as of {SafeStr(obj, "openingDate")}",
                ("al_opening_balance", "DELETE") =>
                    $"Deleted opening balance for employee {SafeStr(obj, "employeeId")}",

                // Employee changes
                ("employees", "INSERT") =>
                    $"{SafeStr(obj, "empCode")} {SafeStr(obj, "fullName")} | {SafeStr(obj, "department")}",
                ("employees", "UPDATE") =>
                    $"{SafeStr(obj, "empCode")} updated",
                ("employees", "DEACTIVATE") =>
                    $"{SafeStr(obj, "empCode")} deactivated",

                // User management
                ("app_users", "INSERT") =>
                    $"{SafeStr(obj, "username")} | Role: {SafeStr(obj, "role")}",
                ("app_users", "UPDATE") =>
                    $"{SafeStr(obj, "username")} | Role: {SafeStr(obj, "role")} | Active: {SafeStr(obj, "active")}",
                ("app_users", "DEACTIVATE") =>
                    $"User '{SafeStr(obj, "username")}' deactivated",

                _ => TruncateJson(json)
            };
        }
        catch
        {
            return TruncateJson(json);
        }
    }

    private static string BuildAttendanceSummary(JsonObject obj)
    {
        var empCode = SafeStr(obj, "empCode");
        var from    = SafeStr(obj, "from");
        var to      = SafeStr(obj, "to");
        var type    = SafeStr(obj, "type");
        var applied = SafeStr(obj, "applied");

        if (!string.IsNullOrEmpty(type) && !string.IsNullOrEmpty(from))
            return $"{empCode} | {from} to {to} | {type} × {applied} day(s)";

        var date    = SafeStr(obj, "date");
        var status  = SafeStr(obj, "status");
        return string.IsNullOrEmpty(date) ? TruncateJson(obj.ToJsonString())
            : $"{empCode} | {date} | {status}";
    }

    private static string BuildLockSummary(JsonObject obj)
    {
        var from     = SafeStr(obj, "from");
        var to       = SafeStr(obj, "to");
        var seeded   = SafeStr(obj, "seeded");
        var reviewed = SafeStr(obj, "reviewed");
        return $"{from} to {to} | seeded:{seeded} | reviewed:{reviewed}";
    }

    private static string BuildAdjSummary(JsonObject obj)
    {
        var empId  = SafeStr(obj, "EmployeeId");
        var date   = SafeStr(obj, "AdjustmentDate");
        var days   = SafeStr(obj, "days");
        var reason = SafeStr(obj, "Reason");
        var preview = reason.Length > 40 ? reason[..40] + "…" : reason;
        return $"Emp:{empId} | {date} | {days} days | {preview}";
    }

    private static string SafeStr(JsonObject obj, string key)
    {
        try { return obj[key]?.ToString() ?? ""; }
        catch { return ""; }
    }

    private static string TruncateJson(string json)
    {
        var clean = json.Replace('\n', ' ').Replace('\r', ' ');
        return clean.Length > 80 ? clean[..80] + "…" : clean;
    }
}
