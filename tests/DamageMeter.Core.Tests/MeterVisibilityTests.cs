using DamageMeter.App;
using Xunit;

namespace DamageMeter.Core.Tests;

public class MeterVisibilityTests
{
    private readonly EveClient[] _clients = [new("Alice", 11), new("Bob", 22)];

    [Fact]
    public void ShowsOnlyForTheSelectedClientsForegroundProcess()
    {
        var visibility = new MeterVisibility();
        Assert.False(visibility.ShouldShow(null, _clients, 11, false));
        Assert.True(visibility.ShouldShow("ALICE", _clients, 11, false));
        Assert.False(visibility.ShouldShow("Alice", _clients, 22, false));
        Assert.False(visibility.ShouldShow("Alice", _clients, 0, false));
        Assert.False(visibility.ShouldShow("Alice", [], 11, false));
        Assert.True(visibility.ShouldShow("Bob", _clients, 22, false));
    }

    [Fact]
    public void ManualHidePersistsAcrossForegroundChangesUntilRequestedAgain()
    {
        var visibility = new MeterVisibility();
        visibility.SetRequested(false);
        Assert.False(visibility.ShouldShow("Alice", _clients, 11, false));
        Assert.False(visibility.ShouldShow("Alice", _clients, 22, false));
        Assert.False(visibility.ShouldShow("Alice", _clients, 11, true));
        visibility.SetRequested(true);
        Assert.True(visibility.ShouldShow("Alice", _clients, 11, false));
        Assert.False(visibility.ShouldShow("Alice", _clients, 22, false));
    }

    [Fact]
    public void AllowsAnAlreadyVisibleUnlockedMeterToTakeFocusForMoving()
    {
        var visibility = new MeterVisibility();
        Assert.True(visibility.ShouldShow("Alice", _clients, 99, true));
        Assert.False(visibility.ShouldShow(null, _clients, 99, true));
        Assert.False(visibility.ShouldShow("Alice", [], 99, true));
    }

    [Fact]
    public void CompleteClientSnapshotsUpdateProcessIdentityWhileIncompleteOnesKeepPreviousState()
    {
        using var vm = new LiveMeterViewModel(Path.GetTempPath());
        vm.ApplyClientSnapshot(new EveClientSnapshot(_clients, true));
        vm.SelectedCharacter = "Alice";
        vm.ApplyClientSnapshot(new EveClientSnapshot([new("Alice", 33)], false));
        Assert.True(new MeterVisibility().ShouldShow("Alice", vm.RunningClients, 11, false));
        vm.ApplyClientSnapshot(new EveClientSnapshot([new("Alice", 33)], true));
        Assert.False(new MeterVisibility().ShouldShow("Alice", vm.RunningClients, 11, false));
        Assert.True(new MeterVisibility().ShouldShow("Alice", vm.RunningClients, 33, false));
    }
}
