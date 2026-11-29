using NAudio.CoreAudioApi;

namespace NekoMixer.Audio;

/// <summary>
/// Everything NekoMixer does specially for VB-Audio's Voicemeeter and VB-Cable, behind one object,
/// so the rest of the app only makes a few calls into it:
/// <list type="bullet">
/// <item>Voicemeeter gain control: the master tile can drive a Voicemeeter strip's fader instead of
/// the Windows volume (<see cref="Voicemeeter"/>, <see cref="VoicemeeterStripChannel"/>).</item>
/// <item>Volume resync: nudges VB-Audio devices whose drivers lost track of their Windows volume
/// (<see cref="VbAudioVolumeSync"/>).</item>
/// </list>
/// Used from the UI thread only.
/// </summary>
public sealed class VbAudioSupport(Settings settings) : IDisposable
{
    private VbAudioVolumeSync? _volumeSync;

    /// <summary>The default output device (owned by AudioService) and which Voicemeeter input it is, if any.</summary>
    private MMDevice? _masterDevice;
    private int? _masterInput;

    /// <summary>Starts the volume resync. Returns an error message if it couldn't start.</summary>
    public string? Start()
    {
        try
        {
            _volumeSync = new VbAudioVolumeSync();
            _volumeSync.Schedule(); // the drivers may have lost track at boot
            return null;
        }
        catch (Exception ex)
        {
            return $"VB-Audio volume resync unavailable: {ex.Message}";
        }
    }

    /// <summary>Back from sleep/hibernate: the drivers may have lost the Windows volumes.</summary>
    public void OnResumed() => _volumeSync?.Schedule();

    /// <summary>Resyncs every VB-Audio device's Windows volume now. Returns their names.</summary>
    public List<string> ResyncNow() => _volumeSync?.Resync() ?? [];

    /// <summary>Picks up changes made in Voicemeeter. Call once per poll, before reading values.</summary>
    public void Pump() => Voicemeeter.Pump();

    /// <summary>What the master tile should control for a new default output device.</summary>
    public IVolumeChannel MasterSource(MMDevice device)
    {
        _masterDevice = device;
        _masterInput = Voicemeeter.VirtualInputOf(device);
        return CreateMasterSource(MasterStrip());
    }

    /// <summary>
    /// A new source for the master tile when Voicemeeter was started or closed, or gain control was
    /// toggled, since <paramref name="current"/> was made. Null if <paramref name="current"/> is still right.
    /// </summary>
    public IVolumeChannel? UpdatedMasterSource(IVolumeChannel current)
    {
        var strip = MasterStrip();
        return strip == (current as VoicemeeterStripChannel)?.Strip ? null : CreateMasterSource(strip);
    }

    public static string MasterSubtitle(IVolumeChannel source) => source is VoicemeeterStripChannel s
        ? $"Default output device · Voicemeeter Strip[{s.Strip}] (dB)"
        : "Default output device";

    /// <summary>
    /// The Voicemeeter strip the master tile should drive: only with "Voicemeeter gain control"
    /// on and Voicemeeter running. With it off the Voicemeeter DLL is never loaded.
    /// </summary>
    private int? MasterStrip() =>
        settings.VoicemeeterGain && _masterInput is { } k ? Voicemeeter.StripFor(k) : null;

    /// <summary>
    /// Voicemeeter ignores the Windows volume of its virtual inputs unless that's enabled in the
    /// VAIO control panel, so optionally the master tile drives the strip's fader instead (which
    /// also allows boosting up to +12 dB).
    /// </summary>
    private IVolumeChannel CreateMasterSource(int? strip) => strip is { } s
        ? new VoicemeeterStripChannel(s, Voicemeeter.HardwareStrips())
        : new EndpointChannel(_masterDevice!);

    public void Dispose()
    {
        _volumeSync?.Dispose();
        Voicemeeter.Shutdown();
    }
}
