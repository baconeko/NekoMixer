using Avalonia.Threading;
using NAudio.CoreAudioApi;

namespace NekoMixer.Audio;

/// <summary>
/// With the Windows volume enabled in the VB-Audio drivers (e.g. "Enable Windows Volume Control"
/// in the VAIO control panel), a Voicemeeter or VB-Cable input can end up much quieter than its
/// Windows volume says (e.g. shows 50% but plays far lower) until the slider is moved. The driver
/// seems to apply the volume only when it's told about a change, so it can lose track after a
/// reboot, sleep or driver reload. This nudges every VB-Audio output device's volume one step and
/// back, which is what moving the slider by hand does.
/// Runs on startup, after resume and when audio devices come and go, whether or not the window
/// is visible. All work happens on the UI thread.
/// </summary>
public sealed class VbAudioVolumeSync : IDisposable
{
    /// <summary>
    /// Resync shortly after an event, then once more in case the driver or Voicemeeter
    /// was still starting up and reset the volume after the first pass.
    /// </summary>
    private static readonly TimeSpan SoonDelay = TimeSpan.FromSeconds(2), LaterDelay = TimeSpan.FromSeconds(20);

    private const float Step = 0.02f;

    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly MMDeviceNotificationClient _notifications;
    private readonly DispatcherTimer _soon, _later;
    private bool _disposed;

    public VbAudioVolumeSync()
    {
        _soon = OneShot(SoonDelay);
        _later = OneShot(LaterDelay);
        // Raised on a Windows audio thread that holds a lock: just hop to the UI thread.
        _notifications = _enumerator.CreateNotificationClient(useSynchronizationContext: false);
        _notifications.DeviceAdded += (_, _) => Dispatcher.UIThread.Post(Schedule);
        _notifications.DeviceStateChanged += (_, e) =>
        {
            if (e.NewState == DeviceState.Active) Dispatcher.UIThread.Post(Schedule);
        };
    }

    private DispatcherTimer OneShot(TimeSpan delay)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Resync();
        };
        return timer;
    }

    /// <summary>Schedules the two resync passes, restarting them if they're already pending.</summary>
    public void Schedule()
    {
        if (_disposed) return;
        _soon.Stop();
        _soon.Start();
        _later.Stop();
        _later.Start();
    }

    /// <summary>
    /// VB-Audio devices by their adapter name ("VB-Audio Voicemeeter VAIO", "VB-Audio Virtual
    /// Cable", "VB-Audio Hi-Fi Cable"...), which stays the same when the device is renamed.
    /// </summary>
    private static bool IsVbAudio(MMDevice device) =>
        device.DeviceFriendlyName.StartsWith("VB-Audio", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nudges every active VB-Audio output device now. Returns their names.</summary>
    public List<string> Resync()
    {
        var synced = new List<string>();
        if (_disposed) return synced;
        foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            try
            {
                if (!IsVbAudio(device)) continue;
                var endpoint = device.AudioEndpointVolume;
                float volume = endpoint.MasterVolumeLevelScalar;
                endpoint.MasterVolumeLevelScalar = volume >= 0.5f ? volume - Step : volume + Step;
                endpoint.MasterVolumeLevelScalar = volume;
                synced.Add(device.FriendlyName);
            }
            catch { /* device vanished mid-way, or refuses volume control: skip it */ }
            finally { device.Dispose(); }
        }
        return synced;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _soon.Stop();
        _later.Stop();
        _notifications.Dispose();
        _enumerator.Dispose();
    }
}
