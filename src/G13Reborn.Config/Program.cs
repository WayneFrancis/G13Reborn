namespace G13Reborn.Config;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool maintenance = args.Length == 1 && args[0] == "--profile-maintenance";
        if (args.Length != 0 && !maintenance)
        {
            MessageBox.Show("Unknown argument. Use --profile-maintenance for offline backup and restore.",
                "G13Reborn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Both normal and maintenance launches share the same per-session lock.
        // Never let a loaded editor save stale data over an offline restore.
        using var mutex = new System.Threading.Mutex(false, @"Local\G13Reborn.Config.Workspace");
        bool acquired;
        try { acquired = mutex.WaitOne(0); }
        catch (System.Threading.AbandonedMutexException) { acquired = true; }
        if (!acquired)
        {
            MessageBox.Show("Close the other G13Reborn configuration or maintenance window first.",
                "G13Reborn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            if (maintenance)
            {
                // Older builds did not participate in the mutex.
                var processes = System.Diagnostics.Process.GetProcessesByName("G13Reborn.Config");
                try
                {
                    if (processes.Any(p => p.Id != Environment.ProcessId))
                    {
                        MessageBox.Show("Another G13Reborn.Config process is running. Close it before maintenance.",
                            "G13Reborn", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
                finally { foreach (var process in processes) process.Dispose(); }
                Application.Run(new ProfileMaintenanceDialog());
            }
            else Application.Run(new MainForm());
        }
        finally { mutex.ReleaseMutex(); }
    }
}
