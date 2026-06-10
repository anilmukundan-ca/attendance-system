using AttendanceApp.Data;
using AttendanceApp.Data.Repositories;
using AttendanceApp.Domain.Entities;
using AttendanceApp.Services;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Batch import employees from a pasted Excel block or CSV file.
/// Columns: EmpCode | FullName | Department | StartDate (DD-MM-YYYY) | BiometricId (optional)
/// </summary>
public class EmployeeBatchImportForm : BaseAppForm
{
    private readonly EmployeeService _svc;
    private readonly string          _currentUser;

    private readonly RichTextBox    _pasteBox   = new();
    private readonly DataGridView   _grid       = new();
    private readonly Button         _btnPreview = new();
    private readonly Button         _btnImport  = new();
    private readonly Button         _btnCsvLoad = new();

    private List<ImportRow> _rows = new();

    private record ImportRow(
        int    LineNo,
        string EmpCode,
        string FullName,
        string Department,
        string StartDateRaw,
        string BiometricId,
        bool   Valid,
        string Error);

    public EmployeeBatchImportForm(DbConnectionFactory factory, string currentUser)
        : base(factory, "MASTERS \u203a EMPLOYEE BATCH IMPORT")
    {
        var repo  = new EmployeeRepository(factory);
        var audit = new AuditRepository(factory);
        _svc         = new EmployeeService(repo, audit);
        _currentUser = currentUser;
        Text         = "Employee Batch Import";
        BuildLayout();
        RegisterFKeys();
    }

    private void BuildLayout()
    {
        ContentPanel.Padding = new Padding(12, 8, 12, 8);

        // Banner
        var banner = new Label
        {
            Text      = "  Columns required: EmpCode | FullName | Department | StartDate (DD-MM-YYYY) | BiometricId (optional)." +
                        "  Paste from Excel, or click Load CSV File.",
            Dock      = DockStyle.Top,
            Height    = 36,
            Font      = new Font("Arial", 8.5f),
            ForeColor = Color.FromArgb(50, 80, 130),
            BackColor = Color.FromArgb(230, 240, 255),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding   = new Padding(8, 0, 0, 0)
        };
        ContentPanel.Controls.Add(banner);

        // Paste area label
        var pasteHdr = new Label
        {
            Text      = "PASTE FROM EXCEL (or load CSV below):",
            Dock      = DockStyle.Top,
            Height    = 22,
            Font      = new Font("Arial", 8.5f, FontStyle.Bold),
            ForeColor = NavyBlue,
            TextAlign = ContentAlignment.BottomLeft
        };
        ContentPanel.Controls.Add(pasteHdr);

        // Paste box
        _pasteBox.Dock        = DockStyle.Top;
        _pasteBox.Height      = 120;
        _pasteBox.Font        = new Font("Consolas", 9f);
        _pasteBox.BackColor   = Color.FromArgb(250, 252, 255);
        _pasteBox.BorderStyle = BorderStyle.FixedSingle;
        _pasteBox.ScrollBars  = RichTextBoxScrollBars.Both;
        _pasteBox.WordWrap    = false;
        _pasteBox.AcceptsTab  = true;
        _pasteBox.Text        = "E001\tAhmed Mohamed\tFinance\t01-01-2024" + Environment.NewLine +
                                "E002\tSara Ali\tHR\t01-01-2024" + Environment.NewLine;
        ContentPanel.Controls.Add(_pasteBox);

        // Button bar
        var btnBar = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 40,
            BackColor = Color.FromArgb(240, 244, 250)
        };

