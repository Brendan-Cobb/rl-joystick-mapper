<p align="center"><img src="src/RlRemapper/Assets/logo.png" width="128" alt="RL Remapper logo"></p>

# RL Remapper (Windows x64)

Controller remapper with angle-preserving radial mapping, left-stick cardinal snapping, independent center and axial deadzones, optional Square Stick output, and configurable button/axis mappings. It reads a physical controller through SDL2 and sends a virtual Xbox 360 controller through ViGEm. HidHide keeps the physical controller out of games while letting the remapper read it.

## Download and install

Download [RLRemapper-Setup.exe from the latest release](https://github.com/Brendan-Cobb/rl-joystick-mapper/releases/latest/download/RLRemapper-Setup.exe). This repository contains source and build/test code; the release contains the built installer.

The latest release also includes a source ZIP and a standalone interactive visualizer. Existing profiles keep Angular behavior until you select a different mapping mode.

## What's new in 0.2.0

**Stick correction**
- **Circularity: Native | Perfect circle** (Native by default). Native uses the controller's own outline; most sticks reach a bit further in the diagonals. Perfect circle centers the stick and makes it perfectly round from your calibration, then optionally corrects the **Angle** of a turned grip (the calibrated outline is gently smoothed so rotating doesn't wobble): center → make round → rotate → mode, so deadzones and snapping stay lined up and full tilt stays even in every direction.
- **Calibrate left stick**: measures your stick's center and outline in two steps, with a live picture whose edge ring turns from red to green as you circle.

**New tuning**
- **Outer deadzone** on the Simple page (the max zone of the current mode).
- **Diagonal snap**: directions near 45° become exactly 45°. Works before Square output, so full tilt lands exactly in the corner.
- **Sensitivity** (100–150%, off by default): scales the stick equally in every direction, then caps each axis at full. A square without stretching: at 141% a full diagonal reaches the corner, and straight directions are full at about 71% of the push. Works with or without Square output.
- **Square strength**: from circle (0%) through rounded square to full square (100%, the original behavior).
- **Linked X/Y snap width**: a small link icon makes both move together (on by default).
- **Trigger deadzones**: start deadzone and full-press point for each trigger.
- **Turbo**: tick any button or trigger to tap it repeatedly while held, at 30–500 ms per tap. Off by default.

**App**
- New dark interface with **Simple**, **Advanced** and **App** pages. Simple holds the main settings with −/+ buttons and hover help; Advanced is split into sections and shows only the current mode's settings.
- **Live stick picture**: your raw thumb (gray), what the game receives (blue), a trail of every input, and the deadzone, snap and outer zones. Zones can be lined up with your thumb (default) or the game when Perfect circle is on, and the outline turns square when Square output is on. A faint dotted line shows where the game already sees full tilt, worked out from your real stick, calibration, mode, square output and sensitivity; it lines up with Game or Thumb like the other zones.
- **Saved setups**: save, switch and delete named stick setups from the top bar.
- **Remap buttons** redesigned: guided setup with a checklist and progress bar, plus a manual page with turbo per button.
- **App page** (all off by default): start remapping when the app opens, start with Windows, minimize to tray, Low CPU mode.
- **View controller inputs** shows both sticks, triggers, D-pad, numbered buttons and every axis as a picture.
- New logo, dark title bars and dialogs, and **Reset stick settings to defaults** under Troubleshooting.

