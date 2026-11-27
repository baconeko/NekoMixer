using System.Reflection;
using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;

namespace NekoMixer;

/// <summary>Where a theme was found.</summary>
public enum ThemeOrigin { User, Portable, BuiltIn }

/// <summary>
/// Loads themes at runtime and re-applies them whenever their file is saved, so you can tweak a
/// theme and see it change immediately (like editing CSS with live reload).
///
/// Themes are looked up by name, first match wins:
///   1. User      %APPDATA%\NekoMixer\Themes\   your own themes and customized copies
///   2. Portable  &lt;exe folder&gt;\Themes\           optional, for portable setups
///   3. BuiltIn   compiled into the exe (Debug builds read the repo's Themes folder instead, live)
/// So a user file named like a built-in theme overrides it; deleting the file restores the built-in.
/// </summary>
public sealed class ThemeManager : IDisposable
{
    private const string ResourcePrefix = "Themes/"; // LogicalName set in NekoMixer.csproj
    private static readonly Assembly Asm = typeof(ThemeManager).Assembly;

    private readonly string _portableFolder = Path.Combine(AppContext.BaseDirectory, "Themes");
    private readonly string? _devFolder = DevThemeFolder();
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DispatcherTimer _debounce;
    private Styles? _current;

    public ThemeManager()
    {
        UserFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NekoMixer", "Themes");
        try { Directory.CreateDirectory(UserFolder); } catch { /* read-only profile: built-ins still work */ }

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (CurrentName is { } name && Apply(name)) Reloaded?.Invoke(name);
        };

        foreach (var dir in new[] { UserFolder, _portableFolder, _devFolder }
                     .OfType<string>().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            Watch(dir);
    }

    /// <summary>%APPDATA%\NekoMixer\Themes: where your own and customized themes live.</summary>
    public string UserFolder { get; }
    public string? CurrentName { get; private set; }

    public event Action<string>? Error;
    public event Action<string>? Reloaded;

    /// <summary>Every theme name from all sources, alphabetically.</summary>
    public IReadOnlyList<string> List() =>
        FileFolders.SelectMany(dir => Directory.GetFiles(dir, "*.axaml").Select(f => Path.GetFileNameWithoutExtension(f)!))
            .Concat(BuiltInNames())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    public ThemeOrigin? OriginOf(string name) => Resolve(name)?.Origin;

    public bool IsBuiltIn(string name) => BuiltInNames().Contains(name, StringComparer.OrdinalIgnoreCase);

    public bool Apply(string name)
    {
        try
        {
            var found = Resolve(name) ?? throw new FileNotFoundException("not found in any themes folder");
            // localAssembly lets theme files reference our own controls (xmlns:c="using:NekoMixer.Controls").
            var styles = AvaloniaRuntimeXamlLoader.Parse<Styles>(found.Xaml, Asm);

            var app = Application.Current!;
            if (_current is not null) app.Styles.Remove(_current);
            app.Styles.Add(styles); // added last, so it overrides Defaults.axaml
            _current = styles;
            CurrentName = name;

            // Optional: a theme can say whether built-in controls (menus, tooltips) should be light or dark.
            app.RequestedThemeVariant =
                styles.TryGetResource("BaseVariant", null, out var v) && v is string s &&
                s.Equals("Light", StringComparison.OrdinalIgnoreCase)
                    ? ThemeVariant.Light
                    : ThemeVariant.Dark;

            FluentBridge.Apply(app); // theme colors -> built-in controls (dropdowns, menus, ...)
            return true;
        }
        catch (Exception ex)
        {
            // Keep the previous theme on screen; just report what's wrong with the file.
            Error?.Invoke($"Theme '{name}': {FirstLine(ex.Message)}");
            return false;
        }
    }

    /// <summary>
    /// Makes the current theme editable: copies it into the user folder (same name, so the copy
    /// takes over) unless it's already there. Returns the file to edit.
    /// </summary>
    public string CustomizeCurrent()
    {
        var name = CurrentName ?? throw new InvalidOperationException("No theme is active");
        var found = Resolve(name) ?? throw new FileNotFoundException($"Theme '{name}' not found");
        var path = Path.Combine(UserFolder, name + ".axaml");
        if (found.Origin != ThemeOrigin.User)
        {
            Directory.CreateDirectory(UserFolder);
            File.WriteAllText(path, found.Xaml);
        }
        return path;
    }

    // ───────────────────────── sources ─────────────────────────

    private sealed record Found(string Xaml, ThemeOrigin Origin);

    private IEnumerable<string> FileFolders =>
        new[] { UserFolder, _portableFolder }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

    private Found? Resolve(string name)
    {
        foreach (var (dir, origin) in new[] { (UserFolder, ThemeOrigin.User), (_portableFolder, ThemeOrigin.Portable) })
        {
            var path = Path.Combine(dir, name + ".axaml");
            if (File.Exists(path)) return new Found(File.ReadAllText(path), origin);
        }
        return ReadBuiltIn(name) is { } xaml ? new Found(xaml, ThemeOrigin.BuiltIn) : null;
    }

    private IEnumerable<string> BuiltInNames() =>
        _devFolder is not null
            ? Directory.GetFiles(_devFolder, "*.axaml").Select(f => Path.GetFileNameWithoutExtension(f)!)
            : Asm.GetManifestResourceNames()
                .Where(r => r.StartsWith(ResourcePrefix, StringComparison.Ordinal) && r.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase))
                .Select(r => r[ResourcePrefix.Length..^".axaml".Length]);

    private string? ReadBuiltIn(string name)
    {
        if (_devFolder is not null)
        {
            var path = Path.Combine(_devFolder, name + ".axaml");
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        var resource = Asm.GetManifestResourceNames().FirstOrDefault(r =>
            string.Equals(r, ResourcePrefix + name + ".axaml", StringComparison.OrdinalIgnoreCase));
        if (resource is null) return null;
        using var reader = new StreamReader(Asm.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    /// <summary>Debug builds point at the repo's Themes folder so built-in themes reload live while editing.</summary>
    private static string? DevThemeFolder()
    {
        var src = Asm.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "ThemeSourceDir")?.Value;
        return src is not null && Directory.Exists(src) ? src : null;
    }

    // ───────────────────────── live reload ─────────────────────────

    private void Watch(string dir)
    {
        var w = new FileSystemWatcher(dir, "*.axaml")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        w.Changed += OnFileEvent;
        w.Created += OnFileEvent;
        w.Deleted += OnFileEvent; // deleting a customized copy falls back to the built-in
        w.Renamed += OnFileEvent; // many editors save via temp file + rename
        _watchers.Add(w);
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        bool IsCurrent(string? file) => CurrentName is not null &&
            string.Equals(Path.GetFileNameWithoutExtension(file), CurrentName, StringComparison.OrdinalIgnoreCase);
        if (!IsCurrent(e.Name) && !(e is RenamedEventArgs r && IsCurrent(r.OldName))) return;
        Dispatcher.UIThread.Post(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        });
    }

    private static string FirstLine(string s) => s.Split('\n', 2)[0].Trim();

    public void Dispose()
    {
        foreach (var w in _watchers) w.Dispose();
    }
}
