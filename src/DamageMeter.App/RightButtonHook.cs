using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DamageMeter.App;

internal sealed record RightButtonState(bool IsHeld, long PressId, PixelPoint PressPosition, TimeSpan PressedAt);

/// <summary>Reserves right-button presses over the meter; all other input continues through Windows.</summary>
internal sealed class RightButtonHook : IDisposable
{
    private const int MouseHook = 14;
    private const int RightDown = 0x0204;
    private const int RightUp = 0x0205;
    private const uint Quit = 0x0012;
    private sealed record Configuration(bool Enabled, PixelRect Bounds);

    private readonly Stopwatch _clock;
    private readonly RightButtonReservation _reservation = new();
    private readonly HookProcedure _procedure;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private Configuration _configuration = new(false, default);
    private RightButtonState _state = new(false, 0, default, default);
    private uint _threadId;
    private int _startupError;
    private volatile bool _stopping;

    public RightButtonHook(Stopwatch clock)
    {
        _clock = clock;
        _procedure = OnMouse;
        _thread = new Thread(Run) { IsBackground = true, Name = "Meter right-button input" };
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(5)))
        {
            StopThread();
            throw new Win32Exception(1460, "Timed out starting the meter's mouse input handler.");
        }
        if (_startupError != 0) throw new Win32Exception(_startupError, "Could not reserve the meter's right-click gesture.");
    }

    public RightButtonState State => Volatile.Read(ref _state);
    public bool IsRunning => !_stopping && _thread.IsAlive;
    public void Configure(bool enabled, PixelRect bounds) => Volatile.Write(ref _configuration, new(enabled, bounds));

    private void Run()
    {
        IntPtr hook = IntPtr.Zero;
        try
        {
            // Create the thread's message queue before another thread can request shutdown.
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            Volatile.Write(ref _threadId, GetCurrentThreadId());
            hook = SetWindowsHookEx(MouseHook, _procedure, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) _startupError = Marshal.GetLastPInvokeError();
            if (hook == IntPtr.Zero && _startupError == 0) _startupError = 1;
            _ready.Set();
            if (hook == IntPtr.Zero || _stopping) return;
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        catch (Exception ex)
        {
            _startupError = ex is Win32Exception error ? error.NativeErrorCode : 1;
        }
        finally
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            var state = State;
            Volatile.Write(ref _state, state with { IsHeld = false });
            _ready.Set();
        }
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr dataPointer)
    {
        if (code < 0 || (message != (IntPtr)RightDown && message != (IntPtr)RightUp))
            return CallNextHookEx(IntPtr.Zero, code, message, dataPointer);

        try
        {
            if (message == (IntPtr)RightDown)
            {
                var data = Marshal.PtrToStructure<MouseData>(dataPointer);
                var position = new PixelPoint(data.Point.X, data.Point.Y);
                var config = Volatile.Read(ref _configuration);
                if (_reservation.Press(config.Enabled, config.Bounds, position))
                {
                    var state = State;
                    if (!state.IsHeld)
                        Volatile.Write(ref _state, new(true, state.PressId + 1, position, _clock.Elapsed));
                    return (IntPtr)1;
                }
            }
            else if (_reservation.Release())
            {
                var state = State;
                Volatile.Write(ref _state, state with { IsHeld = false });
                return (IntPtr)1;
            }
        }
        catch (Exception)
        {
            // Do not block unrelated desktop input if an unexpected hook error occurs.
        }
        return CallNextHookEx(IntPtr.Zero, code, message, dataPointer);
    }

    public void Dispose() => StopThread();

    private void StopThread()
    {
        _stopping = true;
        uint id = Volatile.Read(ref _threadId);
        if (id != 0) PostThreadMessage(id, Quit, IntPtr.Zero, IntPtr.Zero);
        if (_thread.IsAlive) _thread.Join(TimeSpan.FromSeconds(2));
    }

    private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseData { public NativePoint Point; public uint MouseDataValue, Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public IntPtr Window;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public NativePoint Point;
        public uint Private;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int type, HookProcedure procedure, IntPtr module, uint threadId);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    private static extern int GetMessage(out NativeMessage message, IntPtr window, uint minimum, uint maximum);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out NativeMessage message, IntPtr window, uint minimum, uint maximum, uint remove);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static extern IntPtr DispatchMessage(ref NativeMessage message);
    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
