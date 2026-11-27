using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace NekoMixer.Audio;

public sealed record DeviceInfo(string Id, string Name);

/// <summary>
/// Thin wrapper over Windows Core Audio (via NAudio). Everything here is called
/// from the UI thread on a timer, which keeps COM threading simple for a prototype.
/// </summary>
public sealed class AudioService : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();

    /// <summary>All active output devices, so apps moved to a non-default device stay visible.</summary>
    private readonly Dictionary<string, MMDevice> _renderDevices = [];

    /// <summary>The default output device (drives the master tile).</summary>
    public MMDevice? Device { get; private set; }

    /// <summary>Picks up the current default output device. Returns true if it changed.</summary>
    public bool EnsureDefaultDevice()
    {
        var dev = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (Device is not null && Device.ID == dev.ID)
        {
            dev.Dispose();
            return false;
        }
        Device?.Dispose();
        Device = dev;
        return true;
    }

    /// <summary>"Speakers (Realtek(R) Audio)" -> "Speakers"</summary>
    public string ShortDeviceName() => Device is null ? "Output" : ShortName(Device);

    /// <summary>"Speakers (Realtek(R) Audio)"</summary>
    public string FullDeviceName() => Device?.FriendlyName ?? "Output";

    private static string ShortName(MMDevice d)
    {
        var full = d.FriendlyName;
        var adapter = $" ({d.DeviceFriendlyName})";
        return full.EndsWith(adapter, StringComparison.Ordinal) ? full[..^adapter.Length] : full;
    }

    /// <summary>Active devices for a direction, for the per-app device pickers.</summary>
    public List<DeviceInfo> ListDevices(DataFlow flow)
    {
        var result = new List<DeviceInfo>();
        foreach (var d in _enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
        {
            try { result.Add(new DeviceInfo(d.ID, d.FriendlyName)); }
            finally { d.Dispose(); }
        }
        return result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public DeviceInfo? DefaultDevice(DataFlow flow)
    {
        try
        {
            using var d = _enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            return new DeviceInfo(d.ID, d.FriendlyName);
        }
        catch
        {
            return null; // e.g. no microphone at all
        }
    }

    /// <summary>
    /// Enumerates audio sessions on every active output device, grouped per app.
    /// Default device first, so the order matches what Windows shows.
    /// </summary>
    public List<SessionGroup> GetSessionGroups()
    {
        SyncRenderDevices();
        var result = new List<SessionGroup>();
        var byKey = new Dictionary<string, SessionGroup>(StringComparer.OrdinalIgnoreCase);

        var ordered = _renderDevices.Values.OrderByDescending(d => d.ID == Device?.ID);
        foreach (var device in ordered)
        {
            SessionCollection sessions;
            try
            {
                var manager = device.AudioSessionManager;
                manager.RefreshSessions();
                sessions = manager.Sessions;
            }
            catch
            {
                continue; // some virtual devices refuse session enumeration
            }

            for (int i = 0; i < sessions.Count; i++)
            {
                var s = sessions[i];
                if (s.State == AudioSessionState.AudioSessionStateExpired)
                {
                    s.Dispose();
                    continue;
                }

                string key;
                string? path = null;
                uint pid = 0;
                bool system = s.IsSystemSoundsSession;
                if (system)
                {
                    key = "#system";
                }
                else
                {
                    pid = s.GetProcessID;
                    path = ProcessInfo.GetExePath(pid);
                    key = path ?? $"pid:{pid}";
                }

                if (!byKey.TryGetValue(key, out var group))
                {
                    group = new SessionGroup { Key = key, ExePath = path, ProcessId = pid, IsSystemSounds = system };
                    byKey[key] = group;
                    result.Add(group);
                }
                if (!system && pid != 0) group.ProcessIds.Add(pid);
                group.DisplayNameHint ??= NullIfEmpty(s.DisplayName);
                group.Sessions.Add(s);
            }
        }
        return result;
    }

    private void SyncRenderDevices()
    {
        var seen = new HashSet<string>();
        foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            seen.Add(d.ID);
            if (_renderDevices.ContainsKey(d.ID)) d.Dispose();
            else _renderDevices[d.ID] = d;
        }
        foreach (var gone in _renderDevices.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _renderDevices[gone].Dispose();
            _renderDevices.Remove(gone);
        }
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    public void Dispose()
    {
        foreach (var d in _renderDevices.Values) d.Dispose();
        _renderDevices.Clear();
        Device?.Dispose();
        _enumerator.Dispose();
    }
}
