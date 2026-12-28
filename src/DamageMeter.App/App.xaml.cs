using System.ComponentModel;
using System.IO;
using System.Security;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DamageMeter.App;

public partial class App : Application
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly MeterVisibility _visibility = new();
    private LiveMeterViewModel? _viewModel;
    private MeterPreferencesStore? _preferencesStore;
    private MainWindow? _settings;
    private MeterWindow? _meter;
    private bool _canSavePreferences = true;
    private bool _preferencesDirty;
    private bool _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var directory = e.Args.Length >= 2 && e.Args[0] == "--log-directory"
            ? e.Args[1]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EVE", "logs", "Gamelogs");
        var viewModel = new LiveMeterViewModel(directory);
        _viewModel = viewModel;
        var settings = new MainWindow(viewModel);
        var meter = new MeterWindow { DataContext = viewModel };
        _settings = settings;
        _meter = meter;
        _preferencesStore = new MeterPreferencesStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DamageMeter", "settings.json"));
        MeterPreferences preferences;
        try { preferences = _preferencesStore.Load(); }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            preferences = new MeterPreferences();
            _canSavePreferences = false;
            settings.SetSettingsNotice("Could not load settings; position will not be saved. Check settings.json.");
        }
        MainWindow = settings;

        settings.MeterToggleRequested += (_, _) =>
        {
            _visibility.SetRequested(!_visibility.IsRequested);
            settings.SetMeterVisible(_visibility.IsRequested);
            UpdateMeterVisibility();
        };
        settings.MeterLockToggleRequested += (_, _) =>
        {
            try
            {
                meter.SetLocked(!meter.IsLocked);
                settings.SetMeterLocked(meter.IsLocked);
                ScheduleSave();
            }
            catch (Win32Exception)
            {
                settings.SetSettingsNotice("Could not change click-through mode.");
            }
        };
        meter.SettingsRequested += (_, _) =>
        {
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Show();
            settings.Activate();
        };
        meter.HideRequested += (_, _) => HideMeter();
        meter.MoveUnavailable += message => settings.SetSettingsNotice(message);
        meter.Closing += (_, args) =>
        {
            if (_shuttingDown) return;
            args.Cancel = true;
            HideMeter();
        };
        settings.Closed += (_, _) =>
        {
            _shuttingDown = true;
            SavePreferences();
            meter.Close();
        };

        settings.Show();
        bool hasPosition = preferences.Left is double left && double.IsFinite(left) &&
                           preferences.Top is double top && double.IsFinite(top);
        meter.Left = hasPosition ? preferences.Left!.Value : settings.Left + settings.ActualWidth + 12;
        meter.Top = hasPosition ? preferences.Top!.Value : settings.Top;
        new WindowInteropHelper(meter).EnsureHandle();
        if (!meter.HasVisibleMonitorArea())
        {
            meter.Left = settings.Left;
            meter.Top = settings.Top;
        }
        try { meter.SetLocked(preferences.IsLocked); }
        catch (Win32Exception) { settings.SetSettingsNotice("Could not enable click-through mode."); }
        settings.SetMeterLocked(meter.IsLocked);
        meter.LocationChanged += (_, _) => ScheduleSave();
        _saveTimer.Tick += (_, _) => SavePreferences();
        _timer.Tick += (_, _) =>
        {
            viewModel.Tick();
            UpdateMeterVisibility();
        };
        viewModel.Start();
        _timer.Start();
    }

    private void HideMeter()
    {
        _visibility.SetRequested(false);
        _settings?.SetMeterVisible(false);
        UpdateMeterVisibility();
    }

    private void UpdateMeterVisibility()
    {
        if (_meter is not { } meter || _viewModel is not { } viewModel) return;
        IntPtr foreground = ForegroundWindow.GetForegroundWindow();
        bool editing = meter.IsVisible && !meter.IsLocked &&
            foreground != IntPtr.Zero && foreground == new WindowInteropHelper(meter).Handle;
        bool show = _visibility.ShouldShow(viewModel.SelectedCharacter, viewModel.RunningClients,
            ForegroundWindow.ProcessId(foreground), editing);
        if (show && !meter.IsVisible) meter.Show();
        else if (!show && meter.IsVisible) meter.Hide();
    }

    private static bool IsSettingsError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or JsonException or SecurityException or NotSupportedException;

    private void ScheduleSave()
    {
        if (!_canSavePreferences) return;
        _preferencesDirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SavePreferences()
    {
        _saveTimer.Stop();
        if (!_preferencesDirty || !_canSavePreferences || _meter is null || _preferencesStore is null) return;
        try
        {
            _preferencesStore.Save(new MeterPreferences { Left = _meter.Left, Top = _meter.Top, IsLocked = _meter.IsLocked });
            _preferencesDirty = false;
            _settings?.SetSettingsNotice(null);
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            _settings?.SetSettingsNotice("Could not save meter position. Check settings.json access.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        _timer.Stop();
        SavePreferences();
        _viewModel?.Dispose();
        base.OnExit(e);
    }
}