        _btnCsvLoad.Text      = "Load CSV File";
        _btnCsvLoad.Width     = 130;
        _btnCsvLoad.Height    = 30;
        _btnCsvLoad.Left      = 8;
        _btnCsvLoad.Top       = 5;
        _btnCsvLoad.FlatStyle = FlatStyle.Flat;
        _btnCsvLoad.BackColor = Color.FromArgb(60, 100, 160);
        _btnCsvLoad.ForeColor = Color.White;
        _btnCsvLoad.Font      = new Font("Arial", 8.5f);
        _btnCsvLoad.Cursor    = Cursors.Hand;
        _btnCsvLoad.FlatAppearance.BorderSize = 0;
        _btnCsvLoad.Click    += BtnCsvLoad_Click;

        _btnPreview.Text      = "Preview";
        _btnPreview.Width     = 100;
        _btnPreview.Height    = 30;
        _btnPreview.Left      = 148;
        _btnPreview.Top       = 5;
        _btnPreview.FlatStyle = FlatStyle.Flat;
        _btnPreview.BackColor = NavyBlue;
        _btnPreview.ForeColor = Color.White;
        _btnPreview.Font      = new Font("Arial", 8.5f, FontStyle.Bold);
        _btnPreview.Cursor    = Cursors.Hand;
        _btnPreview.FlatAppearance.BorderSize = 0;
        _btnPreview.Click    += BtnPreview_Click;

        _btnImport.Text      = "Import Valid Rows";
        _btnImport.Width     = 150;
        _btnImport.Height    = 30;
        _btnImport.Left      = 258;
        _btnImport.Top       = 5;
        _btnImport.FlatStyle = FlatStyle.Flat;
        _btnImport.BackColor = Color.FromArgb(30, 126, 52);
        _btnImport.ForeColor = Color.White;
        _btnImport.Font      = new Font("Arial", 8.5f, FontStyle.Bold);
        _btnImport.Cursor    = Cursors.Hand;
        _btnImport.Enabled   = false;
        _btnImport.FlatAppearance.BorderSize = 0;
        _btnImport.Click    += BtnImport_Click;

        btnBar.Controls.AddRange(new Control[] { _btnCsvLoad, _btnPreview, _btnImport });
        ContentPanel.Controls.Add(btnBar);

        // Grid label
        var gridHdr = new Label
        {
            Text      = "PREVIEW:",
            Dock      = DockStyle.Top,
            Height    = 22,
            Font      = new Font("Arial", 8.5f, FontStyle.Bold),
            ForeColor = NavyBlue,
            TextAlign = ContentAlignment.BottomLeft
        };
        ContentPanel.Controls.Add(gridHdr);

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
        _grid.BackgroundColor       = Color.White;
        _grid.BorderStyle           = BorderStyle.None;
        _grid.CellBorderStyle       = DataGridViewCellBorderStyle.SingleHorizontal;
        _grid.GridColor             = Color.LightSteelBlue;
        _grid.ColumnHeadersHeight   = 28;
        _grid.RowTemplate.Height    = 22;
        _grid.ColumnHeadersDefaultCellStyle.BackColor  = NavyBlue;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor  = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.Font       = new Font("Consolas", 9f, FontStyle.Bold);
        _grid.EnableHeadersVisualStyles = false;
        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

