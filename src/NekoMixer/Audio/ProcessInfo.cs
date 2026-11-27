using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;

namespace NekoMixer.Audio;

/// <summary>Looks up an app's exe path, friendly name and icon from its process id.</summary>
public static partial class ProcessInfo
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static readonly Dictionary<string, (string Name, AvaloniaBitmap? Icon)> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Full exe path for a pid. Uses QueryFullProcessImageName with limited rights,
    /// which (unlike Process.MainModule) also works for most elevated processes.
    /// </summary>
    public static unsafe string? GetExePath(uint pid)
    {
        if (pid == 0) return null;
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == 0) return null;
        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? new string(buffer, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Friendly name and icon for an app session group (cached per exe).</summary>
    public static (string Name, AvaloniaBitmap? Icon) Describe(SessionGroup g)
    {
        if (g.IsSystemSounds) return ("System sounds", null);

        // Sessions can name themselves; "@..." values are unresolved resource strings.
        string? hint = g.DisplayNameHint is { } h && !h.StartsWith('@') ? h : null;

        if (g.ExePath is null)
            return (hint ?? ProcessNameOrNull(g.ProcessId) ?? $"PID {g.ProcessId}", null);

        if (!Cache.TryGetValue(g.ExePath, out var info))
        {
            string name;
            try
            {
                var desc = FileVersionInfo.GetVersionInfo(g.ExePath).FileDescription;
                name = string.IsNullOrWhiteSpace(desc) ? Path.GetFileNameWithoutExtension(g.ExePath) : desc.Trim();
            }
            catch
            {
                name = Path.GetFileNameWithoutExtension(g.ExePath);
            }
            info = (name, LoadIcon(g.ExePath));
            Cache[g.ExePath] = info;
        }
        return (hint ?? info.Name, info.Icon);
    }

    private static string? ProcessNameOrNull(uint pid)
    {
        try { return Process.GetProcessById((int)pid).ProcessName; }
        catch { return null; }
    }

    private static AvaloniaBitmap? LoadIcon(string exePath)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            if (icon is null) return null;
            using var bmp = icon.ToBitmap();
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            ms.Position = 0;
            return new AvaloniaBitmap(ms);
        }
        catch
        {
            return null; // e.g. Store apps whose folder we can't read
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageName(nint process, uint flags, char* buffer, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
