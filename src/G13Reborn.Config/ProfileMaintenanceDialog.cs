namespace G13Reborn.Config;

/// <summary>Runs before any device workspace, timers or profile editors are created.</summary>
internal sealed class ProfileMaintenanceDialog : Form
{
    public ProfileMaintenanceDialog()
    {
        Text = "G13Reborn — Offline profile maintenance";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(660, 390);
        MinimumSize = new Size(560, 350);
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(16)
        };
        Controls.Add(panel);
        panel.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(515, 0),
            Text = "Back up or restore saved G13Reborn workspace files while the main application is closed.\r\n\r\n" +
                "Includes G13 and K8850 profiles, forwarding choices, local lighting presets and window positions. " +
                "Previous-save backups are archived for manual recovery only. No hardware or Minecraft files are read or written. " +
                "Archives may contain macro text and local paths; keep them private."
        });
        var export = new Button { Text = "Create backup ZIP...", AutoSize = true };
        export.Click += (_, _) => Export();
        panel.Controls.Add(export);
        var restore = new Button { Text = "Inspect and restore ZIP...", AutoSize = true };
        restore.Click += (_, _) => Restore();
        panel.Controls.Add(restore);
        var close = new Button { Text = "Close", AutoSize = true };
        close.Click += (_, _) => Close();
        panel.Controls.Add(close);
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Workspace backup (*.zip)|*.zip", DefaultExt = "zip", AddExtension = true,
            FileName = "G13Reborn-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
            Title = "Create a new backup archive (existing files are never replaced)"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            int count = WorkspaceBackup.Export(WorkspaceBackup.SettingsDirectory, dialog.FileName);
            MessageBox.Show(this, $"Saved {count} local file(s) to:\r\n{dialog.FileName}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private void Restore()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Workspace backup (*.zip)|*.zip", CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var plan = WorkspaceBackup.Inspect(dialog.FileName);
            string summary = "Validated primary files to replace or create:\r\n\r\n" +
                string.Join("\r\n", plan.Files) +
                "\r\n\r\nDestination: " + WorkspaceBackup.SettingsDirectory +
                "\r\n\r\nExisting originals will be retained in a separate recovery folder. " +
                "Files absent from the archive and existing .bak files remain unchanged. " +
                "Restored K8850 upload history is cleared; read the physical device before comparing assignments. " +
                "Nothing is uploaded to hardware. Proceed?";
            if (MessageBox.Show(this, summary, "Confirm offline restore", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string recovery = WorkspaceBackup.Restore(WorkspaceBackup.SettingsDirectory, plan);
            MessageBox.Show(this, "Restore completed. Close maintenance and start G13Reborn normally.\r\n\r\n" +
                "Keep the original files in:\r\n" + recovery, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private void ShowError(Exception ex) => MessageBox.Show(this, ex.Message, Text,
        MessageBoxButtons.OK, MessageBoxIcon.Error);
}
