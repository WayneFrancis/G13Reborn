namespace G13Reborn.Config;

/// <summary>Local history, independent of G13 input activation.</summary>
internal sealed class MinecraftDropsPage : UserControl
{
    private readonly MinecraftDropHistory _history = new();
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        MultiSelect = true, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    private readonly CheckBox _receive = new() { Text = "Receive drop / position telemetry", AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, Text = "Telemetry off." };
    private readonly Label _position = new() { AutoSize = true, Text = "Player position unavailable." };
    private readonly TextBox _filter = new() { Width = 180, PlaceholderText = "Filter item name or ID" };
    private readonly Dictionary<string, DataGridViewRow> _rows = new();
    private string _saveError = "";
    private bool _loadFailed;
    private string _connectionStatus = "Telemetry off.";
    internal bool Receive => _receive.Checked;
    internal string Stream => _history.Stream;
    internal long TelemetryCursor => _history.Cursor;

    internal MinecraftDropsPage()
    {
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        heading.Controls.Add(new Label { AutoSize = true, Text = "Minecraft Drops", Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) });
        heading.Controls.Add(_receive);
        heading.Controls.Add(_filter);
        var info = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        info.Controls.Add(_position); info.Controls.Add(_status);
        layout.Controls.Add(heading,0,0); layout.Controls.Add(info,0,1);
        AddColumn("Item", 205, typeof(string));
        AddColumn("Qty", 45, typeof(int));
        AddColumn("Age (s)", 75, typeof(long));
        AddColumn("Distance", 75, typeof(double), "F1");
        AddColumn("Direction", 75, typeof(string));
        AddColumn("Vertical", 75, typeof(double), "+0.0;-0.0;0.0");
        AddColumn("X", 82, typeof(double), "F1");
        AddColumn("Y", 65, typeof(double), "F1");
        AddColumn("Z", 82, typeof(double), "F1");
        AddColumn("Dimension", 145, typeof(string));
        AddColumn("Status", 145, typeof(string));
        AddColumn("Pinned", 65, typeof(string));
        layout.Controls.Add(_grid,0,2);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        void AddAction(string text, Action apply) {
            var button = new Button { Text = text, AutoSize = true };
            button.Click += (_,_) => { apply(); Save(); RefreshView(); };
            actions.Controls.Add(button);
        }
        AddAction("Pin / unpin", () => _history.Pin(Selected()));
        AddAction("Mark recovered", () => _history.Recover(Selected()));
        AddAction("Remove selected", () => _history.Remove(Selected()));
        AddAction("Clear recovered", () => _history.ClearRecovered());
        AddAction("Clear unpinned", () => {
            if (MessageBox.Show(this, "Remove all unpinned records from local history?", "Minecraft Drops",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) _history.ClearUnpinned();
        });
        actions.Controls.Add(new Label { AutoSize = true, Text = "Coordinates are drop attempts, not confirmed landings.", Margin = new Padding(4,7,4,4) });
        layout.Controls.Add(actions,0,3); Controls.Add(layout);
        _grid.KeyDown += (_,e) => {
            if (e.KeyCode != Keys.Delete) return;
            e.Handled = true; e.SuppressKeyPress = true;
            _history.Remove(Selected()); Save(); RefreshView();
        };
        _filter.TextChanged += (_,_) => RefreshView();
        _receive.CheckedChanged += (_,_) => {
            if (!Receive) Unavailable("Telemetry off.");
            else { _connectionStatus = "Waiting for paired companion telemetry..."; RefreshView(); }
        };
        try { _history.Load(MinecraftDropHistory.DefaultPath); }
        catch (Exception e) {
            _loadFailed = true;
            _saveError = "History file could not be loaded; original file will not be overwritten. " + e.Message;
        }
        RefreshView();
    }
    private void AddColumn(string header, int width, Type type, string? format = null)
    {
        var c = new DataGridViewTextBoxColumn { HeaderText = header, Width = width, ValueType = type,
            SortMode = DataGridViewColumnSortMode.Automatic };
        if (format != null) c.DefaultCellStyle.Format = format;
        c.DefaultCellStyle.NullValue = "—";
        _grid.Columns.Add(c);
    }
    private HashSet<string> Selected() => _grid.SelectedRows.Cast<DataGridViewRow>()
        .Select(r => (string)r.Tag!).ToHashSet();
    private void Save()
    {
        if (_loadFailed) return;
        try { _history.Save(MinecraftDropHistory.DefaultPath); _saveError = ""; }
        catch (Exception e) { _saveError = "History not saved: " + e.Message; }
    }
    internal void Accept(DropBatch batch)
    {
        if (_history.Accept(batch)) Save();
        _connectionStatus = batch.Allowed ? "Telemetry connected." : "Enable Allow drop / position telemetry in Minecraft companion config.";
        RefreshView();
    }
    internal void Unavailable(string message)
    {
        _history.Disconnect(); _connectionStatus = message; RefreshView();
    }
    internal void RefreshView()
    {
        if (IsDisposed) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var p = _history.Fresh(now) ? _history.Position : null;
        _position.Text = p == null ? "Player position unavailable / stale." :
            $"Player: {p.Dimension} | X {p.X:F1} Y {p.Y:F1} Z {p.Z:F1}";
        _status.Text = _connectionStatus + $"  {_history.Rows.Count:N0} records." +
            (_history.Gap ? " Some earlier drops exceeded the companion journal." : "") +
            (_history.Skipped > 0 ? $" {_history.Skipped} drops skipped (all rows pinned)." : "") +
            (_saveError.Length > 0 ? " " + _saveError : "");
        var wanted = _history.Rows.Where(r => _filter.Text.Length == 0 ||
            r.Event.Name.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase) ||
            r.Event.Item.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
        var ids = wanted.Select(r => r.Id).ToHashSet();
        foreach (var id in _rows.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            _grid.Rows.Remove(_rows[id]); _rows.Remove(id);
        }
        foreach (var row in wanted)
        {
            if (!_rows.TryGetValue(row.Id, out var gridRow))
            {
                int index = _grid.Rows.Add();
                gridRow = _grid.Rows[index]; gridRow.Tag = row.Id; _rows.Add(row.Id, gridRow);
                gridRow.Cells[0].ToolTipText = row.Event.Item + " | " + row.Event.Source;
            }
            var e = row.Event;
            var relative = MinecraftDropHistory.Relative(p,e.Position);
            string status = row.Recovered ? "Recovered (manual)" :
                p != null && p.World != e.Position.World ? "Other world session" :
                p != null && p.Dimension != e.Position.Dimension ? "Other dimension" : "Drop attempt";
            object?[] values = [e.Name,e.Count,Math.Max(0,(now-e.Time)/1000),relative?.Distance,
                relative?.Direction,relative?.Vertical,e.Position.X,e.Position.Y,e.Position.Z,
                e.Position.Dimension,status,row.Pinned?"Yes":""];
            for (int i=0;i<values.Length;i++)
                if (!Equals(gridRow.Cells[i].Value, values[i])) gridRow.Cells[i].Value = values[i];
        }
    }
}
