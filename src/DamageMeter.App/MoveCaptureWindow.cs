using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DamageMeter.App;

/// <summary>Temporarily receives pointer input while the meter is being moved.</summary>
internal sealed class MoveCaptureWindow : Window
{
    public event EventHandler? UnexpectedRightRelease;

    public MoveCaptureWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        // A nonzero alpha makes a layered window hit-testable while remaining nearly invisible.
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Cursor = Cursors.SizeAll;
        PreviewMouseRightButtonUp += (_, args) =>
        {
            args.Handled = true;
            UnexpectedRightRelease?.Invoke(this, EventArgs.Empty);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMouse.SetNoActivate(new WindowInteropHelper(this).Handle);
    }

    public void BeginMove()
    {
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Show();
    }
}
