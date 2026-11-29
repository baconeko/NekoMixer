using Avalonia;

namespace NekoMixer;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Already running? Show that window instead (see SingleInstance for the Debug exception).
        if (!SingleInstance.Acquire()) return;
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            SingleInstance.Release();
        }
    }

    // Also used by the Avalonia XAML previewer in Visual Studio / Rider.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Render on WARP (Windows' CPU Direct3D device) instead of the graphics card: this small
            // window doesn't need the GPU, and the GPU driver alone is most of the process's memory.
            // Plain Software rendering would save the same, but loses the acrylic window backdrop.
            .With(new Win32PlatformOptions { GraphicsAdapterSelectionCallback = PreferWarp })
            .LogToTrace();

    private static int PreferWarp(IReadOnlyList<Avalonia.Platform.PlatformGraphicsDeviceAdapterDescription> adapters)
    {
        for (int i = 0; i < adapters.Count; i++)
            if (adapters[i].Description?.Contains("Microsoft Basic Render Driver", StringComparison.OrdinalIgnoreCase) == true)
                return i;
        return 0; // no WARP (shouldn't happen on Windows 8+): use the default adapter
    }
}
