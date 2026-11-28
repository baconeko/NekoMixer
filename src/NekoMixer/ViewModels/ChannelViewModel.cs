using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NekoMixer.Audio;

namespace NekoMixer.ViewModels;

/// <summary>One tile in the mixer: the device master or an app.</summary>
public partial class ChannelViewModel : ObservableObject, IDisposable
{
    // Segoe Fluent Icons glyphs, used when there's no app icon.
    public const string GlyphSpeakers = "";
    public const string GlyphSystem = "";
    public const string GlyphApp = "";

    private IVolumeChannel _source;
    private bool _syncing;

    public ChannelViewModel(string key, IVolumeChannel source, string name, Bitmap? icon, string glyph, bool isMaster)
    {
        Key = key;
        _source = source;
        _name = name;
        _icon = icon;
        _glyph = glyph;
        IsMaster = isMaster;
        Poll();
    }

    public string Key { get; }
    public bool IsMaster { get; }

    /// <summary>Processes behind this tile; empty for the master and system sounds.</summary>
    public IReadOnlyCollection<uint> ProcessIds =>
        _source is SessionGroup { IsSystemSounds: false } g ? g.ProcessIds : [];

    /// <summary>Only real apps can be sent to a specific device.</summary>
    public bool CanRoute => ProcessIds.Count > 0;

    /// <summary>Untruncated name for the details popup (e.g. the device name including its adapter).</summary>
    public string? FullName { get; init; }

    /// <summary>Small second line in the details popup, e.g. "firefox.exe".</summary>
    public string? Subtitle { get; set; }

    /// <summary>What's currently behind the tile (the master switches when Voicemeeter starts/stops).</summary>
    public IVolumeChannel Source => _source;

    /// <summary>The master is always shown; apps with an unstable identity (no exe path) can't be remembered.</summary>
    public bool CanPin => !IsMaster && !Key.StartsWith("pid:", StringComparison.Ordinal);

    /// <summary>Pinned apps stay visible while inactive, even with "Hide inactive apps" on.</summary>
    [ObservableProperty] private bool _isPinned;

    [ObservableProperty] private string _name;
    [ObservableProperty] private Bitmap? _icon;
    [ObservableProperty] private string _glyph;

    /// <summary>0..1, two-way bound to the volume bar.</summary>
    [ObservableProperty] private double _volume;
    [ObservableProperty] private bool _isMuted;
    /// <summary>0..1, smoothed level meter.</summary>
    [ObservableProperty] private double _peak;
    [ObservableProperty] private bool _isActive = true;

    /// <summary>Percent, or dB when the tile drives a Voicemeeter strip.</summary>
    public string Percent => _source.FormatVolume((float)Volume);

    /// <summary>The label shows dB (a Voicemeeter strip), which needs a wider label: `TextBlock.percent.db`.</summary>
    public bool ShowsDb => _source is VoicemeeterStripChannel;

    partial void OnVolumeChanged(double value)
    {
        OnPropertyChanged(nameof(Percent));
        if (!_syncing) Safe(() => _source.Volume = (float)value);
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (!_syncing) Safe(() => _source.Mute = value);
    }

    [RelayCommand]
    private void ToggleMute() => IsMuted = !IsMuted;

    /// <summary>True while the volume number is replaced by a box to type a value into.</summary>
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string? _editText;

    /// <summary>Starts typing a volume; the box starts empty with the current value as a hint.</summary>
    public void BeginEdit()
    {
        EditText = null;
        IsEditing = true;
    }

    /// <summary>Applies the typed value (on commit) unless it's blank or not a number.</summary>
    public void EndEdit(bool commit)
    {
        if (!IsEditing) return;
        IsEditing = false;
        if (commit && !string.IsNullOrWhiteSpace(EditText) && _source.ParseVolume(EditText) is { } v)
            Volume = v;
    }

    /// <summary>Set by MainViewModel: persists the pin and re-sorts the tiles.</summary>
    public Action<bool>? PinRequested { get; set; }

    [RelayCommand]
    private void TogglePin() => PinRequested?.Invoke(!IsPinned);

    /// <summary>Called ~30x/sec: pulls current state so changes made elsewhere (keyboard keys, Windows mixer) show up.</summary>
    public void Poll()
    {
        _syncing = true;
        try
        {
            var v = _source.Volume;
            if (Math.Abs(v - Volume) > 0.001) Volume = v;
            IsMuted = _source.Mute;
            IsActive = _source.IsActive;

            // Instant attack, smooth decay: looks like a real meter instead of flickering.
            double raw = _source.Peak;
            double decayed = Peak * 0.82;
            Peak = raw >= decayed ? raw : (decayed < 0.002 ? 0 : decayed);
        }
        catch
        {
            // Session went away between refreshes; the next refresh will drop it.
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Swaps in freshly enumerated sessions for the same app.</summary>
    public void ReplaceSource(IVolumeChannel source)
    {
        var old = _source;
        _source = source;
        old.Dispose();
        if (old.GetType() != source.GetType())
        {
            Poll(); // a different kind of source: show its value right away
            OnPropertyChanged(nameof(Percent));
            OnPropertyChanged(nameof(ShowsDb));
        }
    }

    private static void Safe(Action a)
    {
        try { a(); } catch { /* device/session vanished */ }
    }

    public void Dispose() => _source.Dispose();
}
