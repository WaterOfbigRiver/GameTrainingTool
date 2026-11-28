# FPS Training Tool

[简体中文](README.md) · [User guide](docs/USER_GUIDE.en.md) · [Changelog](CHANGELOG.md) · [License](LICENSE) · [Third-party notices](NOTICE)

A local Unity-based FPS aim and tactical training tool. The public edition includes the complete feature source, tests, scenes, configuration, content packs, and fonts, with no private backend dependency.

## Features

- Four training modes and multiple built-in scenarios, with scenario selection, loadouts, and training plans.
- Shooting, scoring, session history, statistics, diagnostics, pause, results, and settings.
- Tactical encounters, grenades, smoke, healing items, weapon/skin content packs, and player Mods.
- Map selection, custom maps, controller input, 14 interface languages, and player language packs.
- A lightweight in-house test framework and batch self-checks; NUnit is not required.

## Current delivery status

Version: `0.4.5`. Unity: **2022.3.62f3**.

No public remote has been configured, and this delivery includes no downloadable build. The table separates build entry points from delivered or validated artifacts.

| Platform | Build entry point | Status in this public delivery |
| --- | --- | --- |
| Linux x86_64 | `build_linux.sh` | Candidate `b3bbd95` revalidated locally on 2026-11-25; no downloadable artifact included |
| Windows x86_64 | `build_windows.sh`, `build_windows.bat` | Not included; no IL2CPP or on-device validation claimed |
| macOS | `build_macos.sh` | Not included; unsigned, unnotarized, and not device-tested |
| WebGL | `build_web.sh` | Not included; no browser validation claimed |

Local revalidation of candidate `b3bbd95`: Gate A passed **252/252** and Gate B passed **54/54**, with zero failures; Gate B field wiring, dependency injection, direct-fire invocation, and comprehensive self-checks passed. The Linux build and artifact checks passed. Under Xvfb with Mesa llvmpipe software rendering, the actual player completed first-run onboarding, main menu, About/version, scenario and loadout selection, countdown/fire, grenade and smoke, pause/resume, results, settings/language, return to menu, and normal exit (code `0`). The session was saved and the debug log reported `ERROR=0`. The only warning was initial virtual-window focus loss; input worked after focus was restored.

Current-build screenshots (1280×720, Xvfb + llvmpipe): [main menu](docs/images/main-menu.png) · [training HUD](docs/images/training.png) · [results](docs/images/results.png) · [About and version](docs/images/about.png).

An independent `git clone --no-local` clean clone reproduced Gate A/B and the Linux build successfully. The player walkthrough and screenshots come from the public working copy and have not yet been repeated in that final clean clone. These are local automated Linux results only; they do not establish physical hardware/GPU, controller, window-manager, or browser compatibility. Remote CI has not run; the presence of a workflow does not mean tests passed.

## Open from source

1. Install **2022.3.62f3** through Unity Hub and add this repository as a project.
2. The first restore of official Unity packages requires network access. Once dependencies are cached, development can be offline. See `Packages/manifest.json`; no private package registry is used.
3. Open `Assets/FPS_Training/Boot/BootstrapScene.unity` and enter Play mode.
4. Close any Unity Editor instance holding this project before running a command-line build, to avoid Library lock conflicts.

On Linux, native file dialogs use `zenity` first and fall back to `kdialog`. If neither is available, callers use their fixed-path fallback; core training does not depend on either program.

## Build

Shell scripts prefer `UNITY`, then probe `$HOME/Unity/Hub/Editor/2022.3.62f3/Editor/Unity`:

```bash
UNITY="$HOME/Unity/Hub/Editor/2022.3.62f3/Editor/Unity" bash build_linux.sh
```

Other entry points:

```bash
bash build_windows.sh   # Windows build entry on a Linux host; requires the relevant module
bash build_macos.sh     # Requires Mac Build Support; does not sign or notarize
bash build_web.sh       # Requires WebGL Build Support
```

On Windows, `build_windows.bat` can also be run from the project root. Set `UNITY` to override the default executable path. The script uses the project's current Scripting Backend.

Serve WebGL output over HTTP(S); opening it through `file://` is not supported:

```bash
python3 -m http.server 8080 --directory Build/WebGL
```

## Validation

Run these commands from the project root after closing any Editor instance holding the project:

```bash
# Gate A: in-house unit test framework
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Tests.TestHarness.Run -logFile -

# Gate B: framework smoke tests, dependency wiring, and full self-checks
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Boot.BatchTest.TestEntry -logFile -
```

Failures produce a non-zero exit code. Check that the logged pass count matches the current test total. `.github/workflows/public-validation.yml` adds static checks and an optional Unity job that is disabled by default and restricted to an explicitly enabled, protected self-hosted environment.

## Data and external configuration

- Settings and session history are stored locally under Unity's `Application.persistentDataPath`; the exact path depends on the OS.
- Player content packs live in `persistentDataPath/Mods/<package-directory>/`. The base pack loads first, Mods are dependency-ordered, and later registrations override matching IDs. Broken packs are isolated and built-in content remains the fallback.
- Player language packs live in `persistentDataPath/Lang/`.
- In Editor and desktop builds, a valid `StreamingAssets/config/maps.json` takes over the entire map library. Missing, malformed, or incompatible files fall back to built-in maps. Back up the file before editing it.
- `scenarios.json`, `gameprofiles.json`, and `plans.json` also support external configuration. WebGL/Android preload them asynchronously during startup.

See the [user guide](docs/USER_GUIDE.en.md) for operations and limitations.

## Privacy and limitations

The training tool requires no account and does not upload settings or session history. Unity's initial package restore and module downloads, plus any web server you deploy, can still generate their own network traffic or logs.

Save migration and tolerant loading are provided, but compatibility with every future version or manually edited save is not guaranteed. Controllers, each desktop platform, and browsers require separate validation; in-training controller support does not imply that every menu is fully usable without a keyboard and mouse.

## License

The project source and original project assets are licensed under **GPL-3.0-only**. If you distribute this project or a modified version, you must provide the corresponding source and build instructions under the same license. See [LICENSE](LICENSE).

Bundled fonts remain under **SIL OFL-1.1**, not the project GPL. Copyright, file mappings, and SHA-256 values are listed in [NOTICE](NOTICE). Unity Editor, modules, packages, and runtime components are not covered by the project GPL and remain subject to Unity's own terms.
