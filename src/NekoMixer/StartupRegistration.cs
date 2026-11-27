using Microsoft.Win32;

namespace NekoMixer;

/// <summary>
/// "Start with Windows" via the per-user Run key (no admin needed; shows up in
/// Task Manager > Startup apps). The registry is the source of truth, so changes made in
/// Task Manager are reflected here too.
/// </summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Task Manager's enable/disable switch lives here, separately from the Run entry itself.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "NekoMixer";

    private static string ThisExe => Environment.ProcessPath ?? throw new InvalidOperationException("Unknown exe path");

    /// <summary>True if Windows will start this exe at sign-in.</summary>
    public static bool IsEnabled() =>
        RegisteredPath() is { } path && SamePath(path, ThisExe) && !DisabledInTaskManager();

    /// <summary>The exe registered for startup, if it's a different copy than this one.</summary>
    public static string? OtherRegisteredCopy() =>
        RegisteredPath() is { } path && !SamePath(path, ThisExe) ? path : null;

    public static void Enable()
    {
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            run.SetValue(ValueName, $"\"{ThisExe}\"");
        // Clear a "disabled" mark left by Task Manager; no entry means enabled.
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public static void Disable()
    {
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            run?.DeleteValue(ValueName, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string? RegisteredPath()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        return run?.GetValue(ValueName) is string command ? ExePathFromCommand(command) : null;
    }

    /// <summary>Task Manager stores 12 bytes; an odd first byte (e.g. 03) means "disabled".</summary>
    private static bool DisabledInTaskManager()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        return approved?.GetValue(ValueName) is byte[] { Length: > 0 } data && (data[0] & 1) == 1;
    }

    /// <summary>"\"C:\x\NekoMixer.exe\" --arg" -> C:\x\NekoMixer.exe</summary>
    private static string ExePathFromCommand(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 0 ? command[1..end] : command.Trim('"');
        }
        int space = command.IndexOf(' ');
        return space > 0 ? command[..space] : command;
    }

    private static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
}
