using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace NekoMixer.Audio;

/// <summary>
/// Voicemeeter ignores the Windows volume of its virtual inputs ("Voicemeeter In 6" etc.) unless
/// that's enabled in the VAIO control panel, so with "Voicemeeter gain control" on the master tile
/// drives the matching Voicemeeter strip instead, through the VoicemeeterRemote DLL that
/// Voicemeeter installs. The DLL is only loaded when that's on and the default device is a
/// Voicemeeter input, so nothing changes for anyone else. Used through <see cref="VbAudioSupport"/>.
/// </summary>
public static partial class Voicemeeter
{
    /// <summary>
    /// Undocumented endpoint property holding the driver's KS filter path, e.g.
    /// "...\vbvoicemeetervaio2023_out6_wave_...". Unlike the device name, it can't be renamed.
    /// </summary>
    private static readonly PropertyKey KsFilterPath = new(new Guid("233164c8-1b2c-4c7d-bc68-b671687a2567"), 1);

    [GeneratedRegex(@"voicemeeter\w*?_out(\d+)_wave", RegexOptions.IgnoreCase)]
    private static partial Regex FilterPathSlot();

    [GeneratedRegex(@"^Voicemeeter In (\d+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NameSlot();

    /// <summary>
    /// Which virtual input an output device feeds: 0 for "In 6" (Banana: Strip[3]), 1 for "In 7",
    /// 2 for "In 8". Null if it isn't a Voicemeeter virtual input.
    /// </summary>
    public static int? VirtualInputOf(MMDevice device)
    {
        int? number = null;
        try
        {
            var store = device.Properties;
            if (store.Contains(KsFilterPath) && store[KsFilterPath].Value is string path &&
                FilterPathSlot().Match(path) is { Success: true } m)
                number = int.Parse(m.Groups[1].Value);
        }
        catch { /* property store unavailable: fall back to the name */ }

        if (number is null)
        {
            var name = device.FriendlyName;
            if (NameSlot().Match(name) is { Success: true } m) number = int.Parse(m.Groups[1].Value);
            // Names used by the older per-device drivers.
            else if (name.StartsWith("VoiceMeeter Input", StringComparison.OrdinalIgnoreCase)) number = 6;
            else if (name.StartsWith("VoiceMeeter Aux Input", StringComparison.OrdinalIgnoreCase)) number = 7;
            else if (name.StartsWith("VoiceMeeter VAIO3 Input", StringComparison.OrdinalIgnoreCase)) number = 8;
        }
        return number is >= 6 and <= 8 ? number - 6 : null;
    }

    /// <summary>
    /// The strip index for a virtual input in the running Voicemeeter edition, or null when
    /// Voicemeeter isn't installed/running or the edition doesn't have that input.
    /// </summary>
    public static int? StripFor(int virtualInput)
    {
        if (Remote.Edition() is not { } edition) return null;
        var (hardware, virtuals) = Layout(edition);
        return virtualInput < virtuals ? hardware + virtualInput : null;
    }

    /// <summary>Hardware strip count and virtual strip count per edition (1 standard, 2 Banana, 3 Potato).</summary>
    private static (int Hardware, int Virtual) Layout(int edition) => edition switch
    {
        1 => (2, 1),
        2 => (3, 2),
        _ => (5, 3),
    };

    /// <summary>Picks up changes made in Voicemeeter. Call once per poll, before reading values.</summary>
    public static void Pump() => Remote.Pump();

    public static void Shutdown() => Remote.Shutdown();

    /// <summary>A thin binding to VoicemeeterRemote64.dll, loaded on first use.</summary>
    internal static unsafe class Remote
    {
        private static bool _tried;
        private static bool _loggedIn;
        private static delegate* unmanaged[Stdcall]<int> _login, _logout, _isDirty;
        private static delegate* unmanaged[Stdcall]<int*, int> _getType;
        private static delegate* unmanaged[Stdcall]<byte*, float*, int> _getFloat;
        private static delegate* unmanaged[Stdcall]<byte*, float, int> _setFloat;
        private static delegate* unmanaged[Stdcall]<int, int, float*, int> _getLevel;

        private static bool EnsureLoggedIn()
        {
            if (_loggedIn) return true;
            if (_tried) return false;
            _tried = true;
            try
            {
                var dir = InstallDir();
                if (dir is null) return false;
                var lib = NativeLibrary.Load(Path.Combine(dir, "VoicemeeterRemote64.dll"));
                _login = (delegate* unmanaged[Stdcall]<int>)NativeLibrary.GetExport(lib, "VBVMR_Login");
                _logout = (delegate* unmanaged[Stdcall]<int>)NativeLibrary.GetExport(lib, "VBVMR_Logout");
                _isDirty = (delegate* unmanaged[Stdcall]<int>)NativeLibrary.GetExport(lib, "VBVMR_IsParametersDirty");
                _getType = (delegate* unmanaged[Stdcall]<int*, int>)NativeLibrary.GetExport(lib, "VBVMR_GetVoicemeeterType");
                _getFloat = (delegate* unmanaged[Stdcall]<byte*, float*, int>)NativeLibrary.GetExport(lib, "VBVMR_GetParameterFloat");
                _setFloat = (delegate* unmanaged[Stdcall]<byte*, float, int>)NativeLibrary.GetExport(lib, "VBVMR_SetParameterFloat");
                _getLevel = (delegate* unmanaged[Stdcall]<int, int, float*, int>)NativeLibrary.GetExport(lib, "VBVMR_GetLevel");
                // 0 = connected, 1 = logged in but Voicemeeter isn't running yet (it connects once it starts).
                _loggedIn = _login() is 0 or 1;
            }
            catch { /* not installed, or an unexpected DLL */ }
            return _loggedIn;
        }

        private static string? InstallDir()
        {
            const string key = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\VB:Voicemeeter {17359A74-1236-5467}";
            using var k = Registry.LocalMachine.OpenSubKey(key);
            if (k?.GetValue("UninstallString") is string uninstaller && Path.GetDirectoryName(uninstaller) is { } dir &&
                File.Exists(Path.Combine(dir, "VoicemeeterRemote64.dll")))
                return dir;
            var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "VB", "Voicemeeter");
            return File.Exists(Path.Combine(fallback, "VoicemeeterRemote64.dll")) ? fallback : null;
        }

        /// <summary>1 standard, 2 Banana, 3 Potato; null when Voicemeeter isn't available.</summary>
        public static int? Edition()
        {
            if (!EnsureLoggedIn()) return null;
            int type;
            return _getType(&type) == 0 && type is >= 1 and <= 3 ? type : null;
        }

        public static void Pump()
        {
            if (_loggedIn) _isDirty();
        }

        public static float? Get(string parameter)
        {
            if (!_loggedIn) return null;
            byte* name = stackalloc byte[64];
            Ascii(parameter, name);
            float value;
            return _getFloat(name, &value) == 0 ? value : null;
        }

        public static void Set(string parameter, float value)
        {
            if (!_loggedIn) return;
            byte* name = stackalloc byte[64];
            Ascii(parameter, name);
            _setFloat(name, value);
        }

        /// <summary>Level meter value; type 2 = input after the fader and mute.</summary>
        public static float Level(int type, int channel)
        {
            if (!_loggedIn) return 0;
            float value;
            return _getLevel(type, channel, &value) == 0 ? value : 0;
        }

        private static void Ascii(string s, byte* buffer)
        {
            int n = Encoding.ASCII.GetBytes(s, new Span<byte>(buffer, 63));
            buffer[n] = 0;
        }

        public static void Shutdown()
        {
            if (!_loggedIn) return;
            _loggedIn = false;
            _logout();
        }
    }

    /// <summary>Hardware strip count for the running edition, used to find a strip's meter channels.</summary>
    internal static int HardwareStrips() => Remote.Edition() is { } e ? Layout(e).Hardware : 0;
}

/// <summary>
/// A Voicemeeter strip's fader. The bar maps linearly onto Voicemeeter's -60..+12 dB range,
/// the same way Voicemeeter's own fader does, so 0 dB sits at 5/6 of the bar.
/// </summary>
public sealed class VoicemeeterStripChannel : IVolumeChannel
{
    public const float MinDb = -60, MaxDb = 12;

