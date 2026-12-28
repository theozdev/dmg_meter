using System.ComponentModel;
using System.Diagnostics;

namespace DamageMeter.App;

internal sealed record EveClient(string Character, int ProcessId);

internal sealed record EveClientSnapshot(IReadOnlyList<EveClient> Clients, bool IsComplete)
{
    public IReadOnlyList<string> Characters => Clients.Select(client => client.Character)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
}

/// <summary>Finds logged-in character names from running EVE client window titles.</summary>
internal static class EveClientDiscovery
{
    private const string ProcessName = "ExeFile";
    private const string TitlePrefix = "EVE - ";

    public static EveClientSnapshot FindRunningCharacters()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        var clients = new List<EveClient>();
        bool complete = true;
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.MainWindowHandle != IntPtr.Zero && CharacterFromTitle(process.MainWindowTitle) is { } character)
                        clients.Add(new EveClient(character, process.Id));
                }
                catch (InvalidOperationException)
                {
                    // Retry next time instead of treating a race as a confirmed closure.
                    complete = false;
                }
                catch (Win32Exception) { complete = false; }
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        return new EveClientSnapshot(clients, complete);
    }

    public static IReadOnlyList<string> NamesFromTitles(IEnumerable<string?> titles) => titles
        .Select(CharacterFromTitle).OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    private static string? CharacterFromTitle(string? title)
    {
        if (title is null || !title.StartsWith(TitlePrefix, StringComparison.OrdinalIgnoreCase)) return null;
        string name = title[TitlePrefix.Length..].Trim();
        return name.Length is > 0 and <= 100 && !name.Any(char.IsControl) ? name : null;
    }
}
