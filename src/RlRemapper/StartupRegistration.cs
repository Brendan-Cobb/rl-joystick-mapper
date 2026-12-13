using Microsoft.Win32;

namespace RlRemapper;

/// <summary>Adds or removes RL Remapper from the current user's Windows sign-in programs.</summary>
internal static class StartupRegistration
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "RL Remapper";
    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else if (key.GetValue(Name) != null) key.DeleteValue(Name);
    }
}
