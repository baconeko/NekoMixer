using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NekoMixer.ViewModels;
using NekoMixer.Views;

namespace NekoMixer;

public partial class MainWindow : Window
{
    private const double EdgeSize = 5;      // resize border width, in DIPs
    private const double DragThreshold = 4; // movement that turns a tile click into a window drag
    private const uint WM_NCHITTEST = 0x0084, WM_EXITSIZEMOVE = 0x0232, WM_POWERBROADCAST = 0x0218;
    private const nint PBT_APMRESUMEAUTOMATIC = 0x12;
    private const nint HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14,
        HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    private readonly Settings _settings = Settings.Load();
    private readonly ThemeManager _themes = new();
    private readonly MainViewModel _vm;
    private HotkeyManager? _hotkeys;
    private nint _hwnd;

    // A press on an app tile is either a click (open device picker) or the start of a window drag.
    private PointerPressedEventArgs? _pendingPress;
    private Point _pendingPoint;
    private Border? _pendingTile;
    /// <summary>The press was on the volume number: a click there types a volume instead.</summary>
    private bool _pendingOnNumber;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(_settings);
        DataContext = _vm;

        ApplyLayout();
        Topmost = _settings.Topmost;
        ShowInTaskbar = _settings.ShowInTaskbar;
        ShowActivated = false; // appearing (e.g. via hotkey) shouldn't steal focus from a game
        if (_settings.X is int x && _settings.Y is int y)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(x, y);
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        // Borderless, but still "resizable" as far as Windows is concerned. Without WS_THICKFRAME,
        // tools like FancyZones treat the window as fixed-size and only move it.
        Win32Properties.AddWindowStylesCallback(this, (style, exStyle) => (style | Native.WS_THICKFRAME, exStyle));
        Win32Properties.AddWndProcHookCallback(this, WndProc);
        Win32Properties.SetWindowCornerPreference(this, Win32Properties.WindowCornerPreference.DoNotRound);

        _themes.Error += msg => _vm.ShowStatus(msg, isError: true, seconds: 8);
        _themes.Reloaded += name => _vm.ShowStatus($"Reloaded theme '{name}'", seconds: 1.5);
        if (!_themes.Apply(_settings.Theme) && _settings.Theme != "Midnight")
            _themes.Apply("Midnight");

        var menu = new ContextMenu();
        menu.Opening += (_, _) => BuildMenu(menu);
        Root.ContextMenu = menu;

        Root.PointerPressed += OnRootPointerPressed;
        Root.PointerMoved += OnRootPointerMoved;
        Root.PointerReleased += OnRootPointerReleased;
        Root.PointerCaptureLost += (_, _) => ClearPending(null);
        // Any press outside the box being typed in (even on a volume bar) abandons the edit.
        Root.AddHandler(PointerPressedEvent, OnAnyPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel,
            handledEventsToo: true);
        Deactivated += (_, _) => CancelVolumeEdits();