    /// <summary>
    /// After a change, Voicemeeter reports the old value for a moment; show what was set
    /// meanwhile so the slider doesn't jump back while dragging.
    /// </summary>
    private const long EchoMs = 300;

    private readonly string _gain, _mute;
    private readonly int _meterBase;
    private float _setVolume;
    private bool _setMute;
    private long _volumeHeldUntil, _muteHeldUntil;

    public VoicemeeterStripChannel(int strip, int hardwareStrips)
    {
        Strip = strip;
        _gain = $"Strip[{strip}].Gain";
        _mute = $"Strip[{strip}].Mute";
        // Meter channels: 2 per hardware strip, then 8 per virtual strip.
        _meterBase = hardwareStrips * 2 + (strip - hardwareStrips) * 8;
    }

    public int Strip { get; }

    public static float ToDb(float volume) => MinDb + Math.Clamp(volume, 0f, 1f) * (MaxDb - MinDb);
    public static float FromDb(float db) => Math.Clamp((db - MinDb) / (MaxDb - MinDb), 0f, 1f);

    public float Volume
    {
        get => Environment.TickCount64 < _volumeHeldUntil ? _setVolume
            : Voicemeeter.Remote.Get(_gain) is { } db ? FromDb(db) : _setVolume;
        set
        {
            _setVolume = Math.Clamp(value, 0f, 1f);
            _volumeHeldUntil = Environment.TickCount64 + EchoMs;
            Voicemeeter.Remote.Set(_gain, MathF.Round(ToDb(_setVolume), 1));
        }
    }

    public bool Mute
    {
        get => Environment.TickCount64 < _muteHeldUntil ? _setMute
            : Voicemeeter.Remote.Get(_mute) is { } m ? m >= 0.5f : _setMute;
        set
        {
            _setMute = value;
            _muteHeldUntil = Environment.TickCount64 + EchoMs;
            Voicemeeter.Remote.Set(_mute, value ? 1 : 0);
        }
    }

    public float Peak
    {
        get
        {
            float max = 0;
            for (int i = 0; i < 8; i++) max = Math.Max(max, Voicemeeter.Remote.Level(2, _meterBase + i));
            return Math.Min(max, 1f);
        }
    }

    public bool IsActive => true;
    public bool ShowsDb => true;

    /// <summary>
    /// "+6 dB", "0 dB", "-20 dB". The sign comes from the unrounded value, so +0.4 dB shows as
    /// "+0 dB" and only exactly 0 shows as "0 dB".
    /// </summary>
    public string FormatVolume(float volume)
    {
        float precise = MathF.Round(ToDb(volume), 1); // Voicemeeter's resolution; hides float noise
        int whole = (int)MathF.Abs(MathF.Round(precise));
        string sign = precise > 0 ? "+" : precise < 0 ? "-" : "";
        return $"{sign}{whole} dB";
    }

    /// <summary>A typed-in gain in dB ("-6", "+3.5 dB"), clamped to the fader's range.</summary>
    public float? ParseVolume(string text) =>
        VolumeText.ParseNumber(text, "dB") is { } db ? FromDb(db) : null;

    public void Dispose() { }
}
