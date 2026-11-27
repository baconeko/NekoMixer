using System.Runtime.InteropServices;
using Avalonia;

namespace NekoMixer;

/// <summary>Small Win32 helpers for things Avalonia doesn't expose directly.</summary>
internal static partial class Native
{
    public const uint WM_NCCALCSIZE = 0x0083;
    public const uint WM_HOTKEY = 0x0312;
    public const uint WS_THICKFRAME = 0x00040000;

    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
    private const int DWMWA_BORDER_COLOR = 34;
    private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>The window's on-screen rectangle in physical pixels.</summary>
    public static PixelRect GetBounds(nint hwnd)
    {
        GetWindowRect(hwnd, out var r);
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>
    /// Moves/resizes to an exact physical-pixel rectangle. Done twice because moving onto a
    /// monitor with different scaling makes Windows rescale the window on the first call.
    /// </summary>
    public static void SetBounds(nint hwnd, PixelRect r)
    {
        for (int i = 0; i < 2; i++)
            SetWindowPos(hwnd, 0, r.X, r.Y, r.Width, r.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Raises the window above others without taking keyboard focus (e.g. from a game).</summary>
    public static void BringToFrontNoActivate(nint hwnd) =>
        SetWindowPos(hwnd, 0 /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>Windows 11 draws a 1px accent border around resizable windows; turn it off.</summary>
    public static void HideWindowBorder(nint hwnd)
    {
        uint color = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref color, sizeof(uint));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out RECT rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref uint value, int size);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterHotKey(nint hwnd, int id);
}
