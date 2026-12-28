using System.Runtime.InteropServices;

namespace DamageMeter.App;

internal static class ForegroundWindow
{
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    public static int ProcessId(IntPtr window) =>
        window != IntPtr.Zero && GetWindowThreadProcessId(window, out uint processId) != 0
            ? unchecked((int)processId) : 0;
}
