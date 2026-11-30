namespace G13Reborn.Config;

internal sealed record ReferenceAssignment(string Control, string Action, string Detail);
internal sealed record ReferenceSnapshot(string Heading, string Note, IReadOnlyList<ReferenceAssignment> Rows);

/// <summary>Read-only reference, not an input hook or hardware state monitor.</summary>
internal sealed class AssignmentReferenceWindow : Form
{
    private readonly Func<bool, int, ReferenceSnapshot> _snapshot;
    private readonly ComboBox _device = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 155 };
    private readonly ComboBox _layer = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly CheckBox _alwaysOnTop = new() { Text = "Always on top", AutoSize = true };
    private readonly CheckBox _hideEmpty = new() { Text = "Assigned only", AutoSize = true, Checked = true };
    private readonly Label _heading = new() { Dock = DockStyle.Top, Height = 32, Padding = new Padding(6), Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) };
    private readonly Label _note = new() { Dock = DockStyle.Bottom, Height = 58, Padding = new Padding(6) };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private ReferenceSnapshot? _previous;
    private bool _previousHide;

    public AssignmentReferenceWindow(Func<bool, int, ReferenceSnapshot> snapshot, bool k8850)
    {
        _snapshot = snapshot;
        Text = "G13Reborn — Assignment reference";
        Size = new Size(740, 650);
        MinimumSize = new Size(460, 320);
        StartPosition = FormStartPosition.CenterScreen;
        WindowPlacement.Attach(this, "assignment-reference");
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 66, Padding = new Padding(5) };
        _device.Items.AddRange(new object[] { "Logitech G13", "K8850" });
        _device.SelectedIndex = k8850 ? 1 : 0;
        _layer.Items.AddRange(new object[] { "Follow active", "Layer 1", "Layer 2", "Layer 3" });
        _layer.SelectedIndex = 0;
        header.Controls.AddRange(new Control[] { _device, _layer, _alwaysOnTop, _hideEmpty });
        _grid.Columns.Add("Control", "Control");
        _grid.Columns.Add("Action", "Assignment");
        _grid.Columns.Add("Detail", "Detail / label");
        _grid.Columns[0].FillWeight = 22;
        _grid.Columns[1].FillWeight = 38;
        _grid.Columns[2].FillWeight = 40;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        foreach (DataGridViewColumn column in _grid.Columns)
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        Controls.Add(_grid);
        Controls.Add(_note);
        Controls.Add(_heading);
        Controls.Add(header);
        _device.SelectedIndexChanged += (_, _) => UpdateSnapshot();
        _layer.SelectedIndexChanged += (_, _) => UpdateSnapshot();
        _hideEmpty.CheckedChanged += (_, _) => UpdateSnapshot();
        _alwaysOnTop.CheckedChanged += (_, _) => TopMost = _alwaysOnTop.Checked;
        _timer.Tick += (_, _) => UpdateSnapshot();
        Shown += (_, _) => { UpdateSnapshot(); _timer.Start(); };
        FormClosed += (_, _) => { _timer.Stop(); _timer.Dispose(); };
    }

    private void UpdateSnapshot()
    {
        try
        {
            bool k8850 = _device.SelectedIndex == 1;
            if (k8850 && _layer.Items[0]?.ToString() != "Editor layer")
                _layer.Items[0] = "Editor layer";
            else if (!k8850 && _layer.Items[0]?.ToString() != "Follow active")
                _layer.Items[0] = "Follow active";
            int layer = Math.Max(0, _layer.SelectedIndex);
            var next = _snapshot(k8850, layer);
            bool hide = _hideEmpty.Checked;
            if (_previous != null && _previous.Heading == next.Heading && _previous.Note == next.Note &&
                _previous.Rows.SequenceEqual(next.Rows) && hide == _previousHide) return;
            _previous = next;
            _previousHide = hide;
            _heading.Text = next.Heading;
            _note.Text = next.Note;
            int first = _grid.FirstDisplayedScrollingRowIndex;
            _grid.Rows.Clear();
            foreach (var row in next.Rows)
                if (!hide || !string.IsNullOrWhiteSpace(row.Action) || !string.IsNullOrWhiteSpace(row.Detail))
                    _grid.Rows.Add(row.Control, row.Action, row.Detail);
            _grid.ClearSelection();
            if (first >= 0 && first < _grid.Rows.Count) _grid.FirstDisplayedScrollingRowIndex = first;
        }
        catch (Exception ex)
        {
            _previous = null;
            _heading.Text = "Assignment reference unavailable";
            _note.Text = ex.Message;
            _grid.Rows.Clear();
        }
    }
}
