using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace NekoMixer.Views;

/// <summary>Edit the global Show / Hide / Toggle shortcuts.</summary>
public partial class KeybindsWindow : Window
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        [HotkeyManager.Show] = "Show window",
        [HotkeyManager.Hide] = "Hide window",
        [HotkeyManager.Toggle] = "Toggle show / hide",
    };

    private readonly Dictionary<string, string> _values;
    private readonly Func<Dictionary<string, string>, Dictionary<string, string>> _save;
    private readonly Dictionary<string, Button> _boxes = [];
    private readonly Dictionary<string, TextBlock> _errors = [];
    private string? _recording;

    public KeybindsWindow() : this(new(), _ => new()) { }

    /// <param name="current">action -> shortcut text</param>
    /// <param name="save">applies the shortcuts and returns action -> error for any that failed</param>
    public KeybindsWindow(Dictionary<string, string> current, Func<Dictionary<string, string>, Dictionary<string, string>> save)
    {
        InitializeComponent();
        _values = new Dictionary<string, string>(current);
        _save = save;
        BuildRows();
        // Tunnel so we see keys before the focused button turns Space/Enter into clicks.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void BuildRows()
    {
        int row = 0;
        foreach (var action in HotkeyManager.Actions)
        {
            Rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var label = new TextBlock { Text = Labels[action], Classes = { "field-label" } };
            var box = new Button
            {
                Classes = { "hotkey-box" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            box.Click += (_, _) => StartRecording(action);
            var clear = new Button { Content = "", Classes = { "icon-button" }, Margin = new Thickness(6, 0, 0, 0) };
            ToolTip.SetTip(clear, "Remove shortcut");
            clear.Click += (_, _) =>
            {
                StopRecording();
                _values.Remove(action);
                Refresh(action);
            };
            var error = new TextBlock { Classes = { "field-error" }, IsVisible = false };

            Grid.SetRow(label, row); Grid.SetColumn(label, 0);
            Grid.SetRow(box, row); Grid.SetColumn(box, 1);
            Grid.SetRow(clear, row); Grid.SetColumn(clear, 2);
            Grid.SetRow(error, row + 1); Grid.SetColumn(error, 1); Grid.SetColumnSpan(error, 2);
            Rows.Children.AddRange([label, box, clear, error]);

            _boxes[action] = box;
            _errors[action] = error;
            Refresh(action);
            row += 2;
        }
    }

    private void Refresh(string action)
    {
        _boxes[action].Content = _values.TryGetValue(action, out var t) && HotkeyManager.TryParse(t, out var g)
            ? HotkeyManager.Format(g)
            : "Not set";
        _boxes[action].Classes.Set("recording", false);
    }

    private void ShowError(string action, string? message)
    {
        _errors[action].Text = message;
        _errors[action].IsVisible = message is not null;
    }

    private void StartRecording(string action)
    {
        StopRecording();
        _recording = action;
        ShowError(action, null);
        _boxes[action].Content = "Press keys…";
        _boxes[action].Classes.Set("recording", true);
    }

    private void StopRecording()
    {
        if (_recording is { } a) Refresh(a);
        _recording = null;
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_recording is not { } action) return;
        e.Handled = true;

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            StopRecording();
            return;
        }

        if (HotkeyManager.IsModifierKey(e.Key))
        {
            // Show the modifiers held so far, e.g. "Ctrl+Alt+…"
            var mods = HotkeyManager.Format(new KeyGesture(Key.None, e.KeyModifiers));
            _boxes[action].Content = mods.Length > 0 ? mods + "+…" : "Press keys…";
            return;
        }

        if (HotkeyManager.ToVirtualKey(e.Key) is null)
        {
            ShowError(action, $"{e.Key} can't be used as a shortcut");
            return;
        }

        bool plainTypingKey = e.KeyModifiers == KeyModifiers.None &&
            (e.Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Space or Key.Enter or Key.Tab or Key.Back);
        if (plainTypingKey)
        {
            ShowError(action, "Add Ctrl, Alt, Shift or Win so normal typing isn't blocked");
            return;
        }

        _values[action] = new KeyGesture(e.Key, e.KeyModifiers).ToString();
        _recording = null;
        Refresh(action);
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        StopRecording();
        var errors = _save(new Dictionary<string, string>(_values));
        foreach (var action in HotkeyManager.Actions)
            ShowError(action, errors.GetValueOrDefault(action));
        if (errors.Count == 0) Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
