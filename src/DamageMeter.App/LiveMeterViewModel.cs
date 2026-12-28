using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using DamageMeter.Core;

namespace DamageMeter.App;

/// <summary>Presentation state for one selected character's live events.</summary>
public sealed class LiveMeterViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly LiveLogMonitor _monitor;
    private readonly LiveCombatDisplay _display = LiveCombatDisplay.CreateForMeter(DateTimeOffset.UtcNow);
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _catalogClock = Stopwatch.StartNew();
    private readonly Stopwatch _displayClock = Stopwatch.StartNew();
    private string? _selectedCharacter;
    private long _selectionRevision;
    private string? _activePath;
    private string _status = "Scanning game logs…";
    private bool _watching;
    private bool _started;
    private bool _scanned;
    private bool _clientsScanned;
    private bool _clientScanFailed;
    private IReadOnlyList<EveClient> _runningClients = [];

    public LiveMeterViewModel(string directory) => _monitor = new LiveLogMonitor(directory);

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<string> Characters { get; } = [];
    internal IReadOnlyList<EveClient> RunningClients => _runningClients;

    public string? SelectedCharacter
    {
        get => _selectedCharacter;
        set
        {
            if (string.Equals(_selectedCharacter, value, StringComparison.OrdinalIgnoreCase)) return;
            _selectedCharacter = value;
            _selectionRevision++;
            _watching = false;
            _activePath = null;
            _display.ResetSession();
            _status = value is null ? "Select a character" : "Connecting…";
            NotifyAll();
        }
    }

    public bool IsWatching => _watching;
    public string Status
    {
        get
        {
            if (_clientScanFailed) return "Unable to fully detect EVE clients";
            if (!_clientsScanned) return "Finding running characters…";
            if (_selectedCharacter is null) return Characters.Count == 0 ? "No running characters found" : "Select a character";
            return _watching && PendingCount > 0 ? $"{_status} · {PendingCount} queued" : _status;
        }
    }
    public string SourcePath => _activePath ?? "No active log selected";
    public string OutgoingHit => FormatHit(_display.OutgoingHits.Current?.Event);
    public string IncomingNeut => FormatNeut(_display.IncomingNeuts.Current?.Event);
    public string OutgoingNeut => FormatNeut(_display.OutgoingNeuts.Current?.Event);
    public bool OutgoingHitActive => _display.OutgoingHits.Current is not null;
    public bool IncomingNeutActive => _display.IncomingNeuts.Current is not null;
    public bool OutgoingNeutActive => _display.OutgoingNeuts.Current is not null;
    public bool IncomingNeutCalibrating => _display.IncomingNeuts.Current is { Scale.IsCalibrated: false };
    public bool OutgoingNeutCalibrating => _display.OutgoingNeuts.Current is { Scale.IsCalibrated: false };
    public string IncomingNeutCalibration => IncomingNeutCalibrating ? "CAL" : "";
    public string OutgoingNeutCalibration => OutgoingNeutCalibrating ? "CAL" : "";
    public double IncomingNeutLevel => _display.IncomingNeuts.Current?.Scale.Level ?? 0;
    public double OutgoingNeutLevel => _display.OutgoingNeuts.Current?.Scale.Level ?? 0;
    public long OutgoingHitRevision => _display.OutgoingHits.Revision;
    public long IncomingNeutRevision => _display.IncomingNeuts.Revision;
    public long OutgoingNeutRevision => _display.OutgoingNeuts.Revision;
    public bool OutgoingHitIsMiss => _display.OutgoingHits.Current?.Event is MissEvent;
    public bool OutgoingHitCalibrating => _display.OutgoingHits.Current is { Event: DamageEvent, IsCalibrated: false };
    public double OutgoingHitLevel => _display.OutgoingHits.Current?.Level ?? 0;
    public double OutgoingDpsLevel => _display.OutgoingDpsLevel;
    public string OutgoingHitCalibration => OutgoingHitCalibrating
        ? $"CAL {_display.OutgoingHits.Current!.SampleCount}/{_display.OutgoingHits.Current.MinimumSamples}" : "";
    public string OutgoingHitTooltip
    {
        get
        {
            var current = _display.OutgoingHits.Current;
            if (OutgoingHitCalibrating)
                return $"Calibrating: {current!.SampleCount} of {current.MinimumSamples} hits. The hit amount is shown while the scale learns.";
            if (current?.Median is not { } median || current.Maximum is not { } maximum)
                return "The number compares each outgoing hit to recent hits. The bar shows adaptive outgoing DPS.";
            return $"Recent hits: {current.SampleCount}; median: {median.ToString("0.##", CultureInfo.InvariantCulture)}; " +
                $"highest: {maximum.ToString("0.##", CultureInfo.InvariantCulture)}. " +
                $"Recent DPS: {_display.OutgoingDps.ToString("0.##", CultureInfo.InvariantCulture)}.";
        }
    }
    private int PendingCount => _display.PendingCount;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _ = MonitorClientsAsync(_stop.Token);
        _ = MonitorAsync(_stop.Token);
    }

    private async Task MonitorClientsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var snapshot = await Task.Run(EveClientDiscovery.FindRunningCharacters, cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                ApplyClientSnapshot(snapshot);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or SecurityException)
            {
                _clientScanFailed = true;
                NotifyAll();
            }
            try { await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    // Keep existing string instances for clients that remain, so the selector does not lose its selection.
    internal void ApplyClientSnapshot(EveClientSnapshot snapshot)
    {
        if (!snapshot.IsComplete)
        {
            _clientScanFailed = true;
            NotifyAll();
            return;
        }

        _clientsScanned = true;
        _clientScanFailed = false;
        _runningClients = snapshot.Clients;
        var running = snapshot.Characters;
        if (_selectedCharacter is not null && !running.Contains(_selectedCharacter, StringComparer.OrdinalIgnoreCase))
            SelectedCharacter = null;

        for (int i = Characters.Count - 1; i >= 0; i--)
            if (!running.Contains(Characters[i], StringComparer.OrdinalIgnoreCase)) Characters.RemoveAt(i);
        for (int i = 0; i < running.Count; i++)
        {
            int current = -1;
            for (int j = 0; j < Characters.Count; j++)
                if (Characters[j].Equals(running[i], StringComparison.OrdinalIgnoreCase)) { current = j; break; }
            if (current < 0) Characters.Insert(i, running[i]);
            else if (current != i) Characters.Move(current, i);
        }
        NotifyAll();
    }

    public void Tick()
    {
        // The clock is monotonic, including when the log temporarily becomes unavailable.
        if (_display.Advance(_displayClock.Elapsed)) NotifyAll();
    }

    private async Task MonitorAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var selected = _selectedCharacter;
            var selectionRevision = _selectionRevision;
            var delay = TimeSpan.FromSeconds(1);
            var refreshCatalog = !_scanned || _catalogClock.Elapsed >= TimeSpan.FromSeconds(5);
            try
            {
                // Disk enumeration, header reads and file parsing stay off the UI thread.
                var update = await Task.Run(() => _monitor.Poll(selected, refreshCatalog, selectionRevision), cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (refreshCatalog && !string.IsNullOrWhiteSpace(selected)) { _scanned = true; _catalogClock.Restart(); }
                if (update.HasMore) delay = TimeSpan.FromMilliseconds(20);
                // A selection may have changed while the worker was polling.
                if (selectionRevision == _selectionRevision)
                {
                    if (update.Reset) _display.ResetSession();
                    _activePath = update.ActivePath;
                    _watching = update.Status == LiveMonitorStatus.Watching;
                    if (_watching)
                    {
                        _display.Add(update.Events, _displayClock.Elapsed);
                    }
                    _status = update.Status switch
                    {
                        LiveMonitorStatus.SelectCharacter => "Select a character",
                        LiveMonitorStatus.Waiting => "Waiting for character log…",
                        _ when update.DroppedLines > 0 => $"Watching {selected} · some lines could not be read",
                        _ => $"Watching {selected}"
                    };
                    Tick();
                    NotifyAll();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
            {
                if (selectionRevision == _selectionRevision)
                {
                    _watching = false;
                    _status = $"Log unavailable: {ex.Message}";
                    NotifyAll();
                }
            }

            try { await Task.Delay(delay, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    public void Dispose() => _stop.Cancel();

    private void NotifyAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    private static string FormatHit(CombatEvent? value) => value switch
    {
        DamageEvent hit => hit.Amount.ToString("#,##0.##", CultureInfo.InvariantCulture),
        MissEvent => "MISS",
        _ => "—"
    };
    private static string FormatNeut(NeutralizationEvent? value) => value is null ? "—" :
        $"{value.EnergyGJ.ToString("#,##0.##", CultureInfo.InvariantCulture)} GJ";

}
