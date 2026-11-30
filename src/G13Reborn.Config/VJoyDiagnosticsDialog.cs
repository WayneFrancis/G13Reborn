using System.Diagnostics;
using System.Text;
using G13Reborn.VirtualController;

namespace G13Reborn.Config;

internal sealed class VJoyDiagnosticsDialog : Form
{
    private readonly TextBox _report = new() { Dock = DockStyle.Fill, Multiline = true,
        ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10) };
    private readonly Button _refresh = new() { Text = "Refresh", AutoSize = true };
    private bool _busy;

    public VJoyDiagnosticsDialog()
    {
        Text = "vJoy diagnostics";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(850, 600);
        MinimumSize = new Size(520, 320);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(5) };
        var copy = new Button { Text = "Copy report", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange(new Control[] { _refresh, copy, close });
        Controls.Add(_report);
        Controls.Add(footer);
        CancelButton = close;
        copy.Click += (_, _) => { if (_report.TextLength > 0) Clipboard.SetText(_report.Text); };
        _refresh.Click += async (_, _) => await RefreshAsync();
        Shown += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        _refresh.Enabled = false;
        _report.Text = "Reading Windows and vJoy status (no device acquisition or system changes)...";
        try
        {
            // The native DLL creates its notification window on the UI thread.
            var result = VJoyDevice.Diagnose();
            var report = new StringBuilder();
            string Version(ushort? v) => v.HasValue ? $"0x{v.Value:X4}" : "Unavailable";
            string Value(object? v) => v?.ToString() ?? "Unavailable";
            report.AppendLine("G13Reborn vJoy diagnostics — read only");
            report.AppendLine($"64-bit process: {Environment.Is64BitProcess}");
            report.AppendLine($"DLL: {result.LibraryPath ?? "Not loaded"}");
            report.AppendLine($"API enabled: {Value(result.Enabled)}");
            report.AppendLine($"DLL version: {Version(result.DllVersion)}");
            report.AppendLine($"Driver version (API): {Version(result.DriverVersion)}");
            report.AppendLine($"DriverMatch: {Value(result.DriverMatch)}");
            report.AppendLine($"Device 1: {result.DeviceStatus switch
            {
                0 => "Owned by this process", 1 => "Free", 2 => "Busy (another feeder)",
                3 => "Missing", 4 => "Unknown", _ => Value(result.DeviceStatus)
            }}");
            report.AppendLine($"X axis: {Value(result.XAxis)}; Y axis: {Value(result.YAxis)}; Buttons: {Value(result.Buttons)}");
            if (result.Buttons is >= 0 and < 32)
                report.AppendLine($"Note: only {result.Buttons} virtual buttons are configured. Assignments above this count cannot work. Configure up to 32 buttons in vJoyConf if needed.");
            if (result.Error != null) report.AppendLine("API error: " + result.Error);
            report.AppendLine();
            report.AppendLine("Windows driver and Plug and Play status:");
            report.AppendLine(await QueryWindowsAsync());
            report.AppendLine();
            report.AppendLine("Recovery guidance (no commands have been executed):");
            report.AppendLine("If the vJoy PnP device is disabled (CM_PROB_DISABLED), open Administrator PowerShell.");
            report.AppendLine("Run: pnputil /scan-devices");
            report.AppendLine("Then enable the actual vJoy InstanceId listed above, for example:");
            report.AppendLine("  pnputil /enable-device \"ROOT\\HIDCLASS\\0000\"");
            report.AppendLine("Use the actual instance ID, not the example if different.");
            report.AppendLine("Verify its status is OK / CM_PROB_NONE. Restart G13Reborn normally.");
            report.AppendLine("If the device is missing, check the vJoy installation/configuration.");
            report.AppendLine("If busy, close other feeders. If axes are missing, configure X/Y in vJoyConf.");
            report.AppendLine("A stopped driver service alone does not prove the PnP device is disabled.");
            if (!IsDisposed) _report.Text = report.ToString();
        }
        catch (Exception ex)
        {
            if (!IsDisposed) _report.Text += Environment.NewLine + "Diagnostic error: " + ex.Message;
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) _refresh.Enabled = true;
        }
    }

    private static async Task<string> QueryWindowsAsync()
    {
        // Built-in Windows PowerShell, fixed read-only script. No user input is interpolated.
        const string script = """
            $ErrorActionPreference = 'Continue'
            $ProgressPreference = 'SilentlyContinue'
            'Kernel service:'
            sc.exe query vjoy
            'Installed driver file:'
            $driver = Join-Path $env:SystemRoot 'System32\drivers\vjoy.sys'
            if (Test-Path -LiteralPath $driver) {
                (Get-Item -LiteralPath $driver).VersionInfo | Format-List FileVersion,ProductVersion,CompanyName | Out-String
            } else { 'Driver file not found.' }
            'vJoy PnP devices:'
            try {
                $devices = @(Get-PnpDevice -ErrorAction Stop | Where-Object {
                    $_.FriendlyName -eq 'vJoy Device' -or $_.InstanceId -match 'VID_1234&PID_BEAD'
                })
                if ($devices.Count -eq 0) { 'No matching device found.' }
                else { $devices | Format-List FriendlyName,Status,Present,Problem,InstanceId | Out-String }
            } catch { 'PnP query failed: ' + $_.Exception.Message }
            """;
        string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-EncodedCommand");
        info.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start Windows diagnostic query.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return "Windows diagnostic query timed out.";
        }
        string output = await stdout;
        string errors = await stderr;
        return output + (string.IsNullOrWhiteSpace(errors) ? "" : Environment.NewLine + errors);
    }
}
