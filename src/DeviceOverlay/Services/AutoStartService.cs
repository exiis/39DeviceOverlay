using System.IO;
using Microsoft.Win32;

namespace DeviceOverlay.Services;

/// <summary>Per-user "run at sign-in" via HKCU\...\Run. No admin rights needed.</summary>
internal sealed class AutoStartService(FileLogger logger)
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeviceOverlay";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) is string value && string.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns the state actually in effect afterwards.</summary>
    public bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                key.SetValue(ValueName, Command);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            logger.Error($"Could not {(enabled ? "enable" : "disable")} start with Windows", ex);
        }

        return IsEnabled();
    }
}
