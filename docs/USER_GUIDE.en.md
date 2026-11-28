# FPS Training Tool User Guide

[Back to README](../README.en.md) · [简体中文](USER_GUIDE.zh-CN.md)

Applies to version `0.4.5` and Unity `2022.3.62f3`. This guide covers player operations, configuration, and limitations when running from source. Public candidate `b3bbd95` completed local automated Linux revalidation on 2026-11-25 under Xvfb with llvmpipe; no prebuilt download is included. This does not establish physical-hardware, controller, browser, or other-platform validation. See the README for the results and [current-build screenshots](../README.en.md#current-delivery-status).

## 1. Startup and first-run setup

1. Open the project through Unity Hub and wait for official package restore and the initial import. The first restore requires network access.
2. Open `Assets/FPS_Training/Boot/BootstrapScene.unity` and select Play.
3. On first launch, choose a target game and enter its in-game sensitivity and your mouse DPI. These values can be changed later in Settings.
4. No account is needed for training, scores, or settings. Data stays in the local Unity `Application.persistentDataPath` and is not uploaded by the training tool.

For a prebuilt package, launch the executable for your platform. This public delivery does not include one; see [Build in the README](../README.en.md#build).

## 2. Main menu and training flow

The main menu provides training, training plans, statistics, loadout, settings, about, and exit.

A typical session is:

1. Select a scenario by category in the training library and review its description, personal best, and compatible maps.
2. Choose the loadout and tactical items for this run. Loadouts are saved per scenario.
3. Enter after the countdown and finish by objective, timer, or the applicable survival rule.
4. Review the result screen and return to the library or main menu.
5. Use Statistics for history, trends, the six-axis radar, diagnostics, and CSV/JSON export.

Back actions use the UI navigation stack. Cancelling the countdown returns to the training library. The map selector affects only the next run and does not rewrite the scenario library.

## 3. Default keyboard and mouse controls

Many bindings can be changed in Settings. Defaults include:

| Action | Default input |
| --- | --- |
| Move | `W` `A` `S` `D` or arrow keys |
| Look / fire | Mouse movement / left mouse button |
| Aim | Right mouse button; cycles selected magnifications and returns to hip fire |
| Reload | `R` |
| Primary 1 / primary 2 / pistol / knife | `1` / `2` / `3` / `4` |
| Previous weapon | `Q` |
| Jump / sprint | `Space` / hold `LeftShift` while moving forward |
| Crouch / prone | `Z` / `C` |
| Slide | Press crouch while moving |
| Pause / resume | `Esc` or the pause-menu button |
| Pick up supplies | Approach and press `E` |
| Grenade / smoke / health pack / ammo box | `G` / `H` / `V` / `T` |
| Fixed shortcuts for the four item slots | `Ctrl+1` / `Ctrl+2` / `Ctrl+3` / `Ctrl+4` |
| Collapse or expand the inventory bar | `B` |
| Toggle fullscreen | `Alt+Enter` |

Semi-automatic weapons fire per click, automatic weapons can be held, and the assault rifle uses three-round bursts. Firing or switching during a reload interrupts it without replenishing ammunition. With no reserve ammunition, switch weapons or use the knife.

Developer diagnostics: `F7` diagnostics bar, `F8` log toggle, `F9` TRACE density, `F10` log separator, and `F11` state snapshot.

## 4. Controllers

Settings offers keyboard/mouse, controller, or automatic input. Automatic mode selects the most recently active device instead of combining both input streams. Xbox and PlayStation presets are provided, with separate stick dead zones, Y-axis behavior, and controller sensitivity.

The main Xbox mapping is: left stick move, right stick look, RT fire, LT aim, A jump, B crouch, X melee/slide, Y prone, RB reload, LB previous weapon, D-pad weapon selection, Start pause, and L3 sprint. While LB is held, D-pad up/down/left selects grenade/smoke/health.

**Menus still require a keyboard and mouse.** Controller support does not mean that any particular controller or platform has passed on-device validation.

## 5. Tactical encounters and supplies

Tactical encounter entries are in the library's comprehensive category. Enemy AI can use cover, throw items, collect supplies, and flank. Watch the HUD warning for incoming enemy grenades.

- Throws target a finite distance ahead of the crosshair. Grenades and smoke have cooldowns; smoke forms after the canister lands and settles.
- A red base with a white cross is a health pack, green is a grenade, blue is smoke, and orange is an ammo box. Approach and press `E` to collect.
- Picking up an item only stores it. Use health with `V` and ammo with `T`.
- Using a health pack at full health does not consume it. An ammo box adds a limited amount of reserve ammunition to the current non-melee weapon, up to its cap.
- Character and weapon skins change appearance only. Hit regions and body-part rules remain unchanged, so skins do not change training difficulty.

## 6. Settings, saves, and logs

- Select Apply after changing sliders or options; leaving without applying follows the screen's snapshot behavior.
- Target color, size, and similar spawn settings generally affect newly spawned targets in the next session rather than existing targets.
- Settings, scores, and other JSON saves live under `Application.persistentDataPath`. Migration and malformed-save handling are provided, but manually edited saves and every future version are not guaranteed to remain compatible. Back up before upgrading.
- A save from a newer version triggers a warning and a tolerant load attempt; this is not full backward compatibility.
- Developer logs are written to the same directory. WebGL uses the browser's IndexedDB virtual filesystem, so logs cannot be collected as desktop files.

### Linux file dialogs

Import/export dialogs try `zenity` first and `kdialog` second. If neither is installed, callers use their fixed-path fallback. Neither program is required for core training, but install one through your distribution if you want graphical file selection.

## 7. Custom maps, content packs, and languages

### Maps

In Editor and desktop builds, copy the configuration template to `StreamingAssets/config/maps.json`, edit it, and restart. **A valid external file takes over the entire map library**; it does not merely append one map. Missing, malformed, or incompatible files fall back to built-in maps. Back up before editing and retain every map entry you need.

`scenarios.json`, `gameprofiles.json`, and `plans.json` also support external configuration. WebGL/Android preload them through asynchronous reads during startup.

### Mods and skins

Place player packages in:

```text
<Application.persistentDataPath>/Mods/<package-directory>/
```

The base pack loads first, then player packs in dependency-topological order. Later registrations override matching IDs and the override chain is recorded. Package IDs must be unique. Packages with missing dependencies, dependency cycles, malformed JSON, or invalid manifests are skipped while other packages and built-in fallbacks continue. Updates should not overwrite this directory, but keeping your own backup is still recommended.

### Language packs

Fourteen interface languages are built in. Export the current language pack from Settings and place its JSON in:

```text
<Application.persistentDataPath>/Lang/
```

The filename becomes the language code, and player translations replace built-in values for matching text keys. Reimport or restart, then check that the language appears in the selector.

## 8. WebGL and platform limitations

- WebGL must be served over HTTP(S), not opened through `file://`. Browsers require a user click on the canvas before pointer lock and audio; `Esc` releases pointer lock.
- This public delivery includes no WebGL package and claims no browser compatibility validation.
- Build entry points for Windows, macOS, and WebGL do not prove that those platforms passed. macOS output is unsigned and unnotarized; Windows output is not promised to use IL2CPP by default.
- Controllers, window managers, resolutions, and browsers each require separate testing.

## 9. Troubleshooting

**The mouse cannot look around or the crosshair is missing:** focus the player window/Game View, then click the canvas or use `Esc`/Resume. Losing focus on Linux releases the cursor and pauses; returning focus requires an explicit resume.

**The first menu click does nothing:** some Linux window managers consume the first click to focus the window. Focus it, then click again.

**A slider reverted after leaving Settings:** confirm that Apply was selected and that Reset Defaults was not used afterward.

**Audio starts only after a click:** this is the browser autoplay policy. Desktop procedural audio is also controlled by the master-volume setting.

**Unity reports that the project is already open:** close the Editor holding the same project before retrying. Do not forcibly remove lock files while that Editor is running.

## 10. Privacy and licensing

Training runs locally with no account and no upload. Unity package restore, module downloads, and any web service you deploy can generate separate network activity.

The project source and original project assets use [GPL-3.0-only](../LICENSE). Distributing a modified version requires corresponding source and build instructions under the same license. Fonts use SIL OFL-1.1; see [NOTICE](../NOTICE). Unity components remain under their own licenses.
