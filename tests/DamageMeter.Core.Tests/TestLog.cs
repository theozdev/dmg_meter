using Xunit;

namespace DamageMeter.Core.Tests;

/// <summary>Real combat logs are private local fixtures and are not committed.</summary>
internal static class TestLog
{
    public static string Require(string directory, string file)
    {
        string path = Path.Combine(AppContext.BaseDirectory, directory, file);
        Assert.SkipWhen(!File.Exists(path), $"Private combat log is not available: {directory}/{file}");
        return path;
    }
}
