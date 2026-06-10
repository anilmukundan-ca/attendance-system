using AttendanceApp.Data;
using AttendanceApp.Export;

namespace AttendanceApp.UI.Forms;

/// <summary>
/// Shared base for all three report screens.
/// Provides:
///   - Two date fields (From Dt / To Dt) or single As-Of Date
///   - F5 = Generate, F6 = Export Excel, F7 = Print, Esc = Back
///   - F6: SaveFileDialog → write MemoryStream to .xlsx
///   - F7: PrintDocument with simple text rendering via GDI+
///   - Cream input fields, navy labels
/// </summary>
public abstract class BaseReportForm : BaseAppForm
{
    // ── Shared header controls ─────────────────────────────────────────────
    protected readonly TextBox _txtFrom  = new();
    protected readonly TextBox _txtTo    = new();   // null equivalent = not shown (As-Of only)
    protected readonly Label   _lblFrom  = new();
    protected readonly Label   _lblTo    = new();
    protected readonly Panel   _headerPanel = new();

    // ── Report content (each subclass populates this) ──────────────────────
    protected readonly DataGridView _grid = new();
    protected bool _reportGenerated = false;

    // ── Print state ────────────────────────────────────────────────────────
    private string[] _printLines = Array.Empty<string>();
    private int      _printPage  = 0;
    private const int LinesPerPage = 50;

    protected BaseReportForm(DbConnectionFactory factory, string screenPath)
        : base(factory, screenPath)
    {
    }

    // ══════════════════════════════════════════════════════════════════════
    // SHARED LAYOUT HELPERS
    // ══════════════════════════════════════════════════════════════════════

    protected Panel BuildDateRangeHeader(bool asOfOnly = false)
    {
        var panel = new Panel
        {
            Dock    = DockStyle.Top,
            Height  = 44,
            Padding = new Padding(12, 6, 12, 6),
        };
        panel.BackColor = Color.FromArgb(240, 244, 252);

        var flow = new FlowLayoutPanel
        {
            Dock          = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents  = false
        };

        void AddField(Label lbl, TextBox txt, string labelText, string placeholder)
        {
            lbl.Text      = labelText;
            lbl.Font      = new Font("Arial", 9f, FontStyle.Bold);
            lbl.ForeColor = NavyBlue;
            lbl.AutoSize  = false;
            lbl.Width     = asOfOnly ? 90 : 70;
            lbl.Height    = 28;
            lbl.TextAlign = ContentAlignment.MiddleRight;
            lbl.Padding   = new Padding(0, 0, 6, 0);

            txt.Font        = new Font("Consolas", 10f);
            txt.BackColor   = CreamInput;
            txt.BorderStyle = BorderStyle.FixedSingle;
            txt.Width       = 110;
            txt.Height      = 26;
            txt.PlaceholderText = placeholder;

            flow.Controls.Add(lbl);
            flow.Controls.Add(txt);
        }

        if (asOfOnly)
        {
            AddField(_lblFrom, _txtFrom, "As of Date:", "DD-MM-YYYY"); // BUG 1 FIX
        }
        else
        {
            AddField(_lblFrom, _txtFrom, "From Dt:", "DD-MM-YYYY"); // BUG 1 FIX

            var spacer = new Label { Width = 16, Height = 28, Dock = DockStyle.None };
            flow.Controls.Add(spacer);

            AddField(_lblTo, _txtTo, "To Dt:", "DD-MM-YYYY"); // BUG 1 FIX
        }

        // Hint label
        var hint = new Label
        {
            Text      = "   F5 = Generate   F6 = Export Excel   F7 = Print",
            Font      = new Font("Arial", 8f),
            ForeColor = Color.FromArgb(74, 85, 104),
            AutoSize  = true,
            Height    = 28,
            TextAlign = ContentAlignment.MiddleLeft
        };
        flow.Controls.Add(hint);

        panel.Controls.Add(flow);
        return panel;
    }

