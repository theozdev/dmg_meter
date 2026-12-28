namespace DamageMeter.App;

/// <summary>Separates the user's visibility choice from temporary foreground changes.</summary>
internal sealed class MeterVisibility
{
    public bool IsRequested { get; private set; } = true;

    public void SetRequested(bool requested) => IsRequested = requested;

    public bool ShouldShow(string? selectedCharacter, IReadOnlyList<EveClient> clients,
        int foregroundProcessId, bool editingMeter) =>
        IsRequested && selectedCharacter is not null &&
        clients.Any(client => client.Character.Equals(selectedCharacter, StringComparison.OrdinalIgnoreCase) &&
            ((foregroundProcessId != 0 && client.ProcessId == foregroundProcessId) || editingMeter));
}