        void Col(string name, string hdr, int w, bool fill = false) =>
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name         = name,
                HeaderText   = hdr,
                Width        = w,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None
            });

        Col("Line",    "#",           40);
        Col("Status",  "Status",      70);
        Col("EmpCode", "Emp Code",    90);
        Col("Name",    "Full Name",  180);
        Col("Dept",    "Department", 130);
        Col("Start",   "Start Date",  95);
        Col("BioId",   "Bio ID",      75);
        Col("Error",   "Error",      300, fill: true);

        _grid.CellFormatting += Grid_CellFormatting;
    }

    private void RegisterFKeys()
    {
        AddFKey("F5",  "Preview",         onClick: () => BtnPreview_Click(this, EventArgs.Empty));
        AddFKey("F9",  "Import",          onClick: () => BtnImport_Click(this, EventArgs.Empty));
        AddFKey("Esc", "Back",            onClick: Close);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F5)     { BtnPreview_Click(this, EventArgs.Empty); return true; }
        if (keyData == Keys.F9)     { BtnImport_Click(this, EventArgs.Empty);  return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ── CSV Load ─────────────────────────────────────────────────────────

    private void BtnCsvLoad_Click(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog
        {
            Title            = "Select CSV File",
            Filter           = "CSV Files (*.csv)|*.csv|Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var rawLines = File.ReadAllLines(dlg.FileName);
            var converted = new List<string>();

            foreach (var line in rawLines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var fields = SplitCsvLine(line);
                converted.Add(string.Join("\t", fields));
            }

            if (converted.Count == 0)
            {
                SetStatus("File appears to be empty.", StatusType.Error);
                return;
            }

            _pasteBox.Text = string.Join(Environment.NewLine, converted);
            _pasteBox.Refresh();
            SetStatus($"Loaded {converted.Count} lines from {Path.GetFileName(dlg.FileName)} — click Preview to validate.");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not load file: {ex.Message}", StatusType.Error);
        }
    }

    private static List<string> SplitCsvLine(string line)
    {
        var fields   = new List<string>();
        var sb       = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            { fields.Add(sb.ToString().Trim()); sb.Clear(); }
            else sb.Append(c);
        }
        fields.Add(sb.ToString().Trim());
        return fields;
    }

    // ── Preview ───────────────────────────────────────────────────────────

    private void BtnPreview_Click(object? sender, EventArgs e)
    {
        var raw = _pasteBox.Text.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            SetStatus("Nothing to preview — paste data or load a CSV file first.", StatusType.Error);
            return;
        }

        _rows = ParseRows(raw);
        PopulateGrid();

        var valid   = _rows.Count(r => r.Valid);
        var invalid = _rows.Count(r => !r.Valid);
        _btnImport.Enabled = valid > 0;

        if (invalid == 0)
            SetStatus($"{valid} rows ready — all valid. Click Import to save.", StatusType.Success);
        else if (valid == 0)
            SetStatus($"All {invalid} rows have errors — fix and preview again.", StatusType.Error);
        else
            SetStatus($"{valid} valid, {invalid} with errors (red). Only valid rows will be imported.");
    }

    // ── Import ────────────────────────────────────────────────────────────

    private void BtnImport_Click(object? sender, EventArgs e)
    {
        var validRows = _rows.Where(r => r.Valid).ToList();
        if (validRows.Count == 0) { SetStatus("No valid rows to import.", StatusType.Error); return; }

        int saved = 0, skipped = 0;
        var errors = new List<string>();

        foreach (var row in validRows)
        {
            var emp = new Employee
            {
                EmpCode             = row.EmpCode.Trim(),
                FullName            = row.FullName.Trim(),
                Department          = row.Department.Trim(),
                // CRITICAL FIX: ParseExact to match app's DD-MM-YYYY display format.
                // The Validate() method above already confirmed this parses successfully.
                EmploymentStartDate = DateOnly.ParseExact(
                    row.StartDateRaw, "dd-MM-yyyy",
                    System.Globalization.CultureInfo.InvariantCulture),
                BiometricId         = string.IsNullOrWhiteSpace(row.BiometricId) ? null : row.BiometricId.Trim(),
                IsActive            = true
            };

            var (ok, error, _) = _svc.Add(emp, _currentUser);
            if (ok) saved++;
            else  { skipped++; errors.Add($"Row {row.LineNo} ({row.EmpCode}): {error}"); }
        }

        PopulateGrid();

        if (errors.Count > 0)
            SetStatus($"Imported {saved}. Skipped {skipped}: {errors[0]}{(errors.Count > 1 ? $" (+{errors.Count - 1} more)" : "")}", StatusType.Error);
        else
            SetStatus($"Successfully imported {saved} employees.", StatusType.Success);

        if (saved > 0) _btnImport.Enabled = false;
    }

    // ── Parse ─────────────────────────────────────────────────────────────

    private List<ImportRow> ParseRows(string raw)
    {
        var result = new List<ImportRow>();
        var lines  = raw.Split('\n')
                        .Select(l => l.TrimEnd('\r').Trim())
                        .Where(l => l.Length > 0)
                        .ToList();

        int lineNo = 0;
        foreach (var line in lines)
        {
            lineNo++;

            // Skip header row
            var lower = line.ToLower();
            if (lower.StartsWith("empcode") || lower.StartsWith("emp code") ||
                lower.StartsWith("emp_code") || lower.Contains("fullname") ||
                lower.Contains("full name") || lower.Contains("full_name"))
                continue;

            var cols = line.Contains('\t')
                ? line.Split('\t')
                : SplitCsvLine(line).ToArray();

            if (cols.Length < 4)
            {
                result.Add(new ImportRow(lineNo, "", "", "", "", "",
                    false, $"Need at least 4 columns, found {cols.Length}. Use Tab or comma separator."));
                continue;
            }

            var empCode  = cols[0].Trim();
            var fullName = cols[1].Trim();
            var dept     = cols[2].Trim();
            var startRaw = cols[3].Trim();
            var bioId    = cols.Length >= 5 ? cols[4].Trim() : "";

            var err = Validate(empCode, fullName, dept, startRaw);
            result.Add(new ImportRow(lineNo, empCode, fullName, dept, startRaw, bioId,
                string.IsNullOrEmpty(err), err));
        }

        return result;
    }

    private string Validate(string empCode, string fullName, string dept, string startRaw)
    {
        if (string.IsNullOrWhiteSpace(empCode)) return "Emp Code is required";
        if (empCode.Length > 20)                return "Emp Code must be 20 chars or fewer";
        if (string.IsNullOrWhiteSpace(fullName)) return "Full Name is required";
        if (string.IsNullOrWhiteSpace(dept))    return "Department is required";
        // CRITICAL FIX: use TryParseExact with the app's display format (DD-MM-YYYY).
        // DateOnly.TryParse without a format uses culture-aware parsing which misinterprets
        // DD-MM-YYYY dates — e.g. "01-02-2024" would be parsed as Jan 2, not Feb 1,
        // silently storing wrong start dates for every imported employee.
        if (!DateOnly.TryParseExact(startRaw, "dd-MM-yyyy",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            return $"Start Date '{startRaw}' invalid — use DD-MM-YYYY";
        if (_svc.EmpCodeExists(empCode))        return $"Emp Code '{empCode}' already exists";
        return "";
    }

    // ── Grid population ───────────────────────────────────────────────────

    private void PopulateGrid()
    {
        _grid.Rows.Clear();
        foreach (var row in _rows)
        {
            var r = _grid.Rows[_grid.Rows.Add(
                row.LineNo, row.Valid ? "OK" : "ERROR",
                row.EmpCode, row.FullName, row.Department,
                row.StartDateRaw, row.BiometricId, row.Error)];
            r.Tag = row;
        }
    }

    private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0) return;
        if (_grid.Rows[e.RowIndex].Tag is not ImportRow row) return;
        if (_grid.Rows[e.RowIndex].Selected) return;

        if (!row.Valid)
        {
            e.CellStyle.BackColor = Color.FromArgb(255, 235, 235);
            e.CellStyle.ForeColor = Color.FromArgb(160, 0, 0);
        }
        else if (e.RowIndex % 2 == 1)
            e.CellStyle.BackColor = Color.FromArgb(214, 228, 240);

        if (e.ColumnIndex == 1)
        {
            e.CellStyle.Font      = new Font("Consolas", 9f, FontStyle.Bold);
            e.CellStyle.ForeColor = row.Valid ? Color.FromArgb(30, 126, 52) : Color.FromArgb(160, 0, 0);
            e.FormattingApplied   = true;
        }
    }
}
