# Neko Mixer

A compact, themeable per-app volume mixer for Windows (Avalonia + NAudio).

## Run

```
dotnet run --project src/NekoMixer
```

Or open `NekoMixer.slnx` in Visual Studio and press F5.

## Standalone build

In Visual Studio: right-click the **NekoMixer** project → **Publish…**, choose the **win-x64** profile, click **Publish**. Or from a terminal:

```
dotnet publish src/NekoMixer -p:PublishProfile=win-x64
```

Either one produces `src/NekoMixer/bin/publish/win-x64/NekoMixer.exe` (~48 MB): one file with the .NET runtime and the built-in themes inside. Put it anywhere and run it; nothing needs to be installed. Settings and your own themes live in `%APPDATA%\NekoMixer`, so every copy shares them.

Only one copy runs at a time: launching it again just shows the existing window (even if it's hidden). A Debug build started while a different copy is running takes over instead, so F5 always runs your latest build.

To launch it at sign-in, put the folder where it'll stay, run that copy, and tick **Start with Windows** in the right-click menu. Windows starts whichever copy you ticked it from.

## Using it

- **Drag** anywhere to move, drag any **edge or corner** to resize. Window tools like PowerToys FancyZones can move and resize it too.
- **Click an app's icon** to mute it. **Scroll** over a bar to nudge it by 2%.
- **Click an app's name or tile** to choose which output and input device that app uses (the same per-app setting as Windows Settings > Sound > Volume mixer).
- **Right-click** for columns (Auto/1–4), theme, always-on-top, lock position, **Position & size…** (type exact pixel coordinates), and **Edit keybinds…** (global Show / Hide / Toggle shortcuts).
- Settings live in `%APPDATA%\NekoMixer\settings.json`. Edit the file while the app is closed, because the app saves over it.

## Theming

Themes are `.axaml` files. **Saving a theme file re-applies it immediately**, like CSS live reload. A broken theme shows an error and keeps the previous look.

The app finds themes by name in three places (first match wins):

1. `%APPDATA%\NekoMixer\Themes\`: your own themes and customized copies (right-click > Theme > Open themes folder).
2. A `Themes` folder next to the exe, if there is one (handy for portable setups).
3. The built-in themes from `src/NekoMixer/Themes/`, compiled into the exe. Debug builds read that folder directly, so editing them reloads live.

To change a built-in theme, pick it and choose **Theme > Customize current theme**. That copies it into your folder under the same name, so your copy takes over (shown as "(custom)"); delete the copy to get the original back.

`Defaults.axaml` holds the base look (compiled in). A theme only needs to override what it changes.

### Theme reference

| CSS | Avalonia selector |
|---|---|
| `.channel` | `Border.channel` (type + class) |
| `.channel:hover` | `Border.channel:pointerover` |
| `.channel.muted .name` | `Border.channel.muted TextBlock.name` |
| `.a > .b` | `Border.a > TextBlock.b` |
| inside a component | `c\|VolumeBar /template/ Border#PART_Fill` |

Properties are set with `<Setter Property="..." Value="..."/>`. Colors are `#RRGGBB` or `#AARRGGBB` (alpha first, unlike CSS). A rule that sets a property should target one element type (no `A, B` lists when the types differ).

| Element | Selector |
|---|---|
| Window background | `Border.root` (`.compact` in compact view) |
| Tile | `Border.channel` with `.master` `.muted` `.inactive` `.pinned` `.routable`, and `.large` or `.compact` |
| Icon / mute button | `Button.mute` |
| Text | `TextBlock.name` `.percent` `.glyph` `.mute-badge` |
| Volume bar | `c\|VolumeBar`, parts `PART_Track` `PART_Fill` `PART_Peak` `PART_Thumb`, `:dragging` |
| Star on large tiles | `Button.tile-pin` (`.pinned`) |
| Details popup | `FlyoutPresenter.routing`, `TextBlock.routing-title` `-subtitle` `-label` `-note`, `Button.pin` |
| Dialogs | `:is(Window).dialog` |
| Device dropdowns | `ComboBox`, `ComboBoxItem`, list: `ComboBox /template/ Border#PopupBorder` |
| Message toast | `Border.status` (`.error`) |

Colors are resources: `WindowBackgroundBrush`, `ChannelBackgroundBrush`, `ChannelHoverBrush`, `TextBrush`, `SubtleTextBrush`, `AccentBrush`, `AccentTextBrush`, `VolumeTrackBrush`, `VolumeFillBrush`, `VolumePeakBrush`, `VolumeThumbBrush`, `MutedFillBrush`, `MuteBadgeBrush`, `DialogBackgroundBrush`, `StatusBackgroundBrush`, `StatusErrorBrush`, `ErrorTextBrush`. `BaseVariant` (`Dark`/`Light`) sets the look of anything not themed, like dialog title bars.

Built-in controls (dropdowns, right-click menu, tooltips, dialog buttons and number boxes) follow those colors automatically (`FluentBridge.cs`). Optional keys for finer control, falling back to the general colors when left out: `DropdownBackgroundBrush` `DropdownHoverBrush` `DropdownBorderBrush` `DropdownListBackgroundBrush` `DropdownSelectedBrush` `DropdownSelectedTextBrush` `MenuBackgroundBrush` `MenuBorderBrush` `MenuHoverBrush` `MenuHoverTextBrush` `TooltipBackgroundBrush` `InputBackgroundBrush` `ControlBackgroundBrush` `ControlHoverBrush` `ControlPressedBrush` `ControlBorderBrush` `AccentHoverBrush`. To change the corner rounding of all built-in controls, override Fluent's `ControlCornerRadius` and `OverlayCornerRadius`.

## Layout

```
src/NekoMixer/
  Audio/          Core Audio access: device master, per-app sessions across all outputs, names/icons,
                  AudioPolicy: per-app device routing (undocumented Windows API, same one EarTrumpet uses)
  Controls/       VolumeBar: slider with built-in level meter
  ViewModels/     MainViewModel (polling, session list), ChannelViewModel (one tile), RoutingViewModel
  Views/          Device popup, Position & size dialog, Keybinds window
  Themes/         Live-loaded theme files
  Defaults.axaml  Base styles
  MainWindow.*    Borderless-but-resizable window, click vs. drag, context menu, hotkeys
  HotkeyManager   Global shortcuts (RegisterHotKey)
```
