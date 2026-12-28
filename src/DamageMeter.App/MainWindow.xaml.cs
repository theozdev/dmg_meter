using System.Windows;

namespace DamageMeter.App;

public partial class MainWindow : Window
{
    public MainWindow(LiveMeterViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    public event EventHandler? MeterToggleRequested;
    public event EventHandler? MeterLockToggleRequested;

    public void SetMeterVisible(bool visible) => MeterToggle.Content = visible ? "HIDE METER" : "SHOW METER";
    public void SetMeterLocked(bool locked) => LockToggle.Content = locked ? "UNLOCK POSITION" : "LOCK POSITION";
    public void SetSettingsNotice(string? notice)
    {
        SettingsNotice.Text = notice ?? string.Empty;
        SettingsNotice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnMeterToggleClick(object sender, RoutedEventArgs e) => MeterToggleRequested?.Invoke(this, EventArgs.Empty);
    private void OnLockToggleClick(object sender, RoutedEventArgs e) => MeterLockToggleRequested?.Invoke(this, EventArgs.Empty);
}
