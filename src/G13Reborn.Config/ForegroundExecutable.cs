using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using G13Reborn.Mapping;

namespace G13Reborn.Config;

/// <summary>Queries the foreground window owner, including our own dialogs.</summary>
internal static class ForegroundExecutable
{
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hWnd, StringBuilder text, int maxCount);

    public static ForegroundApplication Capture()
    {
        nint window = GetForegroundWindow();
        if (window == 0) return new(null);
        GetWindowThreadProcessId(window, out uint processId);
        if (processId == 0 || processId > int.MaxValue) return new(null);
        if (processId == (uint)Environment.ProcessId)
            return GetForegroundWindow() == window ? new(null, IsOwnProcess: true) : new(null);

        try
        {
            using Process process = Process.GetProcessById((int)processId);
            string executable = ExecutableProfileMatcher.NormalizeExecutableName(process.ProcessName);
            string? title = null;
            // Read only Java titles, and do not persist them.
            if (ExecutableProfileMatcher.IsJavaExecutable(executable))
            {
                var buffer = new StringBuilder(512);
                if (GetWindowText(window, buffer, buffer.Capacity) > 0) title = buffer.ToString();
            }
            // A focus change during sampling is not a reliable association.
            return GetForegroundWindow() == window ? new(executable, title) : new(null);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            return new(null);
        }
    }
}
