using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DamageMeter.App;

internal static class NativeMouse
{
    private const int ExtendedStyle = -20;
    private const int Transparent = 0x20;
    private const int NoActivate = 0x08000000;
    private const int RightButton = 0x02;

    public static void SetClickThrough(IntPtr window, bool enabled) => SetExtendedStyle(window, Transparent, enabled);
    public static void SetNoActivate(IntPtr window) => SetExtendedStyle(window, NoActivate, true);

    private static void SetExtendedStyle(IntPtr window, int flag, bool enabled)
    {
        Marshal.SetLastPInvokeError(0);
        int style = GetWindowLong(window, ExtendedStyle);
        int error = Marshal.GetLastPInvokeError();
        if (style == 0 && error != 0) throw new Win32Exception(error);
        int updated = enabled ? style | flag : style & ~flag;
        if (updated == style) return;
        Marshal.SetLastPInvokeError(0);
        int previous = SetWindowLong(window, ExtendedStyle, updated);
        error = Marshal.GetLastPInvokeError();
        if (previous == 0 && error != 0) throw new Win32Exception(error);
    }

    public static bool IsRightDown() => (GetAsyncKeyState(RightButton) & 0x8000) != 0;

    public static bool TryGetPhysicalCursor(out PixelPoint cursor)
    {
        bool success = GetPhysicalCursorPos(out NativePoint point);
        cursor = new(point.X, point.Y);
        return success;
    }

    public static bool TryGetPhysicalBounds(IntPtr window, out PixelRect bounds)
    {
        // DWM frame bounds and low-level mouse events both use physical screen coordinates.
        int result = DwmGetWindowAttribute(window, 9, out NativeRect rect, Marshal.SizeOf<NativeRect>());
        bounds = new(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return result == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top;
    }

    public static bool HasVisibleMonitorArea(IntPtr window)
    {
        if (!GetWindowRect(window, out NativeRect rect)) return false;
        IntPtr monitor = MonitorFromRect(ref rect, 0);
        if (monitor == IntPtr.Zero) return false;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        return Math.Min(rect.Right, info.Monitor.Right) - Math.Max(rect.Left, info.Monitor.Left) >= 32 &&
               Math.Min(rect.Bottom, info.Monitor.Bottom) - Math.Max(rect.Top, info.Monitor.Top) >= 32;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalCursorPos(out NativePoint point);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
