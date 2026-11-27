using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NAudio.CoreAudioApi;
using NekoMixer.Audio;

namespace NekoMixer.ViewModels;

/// <summary>One entry in a device picker. Id == null means "follow the Windows default".</summary>
public sealed record DeviceOption(string? Id, string Name);

/// <summary>
/// Backs the details popup that opens when you click a tile: full name, pin star, and (for
/// real apps) which output and input device the app uses.
/// </summary>
public partial class RoutingViewModel : ObservableObject
{
    private readonly IReadOnlyCollection<uint> _processIds;
    private readonly Action<bool> _setPinned;
    private readonly bool _loading;

    public RoutingViewModel(ChannelViewModel channel, AudioService audio, Action<bool> setPinned)
    {
        _processIds = channel.ProcessIds.ToList();
        _setPinned = setPinned;
        Name = channel.FullName ?? channel.Name;
        Subtitle = channel.Subtitle;
        Icon = channel.Icon;
        Glyph = channel.Glyph;
        CanPin = channel.CanPin;
        _isPinned = channel.IsPinned;
        ShowDevices = channel.CanRoute;

        if (!ShowDevices) return; // master / system sounds: just the header

        _loading = true;
        Outputs = BuildOptions(audio, DataFlow.Render, out var currentOut);
        Inputs = BuildOptions(audio, DataFlow.Capture, out var currentIn);
        SelectedOutput = currentOut;
        SelectedInput = currentIn;
        _loading = false;

        if (!AudioPolicy.IsAvailable)
            Error = "Per-app devices aren't supported on this version of Windows.";
    }

    public string Name { get; }
    public string? Subtitle { get; }
    public Bitmap? Icon { get; }
    public string Glyph { get; }
    public bool CanPin { get; }

    /// <summary>False for tiles that can't be routed (master, system sounds): the device section is hidden.</summary>
    public bool ShowDevices { get; }
    public List<DeviceOption> Outputs { get; } = [];
    public List<DeviceOption> Inputs { get; } = [];

    [ObservableProperty] private bool _isPinned;
    [ObservableProperty] private DeviceOption? _selectedOutput;
    [ObservableProperty] private DeviceOption? _selectedInput;
    [ObservableProperty] private string? _error;

    public string PinTooltip => IsPinned
        ? "Unpin"
        : "Pin: always show this app, even while it's inactive and \"Hide inactive apps\" is on";

    [RelayCommand]
    private void TogglePin()
    {
        IsPinned = !IsPinned;
        _setPinned(IsPinned);
    }

    partial void OnIsPinnedChanged(bool value) => OnPropertyChanged(nameof(PinTooltip));
    partial void OnSelectedOutputChanged(DeviceOption? value) => Apply(DataFlow.Render, value);
    partial void OnSelectedInputChanged(DeviceOption? value) => Apply(DataFlow.Capture, value);

    private void Apply(DataFlow flow, DeviceOption? option)
    {
        if (_loading || option is null) return;
        bool ok = true;
        foreach (var pid in _processIds)
        {
            try { ok &= AudioPolicy.SetAppDevice(pid, flow, option.Id); }
            catch { ok = false; }
        }
        Error = ok ? null : "Windows refused the change (the app may have closed).";
    }

    private List<DeviceOption> BuildOptions(AudioService audio, DataFlow flow, out DeviceOption current)
    {
        var def = audio.DefaultDevice(flow);
        var options = new List<DeviceOption> { new(null, def is null ? "Default" : $"Default ({def.Name})") };
        options.AddRange(audio.ListDevices(flow).Select(d => new DeviceOption(d.Id, d.Name)));

        string? pinned = null;
        try { pinned = _processIds.Select(pid => AudioPolicy.GetAppDevice(pid, flow)).FirstOrDefault(id => id is not null); }
        catch { /* treat as default */ }

        current = options[0];
        if (pinned is not null)
        {
            var match = options.FirstOrDefault(o => string.Equals(o.Id, pinned, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                // Pinned to a device that's unplugged or disabled right now.
                match = new DeviceOption(pinned, "Unavailable device");
                options.Add(match);
            }
            current = match;
        }
        return options;
    }
}