        Opened += OnOpened;
        Closing += (_, _) => SaveWindowState();
        Closed += (_, _) =>
        {
            _hotkeys?.Dispose();
            _themes.Dispose();
            _vm.Dispose();
        };
    }

    // ───────────────────────── window setup ─────────────────────────

    private void OnOpened(object? sender, EventArgs e)
    {
        // Avalonia raises Opened again every time a hidden window is shown (e.g. via the
        // Toggle hotkey). Setup must only happen once, or a second HotkeyManager is created
        // while the first still holds the shortcuts, the position gets reset, and polling doubles.
        if (_hwnd != 0) return;
        _hwnd = TryGetPlatformHandle()?.Handle ?? 0;
        Native.HideWindowBorder(_hwnd);

        // Apply the saved size in physical pixels (or center at the default size on first run).
        var current = Native.GetBounds(_hwnd);
        int w = _settings.WidthPx, h = _settings.HeightPx;
        var target = _settings.X is int x && _settings.Y is int y
            ? new PixelRect(x, y, w, h)
            : new PixelRect(current.X + (current.Width - w) / 2, current.Y + (current.Height - h) / 2, w, h);
        Native.SetBounds(_hwnd, target);

        _hotkeys = new HotkeyManager(_hwnd, OnHotkey);
        var errors = _hotkeys.Apply(_settings.Hotkeys);
        if (errors.Count > 0)
            _vm.ShowStatus($"Couldn't register shortcut: {string.Join(", ", errors.Keys)}", isError: true, seconds: 6);

        _vm.Start();

        // Launching the exe again shows this window; a newer Debug build can ask us to close.
        SingleInstance.Listen(show: ShowMixer, exit: Close);
    }

    private nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_NCCALCSIZE:
                // Client area = whole window, so the resizable frame stays invisible.
                handled = true;
                return 0;
            case WM_NCHITTEST:
                if (HitTestEdges(lParam) is { } hit)
                {
                    handled = true;
                    return hit;
                }
                break;
            case WM_EXITSIZEMOVE:
                Dispatcher.UIThread.Post(SaveWindowState);
                break;
            case WM_POWERBROADCAST when wParam == PBT_APMRESUMEAUTOMATIC:
                // Sent to every top-level window on wake, hidden ones included.
                Dispatcher.UIThread.Post(_vm.OnResumed);
                break;
        }
        if (_hotkeys?.HandleMessage(msg, wParam) == true) handled = true;
        return 0;
    }

    /// <summary>
    /// Makes the outer few pixels act as resize borders (Windows then handles the resize and
    /// shows the right cursor). Returns null for everything else so Avalonia handles it.
    /// </summary>
    private nint? HitTestEdges(nint lParam)
    {
        if (_settings.LockPosition) return null;
        int x = (short)(lParam & 0xFFFF), y = (short)((lParam >> 16) & 0xFFFF);
        var r = Native.GetBounds(_hwnd);
        int edge = (int)Math.Ceiling(EdgeSize * DesktopScaling);
        bool left = x < r.X + edge, right = x >= r.Right - edge;
        bool top = y < r.Y + edge, bottom = y >= r.Bottom - edge;
        // Corners get a larger grab area than the straight edges.
        int corner = edge * 2;
        bool nearLeft = x < r.X + corner, nearRight = x >= r.Right - corner;
        bool nearTop = y < r.Y + corner, nearBottom = y >= r.Bottom - corner;

        if ((top && nearLeft) || (left && nearTop)) return HTTOPLEFT;
        if ((top && nearRight) || (right && nearTop)) return HTTOPRIGHT;
        if ((bottom && nearLeft) || (left && nearBottom)) return HTBOTTOMLEFT;
        if ((bottom && nearRight) || (right && nearBottom)) return HTBOTTOMRIGHT;
        if (left) return HTLEFT;
        if (right) return HTRIGHT;
        if (top) return HTTOP;
        if (bottom) return HTBOTTOM;
        return null;
    }

    /// <summary>Large (default) or compact tiles. Themes can target Border.root.compact.</summary>
    private void ApplyLayout()
    {
        Tiles.ItemTemplate = (IDataTemplate)Resources[_settings.CompactView ? "CompactTile" : "LargeTile"]!;
        Root.Classes.Set("compact", _settings.CompactView);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ClientSizeProperty && Root is not null)
            _vm?.UpdateColumns(ClientSize.Width - Root.Padding.Left - Root.Padding.Right);
        else if (change.Property == IsVisibleProperty)
            _vm?.SetPaused(!IsVisible);
    }

    private void SaveWindowState()
    {
        if (_hwnd == 0) return;
        var r = Native.GetBounds(_hwnd);
        _settings.X = r.X;
        _settings.Y = r.Y;
        _settings.WidthPx = r.Width;
        _settings.HeightPx = r.Height;
        _settings.Save();
    }

    // ───────────────────────── show / hide ─────────────────────────

    private void OnHotkey(string action)
    {
        switch (action)
        {
            case HotkeyManager.Show: ShowMixer(); break;
            case HotkeyManager.Hide: Hide(); break;
            case HotkeyManager.Toggle:
                if (IsVisible) Hide();
                else ShowMixer();
                break;
        }
    }

    private void ShowMixer()
    {
        if (!IsVisible) Show();
        Native.BringToFrontNoActivate(_hwnd);
    }

    // ───────────────────────── click vs. drag ─────────────────────────

    // Only reached when nothing else (volume bar, mute button) handled the press.
    private void OnRootPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;

        if (FindTile(e.Source as Visual) is { DataContext: ChannelViewModel } tile)
        {
            // Wait to see whether this is a click or a drag.
            _pendingPress = e;
            _pendingPoint = point.Position;
            _pendingTile = tile;
            _pendingOnNumber = e.Source is TextBlock { Classes: var c } && c.Contains("percent");
            e.Pointer.Capture(Root);
            e.Handled = true;
            return;
        }
        StartMoveDrag(e);
    }

    private void OnRootPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingPress is not { } press) return;
        var d = e.GetPosition(this) - _pendingPoint;
        if (Math.Abs(d.X) < DragThreshold && Math.Abs(d.Y) < DragThreshold) return;
        ClearPending(e.Pointer);
        StartMoveDrag(press);
    }

    private void OnRootPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pendingTile is not { } tile) return;
        bool onNumber = _pendingOnNumber;
        ClearPending(e.Pointer);
        if (onNumber) BeginVolumeEdit(tile);
        else OpenRouting(tile);
    }

    // ───────────────────────── typing a volume ─────────────────────────

    private void BeginVolumeEdit(Border tile)
    {
        if (tile.DataContext is not ChannelViewModel channel) return;
        CancelVolumeEdits();
        channel.BeginEdit();
        Activate(); // the window doesn't take focus on its own (ShowActivated = false)
        // The box only becomes focusable once it's visible, after the next layout pass.
        Dispatcher.UIThread.Post(() =>
            tile.GetVisualDescendants().OfType<TextBox>().FirstOrDefault()?.Focus(), DispatcherPriority.Loaded);
    }

    private void CancelVolumeEdits()
    {
        foreach (var c in _vm.Channels) c.EndEdit(commit: false);
    }

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        for (var v = e.Source as Visual; v is not null; v = v.GetVisualParent())
            if (v is TextBox { Classes: var c } && c.Contains("volume-edit")) return;
        CancelVolumeEdits();
    }

    private void OnVolumeEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ChannelViewModel channel }) return;
        if (e.Key is Key.Enter or Key.Escape)
        {
            channel.EndEdit(commit: e.Key == Key.Enter);
            e.Handled = true;
        }
    }

    private void OnVolumeEditLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: ChannelViewModel channel }) channel.EndEdit(commit: false);
    }

    private void ClearPending(IPointer? pointer)
    {
        _pendingPress = null;
        _pendingTile = null;
        _pendingOnNumber = false;
        pointer?.Capture(null);
    }

    private void StartMoveDrag(PointerPressedEventArgs e)
    {
        if (_settings.LockPosition) return;
        BeginMoveDrag(e); // blocks until the drag finishes on Windows
        SaveWindowState();
    }

    private Border? FindTile(Visual? v)
    {
        for (; v is not null && v != Root; v = v.GetVisualParent())
            if (v is Border b && b.Classes.Contains("channel")) return b;
        return null;
    }

    private void OpenRouting(Border tile)
    {
        if (tile.DataContext is not ChannelViewModel channel) return;
        RoutingViewModel routing;
        try
        {
            routing = _vm.CreateRouting(channel);
        }
        catch (Exception ex)
        {
            _vm.ShowStatus($"Couldn't open details: {ex.Message}", isError: true);
            return;
        }
        var flyout = new Flyout
        {
            Content = new RoutingView { DataContext = routing },
            Placement = PlacementMode.BottomEdgeAlignedLeft,
        };
        flyout.FlyoutPresenterClasses.Add("routing");
        // Keep this tile on screen and in place while its popup is open; closing it applies
        // any pin changes (see MainViewModel.KeepVisibleKey).
        _vm.KeepVisibleKey = channel.Key;
        flyout.Closed += (_, _) =>
        {
            if (_vm.KeepVisibleKey == channel.Key) _vm.KeepVisibleKey = null;
        };
        flyout.ShowAt(tile);
    }

    // ───────────────────────── context menu ─────────────────────────

    private void BuildMenu(ContextMenu menu)
    {
        menu.Items.Clear();

        var columns = new MenuItem { Header = "Columns" };
        foreach (var (label, n) in new[] { ("Auto", 0), ("1", 1), ("2", 2), ("3", 3), ("4", 4) })
        {
            columns.Items.Add(Item(label, () =>
            {
                _settings.Columns = n;
                _vm.UpdateColumns(ClientSize.Width - Root.Padding.Left - Root.Padding.Right);
                _settings.Save();
            }, isChecked: _settings.Columns == n, radio: true));
        }
        menu.Items.Add(columns);

        var theme = new MenuItem { Header = "Theme" };
        foreach (var name in _themes.List())
        {
            // A user copy of a built-in theme is overriding it.
            bool customized = _themes.IsBuiltIn(name) && _themes.OriginOf(name) == ThemeOrigin.User;
            theme.Items.Add(Item(customized ? $"{name} (custom)" : name, () =>
            {
                if (_themes.Apply(name))
                {
                    _settings.Theme = name;
                    _settings.Save();
                }
            }, isChecked: string.Equals(name, _themes.CurrentName, StringComparison.OrdinalIgnoreCase), radio: true));
        }
        theme.Items.Add(new Separator());
        theme.Items.Add(Item("Customize current theme", CustomizeTheme));
        theme.Items.Add(Item("Open themes folder", () => Open(_themes.UserFolder)));
        menu.Items.Add(theme);

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Always on top", () =>
        {
            Topmost = _settings.Topmost = !_settings.Topmost;
            _settings.Save();
        }, isChecked: _settings.Topmost));
        menu.Items.Add(Item("Lock position", () =>
        {
            _settings.LockPosition = !_settings.LockPosition;
            _settings.Save();
        }, isChecked: _settings.LockPosition));
        menu.Items.Add(Item("Compact view", () =>
        {
            _settings.CompactView = !_settings.CompactView;
            ApplyLayout();
            _settings.Save();
        }, isChecked: _settings.CompactView));
        menu.Items.Add(Item("Hide inactive apps", () =>
        {
            _settings.HideInactive = !_settings.HideInactive;
            _settings.Save();
            _vm.RefreshNow();
        }, isChecked: _settings.HideInactive));
        menu.Items.Add(Item("Voicemeeter gain control", () =>
        {
            _settings.VoicemeeterGain = !_settings.VoicemeeterGain;
            _settings.Save();
            _vm.RefreshNow(); // swaps the master tile between the Windows volume and the strip
        }, isChecked: _settings.VoicemeeterGain));
        menu.Items.Add(Item("Resync VB-Audio volumes", _vm.ResyncVbAudioVolumes));
        menu.Items.Add(Item("Show in taskbar", () =>
        {
            ShowInTaskbar = _settings.ShowInTaskbar = !_settings.ShowInTaskbar;
            _settings.Save();
        }, isChecked: _settings.ShowInTaskbar));
        menu.Items.Add(Item("Start with Windows", ToggleStartup, isChecked: SafeIsStartupEnabled()));

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Position & size…", OpenPositionDialog));
        menu.Items.Add(Item("Edit keybinds…", OpenKeybinds));
        menu.Items.Add(Item("Open settings file", () =>
        {
            SaveWindowState();
            Open(Settings.FilePath);
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Exit", Close));
    }

    /// <summary>Copies the active theme into the user themes folder (if needed) and shows it in Explorer.</summary>
    private void CustomizeTheme()
    {
        try
        {
            bool alreadyCustom = _themes.CurrentName is { } n && _themes.OriginOf(n) == ThemeOrigin.User;
            var path = _themes.CustomizeCurrent();
            Process.Start("explorer.exe", $"/select,\"{path}\"");
            _vm.ShowStatus(alreadyCustom
                ? "This theme is already your own copy. Edits apply as you save."
                : $"Copied to your themes folder. Edit {Path.GetFileName(path)} and changes apply as you save; delete it to go back to the built-in.",
                seconds: 7);
        }
        catch (Exception ex)
        {
            _vm.ShowStatus($"Couldn't copy theme: {ex.Message}", isError: true);
        }
    }

    private static bool SafeIsStartupEnabled()
    {
        try { return StartupRegistration.IsEnabled(); }
        catch { return false; }
    }

    private void ToggleStartup()
    {
        try
        {
            if (StartupRegistration.IsEnabled())
            {
                StartupRegistration.Disable();
                _vm.ShowStatus("Won't start with Windows");
                return;
            }
            var other = StartupRegistration.OtherRegisteredCopy();
            StartupRegistration.Enable();
            _vm.ShowStatus(other is null
                ? "Will start with Windows"
                : $"Will start with Windows (this copy, instead of {other})", seconds: other is null ? 2.5 : 6);
        }
        catch (Exception ex)
        {
            _vm.ShowStatus($"Couldn't change startup: {ex.Message}", isError: true);
        }
    }

    private async void OpenPositionDialog()
    {
        var dialog = new PositionDialog(() => Native.GetBounds(_hwnd), r => Native.SetBounds(_hwnd, r));
        await dialog.ShowDialog(this);
        SaveWindowState();
    }

    private async void OpenKeybinds()
    {
        // Pause the shortcuts so pressing an existing one records it instead of firing it.
        _hotkeys?.UnregisterAll();
        var dialog = new KeybindsWindow(new Dictionary<string, string>(_settings.Hotkeys), values =>
        {
            _settings.Hotkeys = values;
            _settings.Save();
            var errors = _hotkeys?.Apply(values) ?? [];
            if (errors.Count > 0) _hotkeys?.UnregisterAll(); // dialog stays open; keep recording possible
            return errors;
        });
        await dialog.ShowDialog(this);
        _hotkeys?.Apply(_settings.Hotkeys);
    }

    private static MenuItem Item(string header, Action onClick, bool? isChecked = null, bool radio = false)
    {
        var item = new MenuItem { Header = header };
        if (isChecked is bool c)
        {
            item.ToggleType = radio ? MenuItemToggleType.Radio : MenuItemToggleType.CheckBox;
            item.IsChecked = c;
        }
        item.Click += (_, _) => onClick();
        return item;
    }

    private static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* nothing registered to open it */ }
    }
}
