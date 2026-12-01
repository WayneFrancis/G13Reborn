namespace G13Reborn.Config;

/// <summary>Explicit one-shot experimental client. No connection on opening or in the background.</summary>
internal sealed class MinecraftCompanionDialog : Form
{
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Value = 37613, Width = 90 };
    private readonly TextBox _token = new() { UseSystemPasswordChar = true, Width = 285, MaxLength = 64,
        PlaceholderText = "64-character pairing token" };
    private readonly Button _read = new() { Text = "Read live actions", AutoSize = true };
    private readonly TextBox _search = new() { Width = 285, PlaceholderText = "Filter actions" };
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(4),
        Text = "Not connected. Requires a compatible companion mod; none is bundled yet." };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private CancellationTokenSource? _pending;
    private CompanionSnapshot? _snapshot;

    public MinecraftCompanionDialog()
    {
        Text = "G13Reborn — Minecraft companion (experimental client)";
        Size = new Size(1080, 650);
        MinimumSize = new Size(750, 430);
        StartPosition = FormStartPosition.CenterParent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(new Label { AutoSize = true, Text =
            "Read-only, manually paired connection to 127.0.0.1. No game changes, input injection or automatic reconnect." }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange(new Control[] { new Label { Text = "Port", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _port, new Label { Text = "Token", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _token, _read, _search });
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_status, 0, 2);
        foreach (var name in new[] { "Action", "Category", "Input", "Modifier", "Context", "Bound", "Action ID" })
            _grid.Columns.Add(name, name);
        _grid.Columns[0].FillWeight = 150;
        _grid.Columns[6].FillWeight = 170;
        root.Controls.Add(_grid, 0, 3);
        _read.Click += async (_, _) => await ReadAsync();
        _search.TextChanged += (_, _) => Render();
        FormClosing += (_, _) => { _pending?.Cancel(); _token.Clear(); };
    }

    private async Task ReadAsync()
    {
        if (_pending != null) return;
        using var cts = new CancellationTokenSource();
        _pending = cts;
        _read.Enabled = _port.Enabled = _token.Enabled = false;
        _snapshot = null;
        _grid.Rows.Clear();
        _status.Text = "Reading local companion snapshot...";
        try
        {
            var snapshot = await MinecraftCompanionClient.ReadActionsAsync((int)_port.Value, _token.Text, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            _snapshot = snapshot;
            Render();
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                _status.Text = "Read failed: " + (ex is System.Text.Json.JsonException
                    ? "Invalid JSON returned by companion." :
                    ex is System.Net.Http.HttpRequestException || ex is IOException and not InvalidDataException
                    ? "Could not read the local companion. Check that it is running on the entered port."
                    : ex.Message);
        }
        finally
        {
            _pending = null;
            if (!IsDisposed && !cts.IsCancellationRequested)
                _read.Enabled = _port.Enabled = _token.Enabled = true;
        }
    }

    private void Render()
    {
        if (_snapshot == null) return;
        var rows = _snapshot.Actions.Where(a => string.IsNullOrWhiteSpace(_search.Text) ||
            new[] { a.Id, a.Description, a.Category, a.Input, a.Modifier, a.Context }
                .Any(x => x.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        _grid.Rows.Clear();
        foreach (var row in rows)
            _grid.Rows.Add(row.Description, row.Category, row.Input, row.Modifier, row.Context,
                row.Bound ? "Yes" : "No", row.Id);
        _grid.ClearSelection();
        _status.Text = $"Snapshot: Minecraft {_snapshot.MinecraftVersion} | loader {_snapshot.LoaderVersion} | " +
            $"companion {_snapshot.CompanionVersion} | {rows.Length}/{_snapshot.Actions.Count} actions. Read again to refresh.";
    }
}