**Performance**
- The virtual controller is only updated when the input actually changes (plus a refresh twice a second), saving up to ~1000 driver calls a second while the stick is still.
- Optional **Low CPU mode** uses a high-resolution timer instead of a busy wait (about a third of a core instead of a full core, with occasional late inputs, so it's off by default).
- The live picture draws in under 3 ms per frame, even with a full trail.

**New fresh-install defaults**: Axial, 5% deadzone, 15% X/Y snap width, 95% outer deadzone, 0.05 center blend, Square output on at 100%. Existing settings files are kept as they are.

Run setup as administrator. It includes the self-contained .NET runtime, SDL2, ViGEmClient, signed ViGEmBus and HidHide installers, and Microsoft's x64 Visual C++ runtime. Missing or incomplete dependencies are installed or repaired. The project installer is unsigned; embedded vendor packages are hash-checked and signature-verified.

Setup uses native 64-bit PowerShell and kernel-driver detection. It checks startup configuration and required files, locates HidHide's CLI and allowlists the installed remapper. Logs are saved under `%ProgramData%\RL Remapper` (`setup-drivers.log` and per-dependency installer logs). If Windows needs a restart before configuration finishes, restart and rerun setup. Setup does not hide devices until you select/start a controller in the app.

## Remap controls

1. Connect the physical controller. With multiple eligible gamepads, use **Change…**; otherwise selection is automatic on **Start remapping**.
2. Stop remapping and open **Remap buttons → Guided setup → Start guided setup**.
3. Follow **Press A / Cross**, **Press B / Circle**, **Press X / Square**, **Press Y / Triangle**, then the remaining prompts. Release each button before the next prompt. Use **Skip this control** for unavailable controls. Physical inputs are identified and assigned automatically.
4. Continue guided setup to identify the horizontal and vertical movement of each stick, then both triggers. Return sticks to center and release triggers between prompts. **Manual setup and turbo** provides manual button outputs, disabling individual buttons, a Turbo tick box per button and trigger, the turbo speed, and axis selection with individual Detect buttons. D-pad hats are forwarded automatically and recognized in guided setup.
5. **Save mappings** keeps edits; **Cancel** discards them, including a pending **Reset mappings**. Press **Start remapping** when finished. Assign game actions such as Jump and Boost in Rocket League's controls menu.

The top bar shows the controller, a single Start/Stop remapping button, Remap buttons, the Troubleshooting menu and Saved setups. Controller selection opens automatically when needed. The Troubleshooting menu contains Fix Player 2 assignment, Calibrate left stick, View controller inputs, Restore controller visibility, and Reset stick settings to defaults. Running status stays separate from settings confirmations. The Simple and App pages apply changes instantly; on the Advanced page, Apply changes is enabled after an edit.

Snap/deadzone and polling settings remain in the settings grid; **Apply changes** publishes those settings to the running loop. Settings live in `%LOCALAPPDATA%\RlRemapper\settings.json`. Polling supports 50–1000 Hz without reading config from disk per frame. Turbo is available per button and trigger (see Remap buttons).

## Stick mapping

Pick **Axial**, **Radial** or **Angular** on the Simple page (or **Advanced → Stick → Profile**, then **Apply changes**). Fresh installations without saved settings start in **Axial** with the preset below. Existing saved profiles are preserved, including **Angular** for older settings files without a mode. Mode-specific settings stay saved when switching modes.

| Mode | Mapping behavior | Controls |
| --- | --- | --- |
| **Radial** | Preserves the input angle and rescales magnitude outside the circular inner deadzone. No cardinal snapping. | Inner deadzone, Radial anti-deadzone / max zone / max output, and optional Square Stick / roundness. |
| **Angular** | Original circular cutoff, cardinal angular snapping, stretching of the remaining angles, and optional square conversion. | Inner deadzone, Outer ring threshold, Snap angle, Max zone, and Square output. |
| **Axial** | Independent circular cutoff and X/Y cardinal strips, with diagonal recovery in the center transition. | Inner deadzone, Axial section, and optional Square Stick / roundness. |

These transformations apply to the **left stick**. The right stick retains its existing circular cutoff using the same **Inner deadzone** value. Input and output controls use fractions of full travel (`0.10` means 10%), except **Square roundness** and the legacy angle in degrees. The output response is linear; no selectable response curves are included.

### Radial

Select **Radial** for faithful input direction, including near the cardinal axes. Output is zero through **Inner deadzone**. Beyond it, output magnitude rises linearly from **Radial anti-deadzone** (default `0`) to **Radial max output** (default `1`), reaching that level at **Radial max zone** (default `1`). Larger input radii stay at that magnitude. Both components receive the same scale factor, so direction is preserved.

**Square Stick** and **Square roundness** are shared with Axial. Turn Square Stick off for circular output. When enabled, expansion still preserves the angle in Radial mode, but changes magnitude according to direction; final radius can exceed Radial max output. Radial uses its own magnitude controls, rather than the DS4-style per-axis cap-before-anti ordering used by Axial. It is not a byte-exact reproduction of DS4Windows' Radial mode.

**Inner deadzone < Radial max zone ≤ 1** and **0 ≤ Radial anti-deadzone ≤ Radial max output ≤ 1** are required. A nonzero anti-deadzone introduces an onset step; a max output of zero disables left-stick output. Axial strips, center blend, and legacy snapping controls do not affect this mode.

### Angular

The original mode keeps its existing behavior. **Inner deadzone** is a hard circular cutoff without magnitude rescaling. **Outer ring threshold** sets the input radius where angular snapping begins, and **Snap angle** sets the tolerance around all four cardinals. Angles between those bands are stretched to fill the quadrant. **Max zone** sets the input radius that reaches full output; lower values reach it sooner. It must be above Inner deadzone and at most 1. Scaling happens after angular snapping, so the deadzone and outer-ring threshold still use physical input travel. **Square output** switches between square and circular output while retaining angular snapping. These Angular controls are independent of Radial/Axial Square Stick. Defaults of Max zone = 1 and Square output = True preserve the original behavior, including its existing corner saturation.

### Axial

| Control | Fresh-install default | Effect in Axial |
| --- | --- | --- |
| Inner deadzone | `0.05` | Circular region with zero output, independent of the two axial strip widths. |
| X snap width (north/south) | `0.15` | Suppresses X in a vertical strip near north/south outside the center transition. |
| Y snap width (east/west) | `0.15` | Suppresses Y in a horizontal strip near east/west outside the center transition. |
| Center blend width | `0.05` | Size of the small transition around the overlapping strips and inner circle. Larger values restore center response over a larger area. |
| X / Y anti-deadzone | `0` | Separate minimum active output on each axis, useful when the receiving game has a deadzone. |
| X / Y max zone | `0.95` | Input travel where that axis reaches full scaled output. Lower values reach it sooner. |
| X / Y max output | `1` | Caps each scaled axis before anti-deadzone and squaring; it is not a final output ceiling. |
| Square Stick | `True` | Enables DS4-style circle-to-square expansion after the axis response. |
| Square roundness | `0` | `0` applies full squaring throughout travel; higher values retain a rounder center. Range: `0–1000`. |

The center transition recovers diagonal output that ordinary axial deadzones would suppress. Its outer boundary is the union of a rectangle with half-widths **X snap width + Center blend width** and **Y snap width + Center blend width**, and a circle with radius **Inner deadzone + Center blend width**. Within that boundary, a smooth direction blend connects the input direction near the inner circle to the ordinary axial direction at the boundary, while the pre-response magnitude rises linearly along each input ray. This changes a small surrounding region as well as the exact strip overlap so the recovered output can join the exterior mapping continuously.

Outside this transition, each axis uses the unchanged normalized DS4-style formula: subtract its snap width, divide by **max zone − snap width**, and clamp to `0–1`. Processing then applies the DS4-style max-output cap (including its `/ 0.99` adjustment), anti-deadzone, optional Square Stick, and final clamping. Calculations stay in floating point until virtual-controller encoding; this does not reproduce DS4Windows' intermediate byte rounding. A nonzero anti-deadzone introduces a minimum active output when leaving the inner circle. In the center transition, its floor fades for a component that must become zero at an exterior cardinal strip. Anti-deadzone and squaring can both raise a component above the chosen **max output** value.

**Center blend width** must be `0.000001–1`. Each **snap width + blend width** must be below its matching **max zone**, and **inner deadzone + blend width** must be below both max zones. Anti-deadzones and max outputs must be `0–1`. **Apply changes** explains which constraint fails if the settings leave no room for the center transition.

## Joystick visualizer

Open [`tools/visualizer/index.html`](tools/visualizer/index.html) to compare **Radial**, **Axial**, and **Angular** side by side. Each profile's configuration is directly below its plot, with X/Y subsections for Axial output. Drag on any plot or use the shared input controls, inspect deadzone/cardinal regions, zoom into the center, and compare angle/travel response curves. The visualizer's settings are independent and do not modify the app. No DS4Windows comparison is shown.

The app groups settings under the three profile names. Inner deadzone remains shared across profiles (and the right stick), and Square Stick/roundness remain shared by Radial and Axial, preserving existing settings behavior. Saved numeric mode IDs are unchanged.

The [visualizer guide](tools/visualizer/README.md) covers editing and model validation.

## Avoid duplicate inputs

The app selects only present gamepad interfaces and hides the selected HID gamepad plus its gamepad-only XInput (`XnaComposite`) parent when applicable. It excludes the outer USB composite container, which may contain keyboard/mouse functions. Restart browsers/games that opened the physical controller before hiding was applied.

**Troubleshooting → Restore controller visibility…** removes the selected controller's gamepad hide entries, including a matching current interface after reconnect. It preserves global cloak state and other tools' entries. Visibility is restored **only when you explicitly choose this action**. Stop, startup/runtime errors, closing the app, and game exit leave hiding unchanged. While stopped, the virtual controller stays connected with neutral inputs so Stop/Start preserves its player slot. Closing the app removes the virtual controller; the physical controller stays hidden. You can keep remapping enabled with Radial mode for other games, or stop and use Restore controller visibility to access the physical controller directly. Restoring visibility also removes the idle virtual controller. If restoration fails, the app reports it so you can retry. After a full app restart, Player 1 preparation may still be needed if another controller has claimed the first slot. Restore visibility before uninstalling; uninstalling does not remove shared drivers or hidden-device entries. Real Microsoft Xbox 360 pads with VID/PID `045e:028e` are excluded alongside virtual targets to avoid feedback loops.

## Rocket League Player 1 preparation

Hiding a physical controller does not necessarily free its XInput slot. If the virtual controller is assigned to Player 2:

1. Configure the connected physical controller with **Start remapping** once, then **Stop remapping**.
2. Close Rocket League and click **Troubleshooting → Fix Player 2 assignment**.
3. When the status says so, unplug the physical controller. RL Remapper continues by itself as soon as it's unplugged (it waits up to 60 seconds).
4. Reconnect the physical controller when asked, wait for **Running**, then launch Rocket League.

Preparation stops with an error if another device occupies the first slot. HID hiding is refreshed after reconnecting. This mode has been built and checked against the ViGEm API, but its full hardware/game workflow still needs validation.

## Build

Requires Windows 10+ x64, .NET 8 SDK and Inno Setup 6 or 7:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build/Build-Installer.ps1
```

Output: `installer/Output/RLRemapper-Setup.exe`. The build downloads pinned upstream dependencies, verifies SHA-256 hashes and vendor signatures, publishes a self-contained `win-x64` app and bundles dependency installers. Driver/runtime URLs, versions, hashes and publishers are in `installer/driver-packages.json`. SDL2 2.32.10 and the fixed ViGEmClient binary are also hash-pinned in the build script. ViGEmBus is archived.

Optional local tools are recognized at `build/tools/dotnet/dotnet.exe` and `build/tools/inno/ISCC.exe`. Generated binaries, build tools, native dependency caches and diagnostic/render artifacts are ignored by Git. SDL2 and ViGEmClient license notices in `third_party` are included in setup.

## Verification

```powershell
dotnet run --project tests/TransformChecks/TransformChecks.csproj
dotnet run --project tests/MainFormChecks/MainFormChecks.csproj -- <folder for screenshots>
powershell -NoProfile -ExecutionPolicy Bypass -File tests/InstallerChecks.ps1
```

`MappingEditorChecks` verifies guided prompts, release handling, mapping preservation, save/cancel/reset and renders the editor offscreen. Build first so `publish/SDL2.dll` exists:

```powershell
dotnet run --project tests/MappingEditorChecks/MappingEditorChecks.csproj -- "$PWD"
```

Optional read-only hardware diagnostics: `tests/Inspect-InstalledDrivers.ps1`, `tests/NativePowerShellChecks.ps1` (requires an installed ViGEmBus driver), and `tests/Inspect-XInput.ps1`. Run driver inspection through native 64-bit Windows PowerShell as administrator. Test/render output goes under ignored `artifacts` or `build/tools` directories.

Windows publish, installer compilation, dependency checks and editor checks passed. Live gamepad-only hiding reduced the affected PC's visible XInput controllers from two to one. Guided button capture and Player 1 preparation still require broader hardware testing. No application-loop telemetry or network activity is included. There is no automatic migration of the original Python prototype's INI.
