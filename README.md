# NekoMixer

Compact, themeable per-app volume mixer for Windows, built with Avalonia.
I was tired of opening Xbox Game Bar

## Download

Download the compiled executable from the Releases section at the right =^-.-^=

## Building

In Visual Studio: right-click the **NekoMixer** project → **Publish…**, choose the **win-x64** profile, click **Publish**. Or from a terminal:

```bash
dotnet publish src/NekoMixer -p:PublishProfile=win-x64
```

## Usage

- **Drag** anywhere to move, drag any edge or corner to resize. Window tools like PowerToys FancyZones can move and resize it too.
- **Click an app's icon** to mute it.
- **Click the volume number** to type a volume (Enter applies; Esc, clicking away or leaving it blank keeps the old one). With Voicemeeter gain control on, the master tile of a Voicemeeter input shows dB, from -60 to +12.
- **Voicemeeter inputs**: Voicemeeter ignores their Windows volume unless it's enabled in the VAIO control panel. Either enable it there, or turn on **Voicemeeter gain control** (right-click menu, off by default) to have the master tile drive the Voicemeeter strip's gain instead.
- **VB-Audio volume resync**: with the Windows volume enabled in the driver (e.g. in the VAIO control panel), a Voicemeeter or VB-Cable input can play much quieter than its Windows volume says until the slider is moved. NekoMixer nudges the volume of every VB-Audio device one step and back on startup, after waking from sleep and when audio devices change. If one still sounds off, use **Resync VB-Audio volumes** in the right-click menu.
- **Click an app's name or tile** to choose which input/output device that app uses.
- **Right-click** anywhere for columns, theme, always-on-top, lock position, position/size, keybinds, settings.

## Theming

Themes are `.axaml` files. **Saving a theme file re-applies it immediately**, a broken theme shows an error and keeps the previous look.

The app finds themes by name in three places (first match wins):

1. `%APPDATA%\NekoMixer\Themes\`: your own themes and customized copies (right-click > Theme > Open themes folder).
2. A `Themes` folder next to the exe, if there is one.
3. Built-in themes compiled into the exe.

To change a built-in theme, pick it and choose **Theme > Customize current theme**. That copies it into your folder under the same name, so your copy takes over (shown as "(custom)"); delete the copy to get the original back.

`Defaults.axaml` holds the base look (compiled in). A theme only needs to override what it changes.

### Theme reference

| CSS | Avalonia selector |
| --- | --- |
| `.channel` | `Border.channel` (type + class) |
| `.channel:hover` | `Border.channel:pointerover` |
| `.channel.muted .name` | `Border.channel.muted TextBlock.name` |
| `.a > .b` | `Border.a > TextBlock.b` |
| inside a component | `c\|VolumeBar /template/ Border#PART_Fill` |

Properties are set with `<Setter Property="..." Value="..."/>`. Colors are `#RRGGBB` or `#AARRGGBB` (alpha first, unlike CSS). A rule that sets a property should target one element type (no `A, B` lists when the types differ).

| Element | Selector |
| --- | --- |
| Window background | `Border.root` (`.compact` in compact view) |
| Tile | `Border.channel` with `.master` `.muted` `.inactive` `.pinned` `.routable`, and `.large` or `.compact` |
| Icon / mute button | `Button.mute` |
| Text | `TextBlock.name` `.percent` (`.db` when it shows Voicemeeter dB) `.glyph` `.mute-badge` |
| Volume bar | `c\|VolumeBar`, parts `PART_Track` `PART_Fill` `PART_Peak` `PART_Thumb`, `:dragging` |
| Star on large tiles | `Button.tile-pin` (`.pinned`) |
| Details popup | `FlyoutPresenter.routing`, `TextBlock.routing-title` `-subtitle` `-label` `-note`, `Button.pin` |
| Dialogs | `:is(Window).dialog` |
| Device dropdowns | `ComboBox`, `ComboBoxItem`, list: `ComboBox /template/ Border#PopupBorder` |
| Message toast | `Border.status` (`.error`) |

Set custom colors: `WindowBackgroundBrush`, `ChannelBackgroundBrush`, `ChannelHoverBrush`, `TextBrush`, `SubtleTextBrush`, `AccentBrush`, `AccentTextBrush`, `VolumeTrackBrush`, `VolumeFillBrush`, `VolumePeakBrush`, `VolumeThumbBrush`, `MutedFillBrush`, `MuteBadgeBrush`, `DialogBackgroundBrush`, `StatusBackgroundBrush`, `StatusErrorBrush`, `ErrorTextBrush`. `BaseVariant` (`Dark`/`Light`) sets the look of anything not themed, like dialog title bars.

Built-in controls (dropdowns, right-click menu, tooltips, dialog buttons and number boxes) follow those colors automatically. Optional keys for finer control that revert to the general colors when left out: `DropdownBackgroundBrush` `DropdownHoverBrush` `DropdownBorderBrush` `DropdownListBackgroundBrush` `DropdownSelectedBrush` `DropdownSelectedTextBrush` `MenuBackgroundBrush` `MenuBorderBrush` `MenuHoverBrush` `MenuHoverTextBrush` `TooltipBackgroundBrush` `InputBackgroundBrush` `ControlBackgroundBrush` `ControlHoverBrush` `ControlPressedBrush` `ControlBorderBrush` `AccentHoverBrush`. To change the corner rounding of all built-in controls, override Fluent's `ControlCornerRadius` and `OverlayCornerRadius`.
