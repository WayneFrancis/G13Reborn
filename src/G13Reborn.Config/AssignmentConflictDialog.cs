using G13Reborn.Mapping;

namespace G13Reborn.Config;

/// <summary>Explicitly refreshed local snapshot; never saves, commits edits or touches hardware.</summary>
internal sealed class AssignmentConflictDialog : Form
{
    private readonly Func<int, ReferenceSnapshot> _g13Snapshot;
    private readonly Func<int, ReferenceSnapshot> _k8850Snapshot;
    private readonly ComboBox _g13 = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _k8850 = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly Label _summary = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6) };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly TextBox _coverage = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true
    };

    public AssignmentConflictDialog(Func<int, ReferenceSnapshot> g13Snapshot,
        Func<int, ReferenceSnapshot> k8850Snapshot)
    {
        _g13Snapshot = g13Snapshot;
        _k8850Snapshot = k8850Snapshot;
        Text = "G13Reborn — Cross-device assignment conflicts";
        Size = new Size(1050, 690);
        MinimumSize = new Size(740, 480);
        StartPosition = FormStartPosition.CenterParent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        Controls.Add(root);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _g13.Items.AddRange(new object[] { "Follow active/editor", "M1", "M2", "M3" });
        _k8850.Items.AddRange(new object[] { "Follow editor", "Layer 1", "Layer 2", "Layer 3" });
        _g13.SelectedIndex = _k8850.SelectedIndex = 0;
        var refresh = new Button { Text = "Refresh snapshot", AutoSize = true };
        refresh.Click += (_, _) => RefreshReport();
        bar.Controls.AddRange(new Control[] { new Label { Text = "G13", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _g13, new Label { Text = "K8850", AutoSize = true, Margin = new Padding(12, 8, 3, 0) }, _k8850, refresh });
        root.Controls.Add(bar, 0, 0);
        root.Controls.Add(_summary, 0, 1);
        _grid.Columns.Add("G13", "G13 assignment");
        _grid.Columns.Add("K8850", "K8850 assignment");
        _grid.Columns.Add("Target", "Shared target");
        _grid.Columns.Add("Kind", "Classification");
        _grid.Columns.Add("Note", "Interpretation");
        _grid.Columns[4].FillWeight = 180;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        root.Controls.Add(_grid, 0, 2);
        root.Controls.Add(new Label { AutoSize = true, Text = "Not compared / scope limitations", Padding = new Padding(3, 5, 0, 3) }, 0, 3);
        root.Controls.Add(_coverage, 0, 4);
        _g13.SelectedIndexChanged += (_, _) => RefreshReport();
        _k8850.SelectedIndexChanged += (_, _) => RefreshReport();
        // Capture immediately, before the dialog takes foreground focus.
        RefreshReport();
    }

    private void RefreshReport()
    {
        _grid.Rows.Clear();
        try
        {
            var g = _g13Snapshot(Math.Max(0, _g13.SelectedIndex));
            var k = _k8850Snapshot(Math.Max(0, _k8850.SelectedIndex));
            var g13 = g.Rows.Where(r => Enum.TryParse<MappingKind>(r.Action, out _))
                .Select(r =>
                {
                    var kind = Enum.Parse<MappingKind>(r.Action);
                    return new ConflictAssignment(r.Control,
                        kind == MappingKind.Keyboard || !string.IsNullOrWhiteSpace(r.Detail) ? r.Detail : r.Action, kind);
                });
            var report = AssignmentConflicts.Compare(g13,
                k.Rows.Select(r => new ConflictAssignment(r.Control, r.Action)));
            foreach (var row in report.Overlaps)
                _grid.Rows.Add(row.G13, row.K8850, row.Target, row.Classification, row.Note);
            _grid.ClearSelection();
            _summary.Text = $"{g.Heading}  |  {k.Heading}\r\n" +
                $"{report.Overlaps.Count} potential overlapping pair(s); {report.G13Comparable} G13 and {report.K8850Comparable} K8850 comparable assignments.\r\n" +
                "Advisory only: shared keys can be intentional. Compares configured outputs regardless of enablement, not hardware or live Minecraft bindings.";
            _coverage.Text = g.Note + "\r\n" + k.Note + "\r\n" +
                "G13 auto-switch may change when this window receives focus; refresh captures the then-current profile. " +
                "Only selected layers are compared; no same-device checks, macro expansion, standalone modifier checks or game context checks. " +
                "Uncommitted cell edits may not appear. vJoy is a separate output namespace.\r\n\r\n" +
                (report.Uncompared.Count == 0 ? "No assigned controls omitted." : string.Join("\r\n", report.Uncompared));
        }
        catch (Exception ex)
        {
            _summary.Text = "Comparison unavailable — no configuration changed.";
            _coverage.Text = ex.Message;
        }
    }
}
