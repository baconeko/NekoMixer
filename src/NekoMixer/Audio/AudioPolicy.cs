using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace NekoMixer.Audio;

/// <summary>
/// Per-app output/input device selection ("App volume and device preferences" in Windows Settings).
///
/// Windows has no public API for this. Like EarTrumpet, we use the internal
/// Windows.Media.Internal.AudioPolicyConfig factory (Windows 10 21H2+ layout). Its interface
/// derives from IInspectable, which modern .NET can't import as a COM interface, so the two
/// methods we need are called straight from the vtable.
///
/// Vtable layout (from EarTrumpet's IAudioPolicyConfigFactoryVariantFor21H2):
///   0-2 IUnknown, 3-5 IInspectable, 6-24 unused,
///   25 SetPersistedDefaultAudioEndpoint, 26 GetPersistedDefaultAudioEndpoint.
/// </summary>
public static unsafe partial class AudioPolicy
{
    private const string ClassName = "Windows.Media.Internal.AudioPolicyConfig";
    private static readonly Guid IidFactory21H2 = new("ab3d4648-e242-459f-b02f-541c70306324");

    private const int SlotSetPersisted = 25;
    private const int SlotGetPersisted = 26;

    private const int RoleConsole = 0, RoleMultimedia = 1;

    // The device id format this API expects wraps the normal MMDevice id.
    private const string MmDevApiPrefix = @"\\?\SWD#MMDEVAPI#";
    private const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
    private const string CaptureSuffix = "#{2eef81be-33fa-4800-9670-1cd474972c3f}";

    private static nint _factory;
    private static bool _initialized;

    public static bool IsAvailable => Factory != 0;

    private static nint Factory
    {
        get
        {
            if (_initialized) return _factory;
            _initialized = true;
            nint name = CreateHString(ClassName);
            try
            {
                var iid = IidFactory21H2;
                if (RoGetActivationFactory(name, &iid, out var factory) >= 0) _factory = factory;
            }
            finally
            {
                WindowsDeleteString(name);
            }
            return _factory;
        }
    }

    /// <summary>The device id the process is pinned to, or null if it follows the Windows default.</summary>
    public static string? GetAppDevice(uint processId, DataFlow flow)
    {
        var f = Factory;
        if (f == 0) return null;
        var get = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint*, int>)Slot(f, SlotGetPersisted);
        nint hs = 0;
        int hr = get(f, processId, (int)flow, RoleMultimedia, &hs);
        try
        {
            if (hr < 0 || hs == 0) return null;
            var s = HStringToString(hs);
            return string.IsNullOrEmpty(s) ? null : Unwrap(s);
        }
        finally
        {
            if (hs != 0) WindowsDeleteString(hs);
        }
    }

    /// <summary>Pins the process to a device, or back to the Windows default when deviceId is null.</summary>
    public static bool SetAppDevice(uint processId, DataFlow flow, string? deviceId)
    {
        var f = Factory;
        if (f == 0) return false;
        var set = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint, int>)Slot(f, SlotSetPersisted);
        nint hs = deviceId is null ? 0 : CreateHString(Wrap(deviceId, flow));
        try
        {
            int hr1 = set(f, processId, (int)flow, RoleMultimedia, hs);
            int hr2 = set(f, processId, (int)flow, RoleConsole, hs);
            return hr1 >= 0 && hr2 >= 0;
        }
        finally
        {
            if (hs != 0) WindowsDeleteString(hs);
        }
    }

    private static void* Slot(nint comObject, int index) => (*(void***)comObject)[index];

    private static string Wrap(string id, DataFlow flow) =>
        MmDevApiPrefix + id + (flow == DataFlow.Render ? RenderSuffix : CaptureSuffix);

    private static string Unwrap(string id)
    {
        if (id.StartsWith(MmDevApiPrefix, StringComparison.OrdinalIgnoreCase)) id = id[MmDevApiPrefix.Length..];
        if (id.EndsWith(RenderSuffix, StringComparison.OrdinalIgnoreCase)) id = id[..^RenderSuffix.Length];
        if (id.EndsWith(CaptureSuffix, StringComparison.OrdinalIgnoreCase)) id = id[..^CaptureSuffix.Length];
        return id;
    }

    private static nint CreateHString(string s)
    {
        fixed (char* p = s)
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(p, (uint)s.Length, out var hs));
            return hs;
        }
    }

    private static string HStringToString(nint hs)
    {
        char* p = WindowsGetStringRawBuffer(hs, out uint len);
        return p == null ? "" : new string(p, 0, (int)len);
    }

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint classId, Guid* iid, out nint factory);

    [LibraryImport("combase.dll")]
    private static partial int WindowsCreateString(char* source, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(nint hstring, out uint length);
}
