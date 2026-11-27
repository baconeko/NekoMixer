using Avalonia;
using Avalonia.Controls;

namespace NekoMixer;

/// <summary>
/// Built-in Fluent controls (dropdowns, the right-click menu, tooltips, dialog buttons and number
/// boxes) take their colors from Fluent's own resource names (ComboBoxBackground,
/// MenuFlyoutItemBackgroundPointerOver, ...). This copies the active theme's colors onto those
/// names, so a theme only needs to define our own keys (TextBrush, AccentBrush, ...) and every
/// built-in control follows.
///
/// Each Fluent key lists our keys in priority order: optional specific keys a theme can define
/// for fine control (e.g. MenuBackgroundBrush), then the general key used as the fallback.
/// </summary>
public static class FluentBridge
{
    // Shared fallback chains.
    private static readonly string[] Text = ["TextBrush"];
    private static readonly string[] Subtle = ["SubtleTextBrush"];
    private static readonly string[] Accent = ["AccentBrush"];
    private static readonly string[] Outline = ["ControlBorderBrush", "DropdownBorderBrush", "VolumeTrackBrush"];
    private static readonly string[] Hover = ["ControlHoverBrush", "ChannelHoverBrush"];
    private static readonly string[] Popup = ["DialogBackgroundBrush"];

