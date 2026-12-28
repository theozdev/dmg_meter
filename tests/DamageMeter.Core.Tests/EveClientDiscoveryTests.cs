using DamageMeter.App;
using Xunit;

namespace DamageMeter.Core.Tests;

public class EveClientDiscoveryTests
{
    [Fact]
    public void ReadsCharacterNamesFromClientTitlesAndIgnoresLoginAndOtherWindows()
    {
        string?[] titles = ["EVE - scubather", "EVE - Skithblatnir", "EVE", "EVE - ",
            "Browser - EVE - Alice", null, "EVE - Bad\nName", "eve - SCUBATHER"];
        var characters = EveClientDiscovery.NamesFromTitles(titles);
        Assert.Equal(["scubather", "Skithblatnir"], characters);
    }

    [Fact]
    public void ClientsCanBeSelectedEvenWhenTheirLogsAreMissing()
    {
        using var vm = new LiveMeterViewModel(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N")));
        vm.ApplyClientSnapshot(Snapshot(["Alice", "Bob"], true));
        Assert.Equal(["Alice", "Bob"], vm.Characters);
        vm.SelectedCharacter = "Alice";
        Assert.Equal("Alice", vm.SelectedCharacter);
        Assert.Equal("Connecting…", vm.Status);
    }

    [Fact]
    public void ClosingSelectedClientClearsSelectionAndRemovesItFromTheList()
    {
        using var vm = new LiveMeterViewModel(Path.GetTempPath());
        vm.ApplyClientSnapshot(Snapshot(["Alice", "Bob"], true));
        vm.SelectedCharacter = "Alice";
        vm.ApplyClientSnapshot(Snapshot(["Bob"], true));
        Assert.Null(vm.SelectedCharacter);
        Assert.Equal(["Bob"], vm.Characters);
        Assert.Equal("Select a character", vm.Status);
        vm.ApplyClientSnapshot(Snapshot([], true));
        Assert.Empty(vm.Characters);
        Assert.Equal("No running characters found", vm.Status);
    }

    [Fact]
    public void ClosingOtherClientsDoesNotChangeSelectionAndNewClientsAppear()
    {
        using var vm = new LiveMeterViewModel(Path.GetTempPath());
        vm.ApplyClientSnapshot(Snapshot(["Alice", "Bob"], true));
        vm.SelectedCharacter = "Bob";
        var selected = vm.Characters[1];
        vm.ApplyClientSnapshot(Snapshot(["Bob", "Carol"], true));
        Assert.Equal("Bob", vm.SelectedCharacter);
        Assert.Same(selected, vm.Characters[0]);
        Assert.Equal(["Bob", "Carol"], vm.Characters);
    }

    [Fact]
    public void IncompleteDiscoveryKeepsExistingSelectionUntilACompleteScan()
    {
        using var vm = new LiveMeterViewModel(Path.GetTempPath());
        vm.ApplyClientSnapshot(Snapshot(["Alice", "Bob"], true));
        vm.SelectedCharacter = "Alice";
        vm.ApplyClientSnapshot(Snapshot(["Bob"], false));
        Assert.Equal("Alice", vm.SelectedCharacter);
        Assert.Equal(["Alice", "Bob"], vm.Characters);
        Assert.Equal("Unable to fully detect EVE clients", vm.Status);
        vm.ApplyClientSnapshot(Snapshot(["Bob"], true));
        Assert.Null(vm.SelectedCharacter);
        Assert.Equal(["Bob"], vm.Characters);
    }

    [Fact]
    public void RestartedClientReturnsToTheListWithoutBeingSelectedAutomatically()
    {
        using var vm = new LiveMeterViewModel(Path.GetTempPath());
        vm.ApplyClientSnapshot(Snapshot(["Alice"], true));
        vm.SelectedCharacter = "Alice";
        vm.ApplyClientSnapshot(Snapshot([], true));
        vm.ApplyClientSnapshot(Snapshot(["Alice"], true));
        Assert.Equal(["Alice"], vm.Characters);
        Assert.Null(vm.SelectedCharacter);
    }

    private static EveClientSnapshot Snapshot(string[] names, bool complete) =>
        new(names.Select((name, index) => new EveClient(name, index + 1)).ToArray(), complete);
}
