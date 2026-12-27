using System.ComponentModel;
using System.Diagnostics;

namespace TodontExport.Core.Platform;

public interface IBrowserLauncher
{
    /// <summary>Opens <paramref name="url"/> in the default browser. False if that is not possible here.</summary>
    bool TryOpen(string url);
}

/// <summary>Opens the person's default browser.</summary>
public sealed class SystemBrowser : IBrowserLauncher
{
    public bool TryOpen(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                return true;
            }
            if (OperatingSystem.IsLinux() && !HasDesktop())
            {
                return false; // e.g. an SSH session: no browser can be shown here
            }
            var start = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open")
            {
                UseShellExecute = false,
                // The browser's own log messages must not appear in our window, so we read and
                // discard them.
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add(url);
            Process? process = Process.Start(start);
            if (process is null)
            {
                return false;
            }
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    private static bool HasDesktop() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
}
