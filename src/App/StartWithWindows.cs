using Microsoft.Win32;

namespace AirpodMaxEq;

/// <summary>The "Start with Windows" choice, kept in the current user's standard Windows startup list.</summary>
public static class StartWithWindows
{
    /// <summary>Starts in the tray without opening the window.</summary>
    public const string TrayArgument = "--tray";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "airpodmax-eq-win";
    private static string Command => $"\"{Environment.ProcessPath}\" {TrayArgument}";

    /// <summary>False if the entry points to a copy of the app that has since moved, so ticking it again repairs it.</summary>
    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return Command.Equals(key?.GetValue(Name) as string, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
