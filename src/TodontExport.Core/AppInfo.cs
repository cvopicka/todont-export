using System.Reflection;

namespace TodontExport.Core;

public static class AppInfo
{
    public const string Name = "ToDon't Export";

    /// <summary>Version without build metadata, e.g. "0.1.0".</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        string? v = typeof(AppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(v))
        {
            return "0.0.0";
        }
        int plus = v.IndexOf('+');
        return plus < 0 ? v : v[..plus];
    }
}
