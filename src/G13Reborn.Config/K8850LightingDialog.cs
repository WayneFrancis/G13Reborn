using System.Text.Json;
using G13Reborn.Device.Hid;

namespace G13Reborn.Config;

internal static class K8850LightingDialog
{
    internal sealed class Preset
    {
        public int Mode { get; set; }
        public string Rgb { get; set; } = "";
    }

    // Initial local template taken from the user's observed colour-change capture.
    // Not a live hardware read. Subsequent edits can be saved independently.
    private static Preset[] Template() => new[]
    {
        new Preset { Mode = 1, Rgb = "8B00000000FFFFFF3000008B00FFFF0000FF8000808B0000FFA500FFFF967DFF00008B8B228B22FF00FFFF6666FFC864" },
        new Preset { Mode = 0, Rgb = "FF0000FF8030FFFF3000FF0000FFFF0000FF8000808B0000FFA500FFFF967DFF00008B8B00008BFF00FFFF6666FFC864" },
        new Preset { Mode = 0, Rgb = "FF0000FF8030FFFF3000FF0000FFFF0000FF8000808B0000FFA500FFFF967DFF00008B8B00008BFF00FFFF6666FFC864" }
    };

    private static string SettingsPath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "G13Reborn", "k8850-lighting.json");

    private static Preset[] Load()
    {
        if (!File.Exists(SettingsPath)) return Template();
        var settings = JsonSerializer.Deserialize<Preset[]>(File.ReadAllText(SettingsPath));
        if (settings == null || settings.Length != 3 || settings.Any(p => p == null ||
            p.Mode is < 0 or > 1 || Convert.FromHexString(p.Rgb).Length != 48))
            throw new InvalidDataException("Invalid local lighting presets.");
        return settings;
    }

    private static void Save(Preset[] presets)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(presets, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, SettingsPath, true);
    }

    public static void Show(Form owner, K8850Device.Interface? device, int initialLayer)
    {
        Preset[] presets;
        try { presets = Load(); }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, "Lighting presets"); return; }
        using var dialog = new Form { Text = "K8850 RGB lighting — experimental", Size = new Size(650, 550),
            MinimumSize = new Size(600, 500), StartPosition = FormStartPosition.CenterParent };
        var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dialog.Controls.Add(root);
        root.Controls.Add(new Label { Text = "Local RGB presets, not hardware readback. Modes 0 and 1 captured; effects not yet identified.\r\nClick any key to select its colour. Upload only after reviewing all 16 colours.",
            AutoSize = true });
        var top = new FlowLayoutPanel { AutoSize = true };
        var layer = new NumericUpDown { Minimum = 1, Maximum = 3, Value = Math.Clamp(initialLayer, 1, 3), Width = 55 };
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        mode.Items.AddRange(new object[] { "LED Mode0", "LED Mode1" });
        top.Controls.AddRange(new Control[] { new Label { Text = "Layer", AutoSize = true }, layer,
            new Label { Text = "Mode", AutoSize = true }, mode });
        root.Controls.Add(top);
        var grid = new TableLayoutPanel { ColumnCount = 4, RowCount = 4, AutoSize = true };
        var keys = new Button[16];
        int index = (int)layer.Value - 1;
        bool loading = false, busy = false;
        var status = new Label { AutoSize = true, MaximumSize = new Size(575, 0), Text = "No lighting commands sent." };
        void Refresh()
        {
            loading = true;
            try
            {
                var rgb = Convert.FromHexString(presets[index].Rgb);
                mode.SelectedIndex = presets[index].Mode;
                for (int i = 0; i < 16; i++)
                {
                    var c = Color.FromArgb(rgb[3*i], rgb[3*i+1], rgb[3*i+2]);
                    keys[i].BackColor = c;
                    keys[i].ForeColor = (299*c.R + 587*c.G + 114*c.B) < 128000 ? Color.White : Color.Black;
                    keys[i].Text = $"K{i+1}\r\n#{c.R:X2}{c.G:X2}{c.B:X2}";
                }
            }
            finally { loading = false; }
        }
        void Choose(int? key)
        {
            byte[] rgb = Convert.FromHexString(presets[index].Rgb);
            int offset = 3 * (key ?? 0);
            using var picker = new ColorDialog { FullOpen = true, Color = Color.FromArgb(rgb[offset], rgb[offset+1], rgb[offset+2]) };
            if (picker.ShowDialog(dialog) != DialogResult.OK) return;
            for (int i = 0; i < 16; i++)
                if (key == null || key == i)
                {
                    rgb[3*i] = picker.Color.R; rgb[3*i+1] = picker.Color.G; rgb[3*i+2] = picker.Color.B;
                }
            presets[index].Rgb = Convert.ToHexString(rgb);
            Refresh();
            status.Text = "Local edit only. Not uploaded.";
        }
        for (int i = 0; i < 16; i++)
        {
            int k = i;
            var b = new Button { Width = 115, Height = 58, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false };
            b.Click += (_, _) => Choose(k);
            keys[i] = b;
            grid.Controls.Add(b, i%4, i/4);
        }
        root.Controls.Add(grid);
        layer.ValueChanged += (_, _) => { index = (int)layer.Value - 1; Refresh(); };
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (loading || mode.SelectedIndex < 0) return;
            presets[index].Mode = mode.SelectedIndex;
            status.Text = "Local edit only. Not uploaded.";
        };
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Width = 580 };
        var all = new Button { Text = "Set all keys...", AutoSize = true };
        all.Click += (_, _) => Choose(null);
        var save = new Button { Text = "Save local presets", AutoSize = true };
        save.Click += (_, _) => { try { Save(presets); status.Text = "Saved locally. Hardware unchanged."; }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message); } };
        var upload = new Button { Text = "Upload selected layer...", AutoSize = true, Enabled = device != null };
        var close = new Button { Text = "Close", AutoSize = true };
        close.Click += (_, _) => dialog.Close();
        actions.Controls.AddRange(new Control[] { all, save, upload, close });
        root.Controls.Add(actions);
        root.Controls.Add(status);
        dialog.FormClosing += (_, e) => { if (busy) e.Cancel = true; };
        upload.Click += async (_, _) =>
        {
            if (device == null || busy) return;
            if (MessageBox.Show(dialog, $"Send all 16 colours for layer {index+1}, mode {presets[index].Mode}? " +
                "Close the vendor application first. Lighting is experimental; current colours cannot be read back. " +
                "Related firmware has been reported to freeze with lighting changes; unplug/reconnect if necessary. " +
                "No keyboard assignments will be sent.",
                "Confirm lighting upload", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            busy = true;
            root.Enabled = false;
            try
            {
                await K8850Device.UploadLightingAsync(device, index+1, presets[index].Mode, Convert.FromHexString(presets[index].Rgb));
                status.Text = $"Layer {index+1} lighting sent. Check physically; no RGB readback available.";
            }
            catch (Exception ex) { status.Text = "Lighting upload not confirmed: " + ex.Message; }
            finally { busy = false; root.Enabled = true; }
        };
        Refresh();
        dialog.ShowDialog(owner);
    }
}