    private static readonly (string Fluent, string[] Ours)[] Map =
    [
        // ── Device dropdowns: closed box ──
        ("ComboBoxBackground", ["DropdownBackgroundBrush", "ChannelBackgroundBrush"]),
        ("ComboBoxBackgroundUnfocused", ["DropdownBackgroundBrush", "ChannelBackgroundBrush"]),
        ("ComboBoxBackgroundPointerOver", ["DropdownHoverBrush", .. Hover]),
        ("ComboBoxBackgroundPressed", ["DropdownHoverBrush", .. Hover]),
        ("ComboBoxBorderBrush", ["DropdownBorderBrush", .. Outline]),
        ("ComboBoxBorderBrushPointerOver", ["DropdownBorderBrush", .. Outline]),
        ("ComboBoxBorderBrushPressed", Accent),
        ("ComboBoxBackgroundBorderBrushFocused", Accent),
        ("ComboBoxBackgroundBorderBrushUnfocused", ["DropdownBorderBrush", .. Outline]),
        ("ComboBoxForeground", Text),
        ("ComboBoxForegroundFocused", Text),
        ("ComboBoxForegroundFocusedPressed", Text),
        ("ComboBoxPlaceHolderForeground", Subtle),
        ("ComboBoxDropDownGlyphForeground", Subtle),
        ("ComboBoxDropDownGlyphForegroundFocused", Text),
        ("ComboBoxDropDownGlyphForegroundFocusedPressed", Text),

        // ── Device dropdowns: opened list ──
        ("ComboBoxDropDownBackground", ["DropdownListBackgroundBrush", .. Popup]),
        ("ComboBoxDropDownBorderBrush", ["DropdownBorderBrush", .. Outline]),
        ("ComboBoxItemForeground", Text),
        ("ComboBoxItemForegroundPointerOver", Text),
        ("ComboBoxItemForegroundPressed", Text),
        ("ComboBoxItemForegroundSelected", ["DropdownSelectedTextBrush", .. Text]),
        ("ComboBoxItemForegroundSelectedPointerOver", ["DropdownSelectedTextBrush", .. Text]),
        ("ComboBoxItemForegroundSelectedPressed", ["DropdownSelectedTextBrush", .. Text]),
        ("ComboBoxItemBackgroundPointerOver", ["DropdownHoverBrush", .. Hover]),
        ("ComboBoxItemBackgroundPressed", ["DropdownHoverBrush", .. Hover]),
        ("ComboBoxItemBackgroundSelected", ["DropdownSelectedBrush", .. Hover]),
        ("ComboBoxItemBackgroundSelectedPointerOver", ["DropdownSelectedBrush", .. Hover]),
        ("ComboBoxItemBackgroundSelectedPressed", ["DropdownSelectedBrush", .. Hover]),

        // ── Right-click menu (and its submenus; checkmarks follow the item text color) ──
        ("MenuFlyoutPresenterBackground", ["MenuBackgroundBrush", .. Popup]),
        ("MenuFlyoutPresenterBorderBrush", ["MenuBorderBrush", .. Outline]),
        ("MenuFlyoutItemBackgroundPointerOver", ["MenuHoverBrush", .. Hover]),
        ("MenuFlyoutItemBackgroundPressed", ["MenuHoverBrush", .. Hover]),
        ("MenuFlyoutItemForeground", Text),
        ("MenuFlyoutItemForegroundPointerOver", ["MenuHoverTextBrush", .. Text]),
        ("MenuFlyoutItemForegroundPressed", ["MenuHoverTextBrush", .. Text]),
        ("MenuFlyoutItemKeyboardAcceleratorTextForeground", Subtle),
        ("MenuFlyoutItemKeyboardAcceleratorTextForegroundPointerOver", Subtle),
        ("MenuFlyoutItemKeyboardAcceleratorTextForegroundPressed", Subtle),
        ("MenuFlyoutSubItemChevron", Subtle),
        ("MenuFlyoutSubItemChevronPointerOver", ["MenuHoverTextBrush", .. Text]),
        ("MenuFlyoutSubItemChevronPressed", ["MenuHoverTextBrush", .. Text]),
        ("MenuFlyoutSubItemChevronSubMenuOpened", ["MenuHoverTextBrush", .. Text]),

        // ── Tooltips ──
        ("ToolTipBackground", ["TooltipBackgroundBrush", .. Popup]),
        ("ToolTipBorderBrush", Outline),
        ("ToolTipForeground", Text),

        // ── Dialog buttons ──
        ("ButtonBackground", ["ControlBackgroundBrush", "ChannelHoverBrush"]),
        ("ButtonBackgroundPointerOver", ["ControlHoverBrush", "VolumeTrackBrush"]),
        ("ButtonBackgroundPressed", ["ControlPressedBrush", "ChannelBackgroundBrush"]),
        ("ButtonBorderBrush", Outline),
        ("ButtonBorderBrushPointerOver", Outline),
        ("ButtonBorderBrushPressed", Accent),
        ("ButtonForeground", Text),
        ("ButtonForegroundPointerOver", Text),
        ("ButtonForegroundPressed", Text),
        ("AccentButtonBackground", Accent),
        ("AccentButtonBackgroundPointerOver", ["AccentHoverBrush", .. Accent]),
        ("AccentButtonBackgroundPressed", ["AccentHoverBrush", .. Accent]),
        ("AccentButtonBorderBrush", Accent),
        ("AccentButtonBorderBrushPointerOver", ["AccentHoverBrush", .. Accent]),
        ("AccentButtonBorderBrushPressed", ["AccentHoverBrush", .. Accent]),
        ("AccentButtonForeground", ["AccentTextBrush"]),
        ("AccentButtonForegroundPointerOver", ["AccentTextBrush"]),
        ("AccentButtonForegroundPressed", ["AccentTextBrush"]),

        // ── Number boxes (Position & size) and their up/down buttons ──
        ("TextControlBackground", ["InputBackgroundBrush", "ChannelBackgroundBrush"]),
        ("TextControlBackgroundPointerOver", ["InputBackgroundBrush", "ChannelHoverBrush"]),
        ("TextControlBackgroundFocused", ["InputBackgroundBrush", .. Popup]),
        ("TextControlBorderBrush", Outline),
        ("TextControlBorderBrushPointerOver", Outline),
        ("TextControlBorderBrushFocused", Accent),
        ("TextControlForeground", Text),
        ("TextControlForegroundPointerOver", Text),
        ("TextControlForegroundFocused", Text),
        ("TextControlPlaceholderForeground", Subtle),
        ("RepeatButtonBackground", ["ControlBackgroundBrush", "ChannelHoverBrush"]),
        ("RepeatButtonBackgroundPointerOver", ["ControlHoverBrush", "VolumeTrackBrush"]),
        ("RepeatButtonBackgroundPressed", ["ControlPressedBrush", "ChannelBackgroundBrush"]),
        ("RepeatButtonBorderBrush", Outline),
        ("RepeatButtonBorderBrushPointerOver", Outline),
        ("RepeatButtonBorderBrushPressed", Accent),
        ("RepeatButtonForeground", Text),
        ("RepeatButtonForegroundPointerOver", Text),
        ("RepeatButtonForegroundPressed", Text),
    ];

    private static readonly ResourceDictionary Bridge = new();
    private static bool _attached;

    /// <summary>Call after the theme's styles are in Application.Styles (again after every theme change).</summary>
    public static void Apply(Application app)
    {
        if (!_attached)
        {
            // Application.Resources is searched before Application.Styles, so these win over Fluent's values.
            app.Resources.MergedDictionaries.Add(Bridge);
            _attached = true;
        }

        Bridge.Clear();
        foreach (var (fluent, ours) in Map)
        {
            foreach (var key in ours)
            {
                // Search the styles (theme file, then Defaults.axaml), not our own bridge.
                if (app.Styles.TryGetResource(key, app.ActualThemeVariant, out var value) && value is not null)
                {
                    Bridge[fluent] = value;
                    break;
                }
            }
        }
    }
}
