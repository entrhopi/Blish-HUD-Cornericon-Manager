# Blish-HUD-Cornericon-Manager

A Blish HUD module that adds corner icon sorting and decluttering, replicating [Blish-HUD PR #1077](https://github.com/blish-hud/Blish-HUD/pull/1077) from the core as a module.

## Features

- **Corner Icons tab** in the Blish HUD window (next to the Settings tab) listing every currently loaded corner icon.
- **Reorder icons** with the up/down arrows on each row. The order is saved and restored when icons load again.
- **Declutter (hide) icons** by checking them. Decluttered icons stay loaded (their modules keep working), but they are hidden from the corner icon bar and no longer take up a slot in it. Uncheck the icon to show it again.
- **Toggle keybind** (`Toggle Corner Icon Declutter` in the module settings, unbound by default) temporarily shows or hides all icons flagged as decluttered.
- **Exempt icon**: the Blish HUD icon is always first in the bar and can not be moved or decluttered.
- **Reset button** restores the default icon order (each icon's own priority) and clears all declutter flags.
- Localized for English, German, French, and Spanish, following Blish HUD's configured language.

Ordering and declutter flags are stored by corner icon name in the module settings and are reapplied as icons are registered, including icons created later by other modules.

## How it works

Blish HUD's module API does not expose corner icon ordering or decluttering (those are the core changes in PR #1077). This module replicates the behavior without modifying the core:

- It reads Blish HUD's loaded corner icon registry and listens for icons being added or disposed.
- It applies the effective order through each icon's `Priority` (using the same high, spaced priority range as the PR) and hides decluttered icons via `Visible`, while keeping them behind all visible icons so there are no gaps in the bar.
- Each icon's original priority is remembered and restored when an override is removed, when the module is disabled/unloaded, or when the settings are reset.
- The Blish HUD icon is identified via `OverlayService.BlishMenuIcon` and is never modified.

## Usage

1. Build or install `CornerIconManager.bhm` into Blish HUD.
2. Enable **Cornericon Manager** in the module list.
3. Open the **Corner Icons** tab in the Blish HUD window to reorder and declutter icons.
4. Optionally assign a keybind to **Toggle Corner Icon Declutter** in the module settings.

## Building

Open `CornerIconManager/CornerIconManager.sln` in Visual Studio, or build with MSBuild:

```
msbuild CornerIconManager/CornerIconManager.sln /p:Configuration=Release /p:Platform=x64
```

NuGet packages are restored from `CornerIconManager/packages.config` into `CornerIconManager/packages/`. The build produces `CornerIconManager/bin/x64/Release/CornerIconManager.bhm`.

## Requirements

- Blish HUD 1.3.2 or newer.