    protected void BuildSharedGrid()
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
        _grid.ColumnHeadersDefaultCellStyle.Padding    = new Padding(4, 0, 0, 0);
        _grid.EnableHeadersVisualStyles = false;
        _grid.DefaultCellStyle.SelectionBackColor = GoldAccent;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.DefaultCellStyle.Padding            = new Padding(4, 1, 4, 1);
    }

    protected void RegisterReportFKeys(bool hasEnterDrilldown = false)
    {
        AddFKey("Esc",   "Back",         onClick: Close);
        AddFKey("F7",    "Print",        onClick: OnPrint);
        AddFKey("F6",    "Export Excel", onClick: OnExport);
        AddFKey("F5",    "Generate",     onClick: OnGenerate);
        if (hasEnterDrilldown) AddFKey("Enter", "Drill-down to Date");
    }

    // ══════════════════════════════════════════════════════════════════════
    // DATE PARSING HELPER
    // ══════════════════════════════════════════════════════════════════════

    protected bool TryParseDate(string text, string fieldName, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetStatus($"{fieldName} is required (DD-MM-YYYY).", StatusType.Error);
            return false;
        }
        if (!DateOnly.TryParseExact(text.Trim(), "dd-MM-yyyy",
            null, System.Globalization.DateTimeStyles.None, out date))
        {
            SetStatus($"{fieldName} must be DD-MM-YYYY.", StatusType.Error);
            return false;
        }
        return true;
    }

    // ══════════════════════════════════════════════════════════════════════
    // F6 — EXCEL EXPORT
    // ══════════════════════════════════════════════════════════════════════

    protected void ExportToExcel(Func<MemoryStream> generate, string suggestedName)
    {
        if (!_reportGenerated)
        {
            SetStatus("Generate the report first (F5), then export.", StatusType.Warning);
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Title            = "Export to Excel",
            Filter           = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName         = suggestedName,
            DefaultExt       = "xlsx",
            AddExtension     = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog() != DialogResult.OK) return;

        try
        {
            SetStatus("Exporting…");
            Application.DoEvents();

            using var stream = generate();
            File.WriteAllBytes(dlg.FileName, stream.ToArray());

            SetStatus($"Exported: {Path.GetFileName(dlg.FileName)}", StatusType.Success);

            // Offer to open in Excel
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName  = dlg.FileName,
                UseShellExecute = true
            }); } catch { /* Excel not available — ignore */ }
        }
        catch (Exception ex)
        {
            SetStatus($"Export failed: {ex.Message}", StatusType.Error);
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // F7 — PRINT (simple text-based GDI+ rendering via PrintDocument)
    // ══════════════════════════════════════════════════════════════════════

    protected void PrintReport(string title, IEnumerable<string> lines)
    {
        if (!_reportGenerated)
        {
            SetStatus("Generate the report first (F5), then print.", StatusType.Warning);
            return;
        }

        _printLines = lines.ToArray();
        _printPage  = 0;

        using var pd = new System.Drawing.Printing.PrintDocument();
        pd.DocumentName = title;
        pd.PrintPage   += PrintPage_Handler;

        using var dlg = new PrintDialog { Document = pd };
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            try { pd.Print(); SetStatus("Sent to printer.", StatusType.Success); }
            catch (Exception ex) { SetStatus($"Print failed: {ex.Message}", StatusType.Error); }
        }
    }

    private void PrintPage_Handler(object sender,
        System.Drawing.Printing.PrintPageEventArgs e)
    {
        var g    = e.Graphics!;
        var font = new Font("Courier New", 8f);
        float lineH = font.GetHeight(g);
        float y = e.MarginBounds.Top;
        int   start = _printPage * LinesPerPage;
        int   end   = Math.Min(start + LinesPerPage, _printLines.Length);

        for (int i = start; i < end; i++)
        {
            g.DrawString(_printLines[i], font, Brushes.Black, e.MarginBounds.Left, y);
            y += lineH;
        }

        _printPage++;
        e.HasMorePages = _printPage * LinesPerPage < _printLines.Length;
        font.Dispose();
    }

    // ══════════════════════════════════════════════════════════════════════
    // SHARED KEYBOARD
    // ══════════════════════════════════════════════════════════════════════

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5:              OnGenerate(); return true;
            case Keys.F6:              OnExport();   return true;
            case Keys.F7:              OnPrint();    return true;
            case Keys.Escape:          Close();      return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ── Subclasses implement these ────────────────────────────────────────
    protected abstract void OnGenerate();
    protected abstract void OnExport();
    protected abstract void OnPrint();
}
