using Microsoft.Win32;

namespace AccessibleDex;

/// <summary>The entry in the list of installed apps, made by the setup. Copies that were only unzipped have none.</summary>
internal static class Installed
{
    internal const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AccessibleDex";

    /// <summary>After an update the list must show the new version.</summary>
    internal static void TellWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
            if (key?.GetValue("InstallLocation") is string folder && string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase))
                key.SetValue("DisplayVersion", AppInfo.Version);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }
}
