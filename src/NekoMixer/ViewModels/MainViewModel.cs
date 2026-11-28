using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NekoMixer.Audio;

namespace NekoMixer.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private const string MasterKey = "#master";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(33);
    private const int RefreshEveryNTicks = 45; // re-scan apps about every 1.5 s

    private readonly Settings _settings;
    private readonly AudioService _audio = new();
    private readonly Dictionary<string, ChannelViewModel> _byKey = [];
    private DispatcherTimer? _timer;
    private DispatcherTimer? _statusTimer;
    private int _tick;

    public MainViewModel(Settings settings) => _settings = settings;

    public ObservableCollection<ChannelViewModel> Channels { get; } = [];

    [ObservableProperty] private int _effectiveColumns = 2;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private bool _isStatusError;

    public void Start()
    {
        if (_timer is not null) return; // already running; use SetPaused to stop/resume
        Refresh();
        _timer = new DispatcherTimer(PollInterval, DispatcherPriority.Background, (_, _) => OnTick());
        _timer.Start();
    }

    /// <summary>Column count: fixed from settings, or as many as fit at MinColumnWidth ("auto").</summary>
    public void UpdateColumns(double availableWidth)
    {
        EffectiveColumns = _settings.Columns > 0
            ? _settings.Columns
            : Math.Max(1, (int)(availableWidth / Math.Max(80, _settings.MinColumnWidth)));
    }

    public void ShowStatus(string message, bool isError = false, double seconds = 4)
    {
        StatusMessage = message;
        IsStatusError = isError;
        _statusTimer?.Stop();
        _statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(seconds), DispatcherPriority.Normal, (s, _) =>
        {
            ((DispatcherTimer)s!).Stop();
            StatusMessage = null;
        });
        _statusTimer.Start();
    }

    /// <summary>Re-scan immediately (e.g. after toggling "hide inactive").</summary>
    public void RefreshNow() => Refresh();

    public RoutingViewModel CreateRouting(ChannelViewModel channel) =>
        new(channel, _audio, pinned => SetPinned(channel, pinned));

    /// <summary>
    /// The tile whose details popup is open. It's kept on screen like a pinned app, and tiles
    /// aren't reordered while it's set, so pinning/unpinning doesn't pull the tile (and the
    /// popup anchored to it) away mid-click. Clearing it applies any pending changes.
    /// </summary>
    public string? KeepVisibleKey
    {
        get => _keepVisibleKey;
        set
        {
            if (_keepVisibleKey == value) return;
            _keepVisibleKey = value;
            if (value is null) Refresh(); // popup closed: drop hidden tiles, apply pin order
        }
    }
    private string? _keepVisibleKey;

    private bool IsPinnedKey(string key) => PinIndex(key) >= 0;

    private int PinIndex(string key) =>
        _settings.PinnedApps.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Master first, then pinned apps in the order they were pinned, then everything else in
    /// its current order. Uses Move so existing tiles aren't recreated.
    /// </summary>
    private void ApplyOrder()
    {
        if (_keepVisibleKey is not null) return;
        var desired = Channels
            .OrderBy(c => c.IsMaster ? 0 : c.IsPinned ? 1 : 2)
            .ThenBy(c => c.IsPinned ? PinIndex(c.Key) : 0) // OrderBy is stable: the rest keep their order
            .ToList();
        for (int i = 0; i < desired.Count; i++)
        {
            int current = Channels.IndexOf(desired[i]);
            if (current != i) Channels.Move(current, i);
        }
    }

    public void SetPinned(ChannelViewModel channel, bool pinned)
    {
        _settings.PinnedApps.RemoveAll(k => string.Equals(k, channel.Key, StringComparison.OrdinalIgnoreCase));
        if (pinned) _settings.PinnedApps.Add(channel.Key);
        _settings.Save();
        channel.IsPinned = pinned;
        ApplyOrder(); // skipped while a popup is open; applied when it closes
    }

    /// <summary>Stop polling while the window is hidden; there's nothing to draw.</summary>
    public void SetPaused(bool paused)
    {
        if (_timer is null) return;
        if (paused) _timer.Stop();
        else
        {
            Refresh();
            _timer.Start();
        }
    }

    private void OnTick()
    {
        if (++_tick % RefreshEveryNTicks == 0) Refresh();
        Voicemeeter.Pump();
        foreach (var c in Channels) c.Poll();
    }

    private void Refresh()
    {
        try
        {
            if (_audio.EnsureDefaultDevice())
            {
                // New default output device: start over.
                foreach (var c in Channels) c.Dispose();
                Channels.Clear();
                _byKey.Clear();
                _masterInput = Voicemeeter.VirtualInputOf(_audio.Device!);
                var strip = MasterStrip();
                var master = new ChannelViewModel(MasterKey, MasterSource(strip),
                    _audio.ShortDeviceName(), null, ChannelViewModel.GlyphSpeakers, isMaster: true)
                {
                    FullName = _audio.FullDeviceName(),
                    Subtitle = MasterSubtitle(strip),
                };
                _byKey[MasterKey] = master;
                Channels.Add(master);
            }
            else if (_byKey.TryGetValue(MasterKey, out var master))
            {
                // Voicemeeter may have been started or closed since the tile was made.
                var strip = MasterStrip();
                if (strip != (master.Source as VoicemeeterStripChannel)?.Strip)
                {
                    master.ReplaceSource(MasterSource(strip));
                    master.Subtitle = MasterSubtitle(strip);
                }
            }

            var seen = new HashSet<string> { MasterKey };
            foreach (var group in _audio.GetSessionGroups())
            {
                bool keep = IsPinnedKey(group.Key) ||
                            string.Equals(group.Key, KeepVisibleKey, StringComparison.OrdinalIgnoreCase);
                if (_settings.HideInactive && !group.IsActive && !keep)
                {
                    group.Dispose();
                    continue;
                }

                seen.Add(group.Key);
                if (_byKey.TryGetValue(group.Key, out var existing))
                {
                    existing.ReplaceSource(group);
                }
                else
                {
                    var (name, icon) = ProcessInfo.Describe(group);
                    var glyph = group.IsSystemSounds ? ChannelViewModel.GlyphSystem : ChannelViewModel.GlyphApp;
                    var vm = new ChannelViewModel(group.Key, group, name, icon, glyph, isMaster: false)
                    {
                        Subtitle = group.IsSystemSounds ? "Windows system sounds"
                            : group.ExePath is { } path ? Path.GetFileName(path)
                            : $"Process {group.ProcessId}",
                        IsPinned = IsPinnedKey(group.Key),
                    };
                    vm.PinRequested = pinned => SetPinned(vm, pinned);
                    _byKey[group.Key] = vm;
                    Channels.Add(vm);
                }
            }

            foreach (var gone in Channels.Where(c => !seen.Contains(c.Key)).ToList())
            {
                Channels.Remove(gone);
                _byKey.Remove(gone.Key);
                gone.Dispose();
            }

            ApplyOrder();
        }
        catch (Exception ex)
        {
            ShowStatus($"Audio: {ex.Message}", isError: true);
        }
    }

    /// <summary>Which Voicemeeter virtual input the default device is (null if it isn't one).</summary>
    private int? _masterInput;

    /// <summary>The Voicemeeter strip the master tile should drive, if Voicemeeter is running.</summary>
    private int? MasterStrip() => _masterInput is { } k ? Voicemeeter.StripFor(k) : null;

    /// <summary>
    /// Voicemeeter ignores the Windows volume of its virtual inputs, so for those the master
    /// tile drives the strip's fader instead (which also allows boosting up to +12 dB).
    /// </summary>
    private IVolumeChannel MasterSource(int? strip) => strip is { } s
        ? new VoicemeeterStripChannel(s, Voicemeeter.HardwareStrips())
        : new EndpointChannel(_audio.Device!);

    private static string MasterSubtitle(int? strip) => strip is { } s
        ? $"Default output device · Voicemeeter Strip[{s}] (dB)"
        : "Default output device";

    public void Dispose()
    {
        _timer?.Stop();
        foreach (var c in Channels) c.Dispose();
        _audio.Dispose();
        Voicemeeter.Shutdown();
    }
}
