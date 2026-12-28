using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DamageMeter.App;

public partial class MeterWindow : Window
{
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly RightHoldGesture _hold = new();
    private RightButtonHook? _rightButton;
    private MoveCaptureWindow? _captureWindow;
    private IntPtr _handle;
    private bool _rightDragging;
    private bool _hookBoundsReady;
    private bool _physicalDownObserved;
    private long _observedPressId;
    private long _cancelledPressId = -1;
    private PixelPoint _lastMoveDelta;
    private double _dragLeft, _dragTop;

    public MeterWindow()
    {
        InitializeComponent();
        _holdTimer.Tick += OnHoldTick;
        IsVisibleChanged += (_, _) => UpdateHoldTimer();
        LocationChanged += (_, _) => UpdateHookBounds();
        SizeChanged += (_, _) => UpdateHookBounds();
        Closed += (_, _) =>
        {
            _holdTimer.Stop();
            EndRightDrag();
            _rightButton?.Configure(false, default);
            _rightButton?.Dispose();
            _captureWindow?.Close();
        };
    }

    public event EventHandler? SettingsRequested;
    public event EventHandler? HideRequested;
    public event Action<string>? MoveUnavailable;
    public bool IsLocked { get; private set; }
    public bool HasVisibleMonitorArea() => _handle != IntPtr.Zero && NativeMouse.HasVisibleMonitorArea(_handle);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        NativeMouse.SetClickThrough(_handle, IsLocked);
        UpdateHoldTimer();
    }

    public void SetLocked(bool locked)
    {
        if (locked && (_rightButton is null || !_rightButton.IsRunning))
        {
            _rightButton?.Dispose();
            _rightButton = new RightButtonHook(_clock);
        }
        if (_handle != IntPtr.Zero) NativeMouse.SetClickThrough(_handle, locked);
        IsLocked = locked;
        Cursor = locked ? null : Cursors.SizeAll;
        UpdateHoldTimer();
    }

    private void UpdateHoldTimer()
    {
        _holdTimer.Stop();
        _hold.Reset();
        EndRightDrag();
        _rightButton?.Configure(false, default);
        _hookBoundsReady = false;
        _observedPressId = _rightButton?.State.PressId ?? 0;
        _cancelledPressId = -1;
        _physicalDownObserved = false;
        if (IsLocked && IsVisible && _handle != IntPtr.Zero)
        {
            UpdateHookBounds();
            _holdTimer.Start();
        }
    }

    private void UpdateHookBounds()
    {
        if (_rightButton is null) return;
        // The current press is already reserved; refresh once after the move instead
        // of querying DWM for every intermediate window position.
        if (_rightDragging) return;
        if (IsLocked && IsVisible && _handle != IntPtr.Zero &&
            NativeMouse.TryGetPhysicalBounds(_handle, out var bounds))
        {
            _rightButton.Configure(true, bounds);
            _hookBoundsReady = true;
        }
        else
        {
            _rightButton.Configure(false, default);
            _hookBoundsReady = false;
        }
    }

    private void OnHoldTick(object? sender, EventArgs e)
    {
        if (_rightButton is not { IsRunning: true })
        {
            _holdTimer.Stop();
            EndRightDrag();
            MoveUnavailable?.Invoke("Right-click move unavailable. Unlock the position in settings to move the meter.");
            return;
        }
        if (!_hookBoundsReady) UpdateHookBounds();
        var state = _rightButton.State;
        if (!state.IsHeld)
        {
            _hold.Update(false, false, default, _clock.Elapsed, out _);
            EndRightDrag();
            return;
        }
        if (state.PressId != _observedPressId)
        {
            _observedPressId = state.PressId;
            _cancelledPressId = -1;
            _physicalDownObserved = false;
            _hold.Update(false, false, state.PressPosition, state.PressedAt, out _);
            _hold.Update(true, true, state.PressPosition, state.PressedAt, out _);
        }
        if (_cancelledPressId == state.PressId) return;
        bool physicalDown = NativeMouse.IsRightDown();
        _physicalDownObserved |= physicalDown;
        // Avoid leaving a desktop-wide capture surface if a release or hook is lost.
        if ((_physicalDownObserved && !physicalDown) || _clock.Elapsed - state.PressedAt >= TimeSpan.FromSeconds(30))
        {
            _cancelledPressId = state.PressId;
            EndRightDrag();
            return;
        }
        if (!NativeMouse.TryGetPhysicalCursor(out PixelPoint cursor)) return;
        bool dragging = _hold.Update(true, true, cursor, _clock.Elapsed, out PixelPoint delta);
        if (!dragging)
        {
            EndRightDrag();
            return;
        }
        if (!_rightDragging)
        {
            try
            {
                if (_captureWindow is null)
                {
                    _captureWindow = new MoveCaptureWindow();
                    _captureWindow.MouseMove += OnCaptureMouseMove;
                    _captureWindow.UnexpectedRightRelease += (_, _) =>
                    {
                        _cancelledPressId = _observedPressId;
                        EndRightDrag();
                    };
                }
                _captureWindow.BeginMove();
                MoveIndicator.Visibility = Visibility.Visible;
                _rightDragging = true;
                _dragLeft = Left;
                _dragTop = Top;
                _lastMoveDelta = default;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                _cancelledPressId = state.PressId;
                EndRightDrag();
                MoveUnavailable?.Invoke("Could not activate the meter's move cursor.");
                return;
            }
        }
        MoveRightDrag(delta);
    }

    private void OnCaptureMouseMove(object sender, MouseEventArgs e)
    {
        if (!_rightDragging || _rightButton?.State is not { IsHeld: true } state || state.PressId != _observedPressId)
            return;
        if (!NativeMouse.TryGetPhysicalCursor(out PixelPoint cursor)) return;
        if (_hold.Update(true, true, cursor, _clock.Elapsed, out PixelPoint delta)) MoveRightDrag(delta);
    }

    private void MoveRightDrag(PixelPoint delta)
    {
        if (delta == _lastMoveDelta) return;
        var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice;
        if (transform is null) return;
        Vector movement = transform.Value.Transform(new Vector(delta.X, delta.Y));
        Left = _dragLeft + movement.X;
        Top = _dragTop + movement.Y;
        _lastMoveDelta = delta;
    }

    private void EndRightDrag()
    {
        bool wasDragging = _rightDragging;
        _rightDragging = false;
        MoveIndicator.Visibility = Visibility.Collapsed;
        if (_captureWindow?.IsVisible == true) _captureWindow.Hide();
        if (wasDragging) UpdateHookBounds();
    }

    private void OnMeterMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsLocked) return;
        if (e.ClickCount == 2)
        {
            SettingsRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);
    private void OnHideClick(object sender, RoutedEventArgs e) => HideRequested?.Invoke(this, EventArgs.Empty);
}
