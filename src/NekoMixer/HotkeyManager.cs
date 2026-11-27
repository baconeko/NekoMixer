using Avalonia.Input;

namespace NekoMixer;

/// <summary>
/// System-wide keyboard shortcuts (they work while a game or other app has focus).
/// Uses Win32 RegisterHotKey on the mixer's own window; WM_HOTKEY arrives through
/// the window's message hook and is passed to <see cref="HandleMessage"/>.
/// </summary>
public sealed class HotkeyManager(nint hwnd, Action<string> onHotkey) : IDisposable
{
    public const string Show = "Show", Hide = "Hide", Toggle = "Toggle";
    public static readonly string[] Actions = [Show, Hide, Toggle];

    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    private readonly Dictionary<int, string> _registered = [];

    /// <summary>Registers the given shortcuts, replacing all current ones. Returns action -> error text for failures.</summary>
    public Dictionary<string, string> Apply(IReadOnlyDictionary<string, string> hotkeys)
    {
        UnregisterAll();
        var errors = new Dictionary<string, string>();
        int id = 1;
        foreach (var (action, text) in hotkeys)
        {
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (!TryParse(text, out var gesture) || ToVirtualKey(gesture.Key) is not uint vk)
            {
                errors[action] = "Unsupported key";
                continue;
            }
            if (Native.RegisterHotKey(hwnd, id, ToModifiers(gesture.KeyModifiers) | MOD_NOREPEAT, vk))
                _registered[id++] = action;
            else
                errors[action] = "Already used by Windows or another app";
        }
        return errors;
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered.Keys) Native.UnregisterHotKey(hwnd, id);
        _registered.Clear();
    }

    public bool HandleMessage(uint msg, nint wParam)
    {
        if (msg != Native.WM_HOTKEY || !_registered.TryGetValue((int)wParam, out var action)) return false;
        onHotkey(action);
        return true;
    }

    public static bool TryParse(string text, out KeyGesture gesture)
    {
        try
        {
            gesture = KeyGesture.Parse(text);
            return gesture.Key != Key.None;
        }
        catch
        {
            gesture = null!;
            return false;
        }
    }

    /// <summary>Human-readable form, e.g. "Ctrl+Shift+]" (display only; settings keep KeyGesture's format).</summary>
    public static string Format(KeyGesture g)
    {
        var parts = new List<string>();
        if (g.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (g.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (g.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (g.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        if (g.Key != Key.None) parts.Add(KeyName(g.Key));
        return string.Join("+", parts);
    }

    private static string KeyName(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(k - Key.NumPad0),
        Key.OemOpenBrackets => "[", Key.OemCloseBrackets => "]", Key.OemPipe => "\\",
        Key.OemSemicolon => ";", Key.OemQuotes => "'", Key.OemComma => ",", Key.OemPeriod => ".",
        Key.OemQuestion => "/", Key.OemTilde => "`", Key.OemPlus => "=", Key.OemMinus => "-",
        Key.Multiply => "Num *", Key.Add => "Num +", Key.Subtract => "Num -", Key.Divide => "Num /",
        Key.Decimal => "Num .", Key.Back => "Backspace", Key.Next => "PageDown", Key.Prior => "PageUp",
        Key.Scroll => "ScrollLock", Key.Snapshot => "PrintScreen",
        _ => k.ToString(),
    };

    public static bool IsModifierKey(Key k) => k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static uint ToModifiers(KeyModifiers m) =>
        (m.HasFlag(KeyModifiers.Alt) ? MOD_ALT : 0) |
        (m.HasFlag(KeyModifiers.Control) ? MOD_CONTROL : 0) |
        (m.HasFlag(KeyModifiers.Shift) ? MOD_SHIFT : 0) |
        (m.HasFlag(KeyModifiers.Meta) ? MOD_WIN : 0);

    /// <summary>Avalonia Key -> Win32 virtual-key code.</summary>
    public static uint? ToVirtualKey(Key k)
    {
        if (k is >= Key.A and <= Key.Z) return 0x41 + (uint)(k - Key.A);
        if (k is >= Key.D0 and <= Key.D9) return 0x30 + (uint)(k - Key.D0);
        if (k is >= Key.F1 and <= Key.F24) return 0x70 + (uint)(k - Key.F1);
        if (k is >= Key.NumPad0 and <= Key.NumPad9) return 0x60 + (uint)(k - Key.NumPad0);
        return k switch
        {
            Key.Space => 0x20, Key.Enter => 0x0D, Key.Tab => 0x09, Key.Back => 0x08,
            Key.Insert => 0x2D, Key.Delete => 0x2E, Key.Home => 0x24, Key.End => 0x23,
            Key.PageUp => 0x21, Key.PageDown => 0x22,
            Key.Left => 0x25, Key.Up => 0x26, Key.Right => 0x27, Key.Down => 0x28,
            Key.Pause => 0x13, Key.Scroll => 0x91, Key.PrintScreen => 0x2C,
            Key.Multiply => 0x6A, Key.Add => 0x6B, Key.Subtract => 0x6D, Key.Decimal => 0x6E, Key.Divide => 0x6F,
            Key.OemSemicolon => 0xBA, Key.OemPlus => 0xBB, Key.OemComma => 0xBC, Key.OemMinus => 0xBD,
            Key.OemPeriod => 0xBE, Key.OemQuestion => 0xBF, Key.OemTilde => 0xC0,
            Key.OemOpenBrackets => 0xDB, Key.OemPipe => 0xDC, Key.OemCloseBrackets => 0xDD, Key.OemQuotes => 0xDE,
            Key.VolumeMute => 0xAD, Key.VolumeDown => 0xAE, Key.VolumeUp => 0xAF,
            Key.MediaNextTrack => 0xB0, Key.MediaPreviousTrack => 0xB1, Key.MediaStop => 0xB2,
            Key.MediaPlayPause => 0xB3,
            _ => null,
        };
    }

    public void Dispose() => UnregisterAll();
}
