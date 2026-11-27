using NAudio.CoreAudioApi;

namespace NekoMixer.Audio;

/// <summary>Something with a volume, a mute switch and a level meter: the device master, or one app.</summary>
public interface IVolumeChannel : IDisposable
{
    /// <summary>0..1</summary>
    float Volume { get; set; }
    bool Mute { get; set; }
    /// <summary>Current output level, 0..1.</summary>
    float Peak { get; }
    /// <summary>True while the channel is actually playing audio.</summary>
    bool IsActive { get; }
}

/// <summary>The output device's master volume.</summary>
public sealed class EndpointChannel(MMDevice device) : IVolumeChannel
{
    public float Volume
    {
        get => device.AudioEndpointVolume.MasterVolumeLevelScalar;
        set => device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(value, 0f, 1f);
    }

    public bool Mute
    {
        get => device.AudioEndpointVolume.Mute;
        set => device.AudioEndpointVolume.Mute = value;
    }

    public float Peak => device.AudioMeterInformation.MasterPeakValue;
    public bool IsActive => true;

    // The device itself is owned by AudioService.
    public void Dispose() { }
}

/// <summary>
/// All audio sessions belonging to one app. Apps like browsers often open several
/// sessions, so they're grouped (by exe path) and moved together like Windows does.
/// </summary>
public sealed class SessionGroup : IVolumeChannel
{
    public required string Key { get; init; }
    public string? ExePath { get; init; }
    public uint ProcessId { get; init; }
    public bool IsSystemSounds { get; init; }
    public string? DisplayNameHint { get; set; }
    public List<AudioSessionControl> Sessions { get; } = [];
    /// <summary>Every process behind this app's sessions (used for per-app device routing).</summary>
    public HashSet<uint> ProcessIds { get; } = [];

    public float Volume
    {
        get => Sessions.Count == 0 ? 0 : Sessions.Max(s => s.SimpleAudioVolume.Volume);
        set
        {
            var v = Math.Clamp(value, 0f, 1f);
            foreach (var s in Sessions) s.SimpleAudioVolume.Volume = v;
        }
    }

    public bool Mute
    {
        get => Sessions.Count > 0 && Sessions.All(s => s.SimpleAudioVolume.Mute);
        set { foreach (var s in Sessions) s.SimpleAudioVolume.Mute = value; }
    }

    public float Peak => Sessions.Count == 0 ? 0 : Sessions.Max(s => s.AudioMeterInformation.MasterPeakValue);

    public bool IsActive => Sessions.Any(s => s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive);

    public void Dispose()
    {
        foreach (var s in Sessions) s.Dispose();
        Sessions.Clear();
    }
}
