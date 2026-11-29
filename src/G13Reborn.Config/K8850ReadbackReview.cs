using G13Reborn.Device.Hid;
using System.Text.Json;

namespace G13Reborn.Config;

internal static class K8850ReadbackReview
{
    public static string? Show(Form owner, K8850Profile local,
        IReadOnlyList<K8850ReadbackDecoder.Assignment> assignments, K8850Device.ReadbackSnapshot snapshot)
    {
        using var dialog = new Form { Text = "Hardware readback — compare and import", Size = new Size(1050, 680),
            StartPosition = FormStartPosition.CenterParent };
        int decoded = assignments.Count(a => a.Binding != null);
        int matches = assignments.Count(a => K8850ReadbackDecoder.Equivalent(a, local.Bindings.GetValueOrDefault(a.Key)));
        var header = new Label { Dock = DockStyle.Top, Height = 75, Padding = new Padding(8),
            Text = $"Read {assignments.Count} assignments; {decoded} decoded; {matches} local payload matches. " +
            "Flag 1 is not understood and is not retained by normal uploads. Raw backup preserves the complete reports. " +
            "Import creates a new local profile; unsupported assignments are omitted. No hardware writes." };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        foreach (var column in new[] { "Layer:slot", "Local assignment", "Hardware assignment", "Comparison", "Notes" })
            grid.Columns.Add(column, column);
        grid.Columns[0].FillWeight = 45;
        grid.Columns[4].FillWeight = 170;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 82, Padding = new Padding(8), WrapContents = true };
        var differences = new CheckBox { Text = "Differences only", AutoSize = true };
        var name = new TextBox { Width = 180, Text = "Hardware readback " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") };
        var import = new Button { Text = "Import as new profile", AutoSize = true, Enabled = decoded > 0 };
        var backup = new Button { Text = "Save raw backup...", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange(new Control[] { differences, name, import, backup, close });
        void RefreshRows()
        {
            grid.Rows.Clear();
            foreach (var item in assignments.OrderBy(a => a.Layer).ThenBy(a => a.Slot))
            {
                string? old = local.Bindings.GetValueOrDefault(item.Key);
                bool equal = K8850ReadbackDecoder.Equivalent(item, old);
                if (differences.Checked && equal) continue;
                grid.Rows.Add(item.Key, old ?? "Unknown", item.Binding ?? "Unsupported",
                    item.Binding == null ? "Unsupported" : equal ? "Payload match" : old == null ? "Local unknown" : "Different", item.Note);
            }
        }
        differences.CheckedChanged += (_, _) => RefreshRows();
        backup.Click += (_, _) =>
        {
            using var picker = new SaveFileDialog { Filter = "Raw readback JSON (*.json)|*.json",
                FileName = "k8850-readback.json", AddExtension = true };
            if (picker.ShowDialog(dialog) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, JsonSerializer.Serialize(new {
                    CapturedAt = DateTimeOffset.Now,
                    Assignments = snapshot.Assignments.Select(r => Convert.ToHexString(r)).ToArray()
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message); }
        };
        string? result = null;
        import.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text)) { MessageBox.Show(dialog, "Enter a profile name."); return; }
            if (MessageBox.Show(dialog, $"Create a new local profile with {decoded} decoded assignments? " +
                $"{assignments.Count - decoded} unsupported assignments will be omitted. Unknown flags are not preserved. " +
                "Save a raw backup first if you need the original bytes. No device changes.",
                "Confirm import", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            result = name.Text.Trim();
            dialog.DialogResult = DialogResult.OK;
        };
        dialog.CancelButton = close;
        dialog.Controls.Add(grid);
        dialog.Controls.Add(footer);
        dialog.Controls.Add(header);
        RefreshRows();
        return dialog.ShowDialog(owner) == DialogResult.OK ? result : null;
    }
}
