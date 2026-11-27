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
            .LogToTrace();
}
