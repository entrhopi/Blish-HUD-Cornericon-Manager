# Blish-HUD-Cornericon-Manager

A Blish HUD module that adds corner icon sorting and decluttering, replicating [Blish-HUD PR #1077](https://github.com/blish-hud/Blish-HUD/pull/1077) from the core as a module, plus corner icon bar positioning adapted from [Arki83/CustomIconLocations](https://github.com/Arki83/CustomIconLocations).

## Features

- **Corner Icons tab** in the Blish HUD window (next to the Settings tab) listing every currently loaded corner icon.
- **Two-column layout**: the left column holds the icon list, declutter checkboxes, reorder arrows, the declutter keybind and reset button (with the keybind just above the reset button); the right column holds the bar positioning controls.
- **Reorder icons** with the up/down arrows on each row. The order is saved and restored when icons load again.
- **Declutter (hide) icons** by unchecking them; checked icons are shown. Decluttered icons stay loaded (their modules keep working), but they are hidden from the corner icon bar and no longer take up a slot in it. Check the icon to show it again.
- **Position the bar** anywhere on the game window with X/Y sliders and typed pixel values, within the limits shown for the current game resolution, UI scale and active icons. A control-pad style pad below the sliders moves the bar between grid lines one native slot apart (30 px at Normal UI size, scaling with the UI), anchored to the top-left origin on both axes. The pressed axis snaps to the next grid line in that direction and the other axis stays unchanged. Until moved, the bar follows Blish HUD's own placement, rounded to the native slot boundary after the native icon bar (for example, 330 px at Normal UI size). The position is saved, and **Reset Position** returns the bar to its default placement. A **Enable better native icon matching** checkbox (enabled by default, shown on Blish HUD versions without native icon layout) switches between the native GW2 slot metrics (`27 px` icon art + `3 px` gap inside each `30 px` slot at Normal UI size, centered in the slot; rendered as 30 Blish UI px) and Blish HUD's fixed 30 UI px icon layout; on builds that already include native icon layout the checkbox is hidden and the native metrics are always used.
- **Choose the icon direction** from the **Direction** dropdown in the Positioning panel: **Left to right** (default), **Right to left**, **Top to bottom**, or **Bottom to top**. The Blish HUD icon stays at the anchor position and the other icons extend from it in the selected direction; the X/Y limits and measured bar size update for horizontal or vertical layouts accordingly, and the choice is saved.
- **Toggle keybind** (`Toggle Corner Icon Declutter` just above the reset button in the Corner Icons tab, unbound by default) temporarily shows or hides all icons flagged as decluttered.
- **Open Corner Icons Tab** button on the module settings page that switches to the Corner Icons tab in the Blish HUD window.
- **Exempt icon**: the Blish HUD icon is always first in the bar and can not be moved or decluttered.
- **Reset button** restores the default icon order (each icon's own priority) and clears all declutter flags.
- Localized for English, German, French, and Spanish, following Blish HUD's configured language.

Ordering, declutter flags, direction and position are stored in the module settings and are reapplied as icons are registered, including icons created later by other modules.

## How it works

Blish HUD's module API does not expose corner icon ordering or decluttering (those are the core changes in PR #1077). This module replicates the behavior without modifying the core:

- It reads Blish HUD's loaded corner icon registry and listens for icons being added or disposed.
- It applies the effective order through each icon's `Priority` (using the same high, spaced priority range as the PR) and hides decluttered icons via `Visible`, while keeping them behind all visible icons so there are no gaps in the bar.
- Each icon's original priority is remembered and restored when an override is removed, when the module is disabled/unloaded, or when the settings are reset.
- The Blish HUD icon is identified via `OverlayService.BlishMenuIcon` and is never modified.
- Bar positioning uses the X/Y slider and measured-limits approach from CustomIconLocations, with the Blish HUD icon as the anchor. Each frame it lays out the remaining visible icons in the current order and selected direction, converted from game-window pixels using Blish HUD's UI scale. Until a position is set (or after **Reset Position**), the bar follows Blish HUD's own placement. Disabling the module restores Blish HUD's layout.
- Decluttered icons that are currently hidden are excluded from the bar measurements and leave no gap when the bar is positioned.
- If the Nexus Shim module is enabled, the Positioning panel shows a hint that this module overrides its corner icon positioning settings.

## Credits

- Positioning logic adapted from [Arki83/CustomIconLocations](https://github.com/Arki83/CustomIconLocations) by Arki83 (MIT licensed). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- Corner icon sorting and decluttering behavior replicated from [Blish-HUD PR #1077](https://github.com/blish-hud/Blish-HUD/pull/1077) by entrhopi.

## Usage

1. Build or install `CornerIconManager.bhm` into Blish HUD.
2. Enable **Cornericon Manager** in the module list.
3. Open the **Corner Icons** tab in the Blish HUD window (or use **Open Corner Icons Tab** on the module settings page) to assign the **Toggle Corner Icon Declutter** keybind, reorder and declutter icons on the left, and position the bar on the right.
4. Optionally assign a keybind to **Toggle Corner Icon Declutter** just above the **Reset Corner Icon Settings** button.

## Building

Open `CornerIconManager/CornerIconManager.sln` in Visual Studio, or build with MSBuild:

```
msbuild CornerIconManager/CornerIconManager.sln /p:Configuration=Release /p:Platform=x64
```

NuGet packages are restored from `CornerIconManager/packages.config` into `CornerIconManager/packages/`. The build produces `CornerIconManager/bin/x64/Release/CornerIconManager.bhm`.

## Requirements

- Blish HUD 1.3.2 or newer.
