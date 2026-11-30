# FPS Training Tool

[简体中文](README.md) · [User guide](docs/USER_GUIDE.en.md) · [Changelog](CHANGELOG.md) · [License](LICENSE) · [Third-party notices](NOTICE)

A local Unity-based FPS aim and tactical training tool. The public edition includes the complete feature source, tests, scenes, configuration, content packs, and fonts, with no private backend dependency.

See [Project name](docs/PROJECT_NAME.md) for the repository name and the historical `261018` suffix.

## Features

- 25 built-in training scenarios and 8 modes, including `skirmish`, with scenario selection, loadouts, and training plans.
- Shooting, scoring, session history, statistics, diagnostics, pause, results, and settings.
- Tactical encounters, grenades, smoke, healing items, weapon/skin content packs, and player Mods.
- Map selection, custom maps, controller input, 14 interface languages (13 built-in language packs with 513 keys each), and player language packs.
- A lightweight in-house test framework and batch self-checks; NUnit is not required.
- Build-script contract tests for version injection, success/failure detection, stale-artifact rejection, and temporary-file restoration.

## Current delivery status

Version: `0.4.5`. Unity: **2022.3.62f3**. This delivery contains public source only and includes no downloadable build. Runtime source baseline `9073008` passed Gate A/B, the Linux build, and the WebGL2 build/browser revalidation in an independent `git clone --no-local` clean clone on 2026-11-30. The table separates build entry points from delivered or validated artifacts.

| Platform | Build entry point | Status in this public delivery |
| --- | --- | --- |
| Linux x86_64 | `build_linux.sh` | Runtime source `9073008` passed Gate A/B and the Linux build in an independent clean clone on 2026-11-30; no downloadable artifact included |
| Windows x86_64 | `build_windows.sh`, `build_windows.bat` | Not included; no IL2CPP or on-device validation claimed |
| macOS | `build_macos.sh` | Not included; unsigned, unnotarized, and not device-tested |
| WebGL | `build_web.sh` | Not included; runtime source `9073008` completed the WebGL2 build and Chrome/Firefox automated revalidation in an independent clean clone on 2026-11-30; boundaries below |

### Public clean-clone WebGL2 validation (2026-11-30)

Runtime source `9073008` passed Gate A **253/253**, Gate B **54/54**, and comprehensive self-checks with **0 failures** in an independent `git clone --no-local` clean clone. Linux and WebGL2 artifacts were `v0.4.5+9073008b6bbe`; archive versions, key files, `AppVersion.cs` restoration, `csc.rsp(.meta)` cleanup, and the post-build worktree check passed. The browser results below came from this clean-clone WebGL2 artifact and do not establish hardware-GPU, real-desktop, or all-browser acceptance.

The artifact fixes WebGL score export so a failed browser download no longer writes to the IndexedDB virtual filesystem and reports false success. Language-pack export uses a real Blob download, while import uses a hidden `file` input and `FileReader`, with no IndexedDB fallback. `Alt+Enter` is handled by `Assets/Plugins/FPS_Training_WebFullscreen.jslib`, which synchronously requests the canvas Fullscreen API on `keydown`.

Browser validation boundaries:

- Headless Chrome with SwiftShader passed V1 persistence, V2-V4 diagnostics and fullscreen, W1 pause/resume pointer-lock restoration and view input, W3 result statistics and real CSV/JSON downloads, and the forced-download failure path.
- Headless Firefox passed V3 WebGL2, the W1 pause/resume/view-input/results flow, and real W3 CSV/JSON downloads; V1/V2/V4 were not rerun in this clean clone. The first `Esc` may only exit fullscreen and require a second `Esc`; after resume, `document.pointerLockElement` may still be `null` even when Unity `cursor.lockState=Locked` and actual RAW/PIXEL view input works. Firefox W1 is therefore recorded only as "core flow passed; stable pointer-lock restoration did not pass."
- Dynamic matching-axis changes for Z5 portrait and ultrawide layouts reduced peripheral clipping, but per-View safe-area reflow is incomplete; no claim of zero clipping is made.

These headless-browser/SwiftShader results do not establish hardware-GPU, real-desktop, performance, audio, controller, or all-browser compatibility acceptance. Full browser acceptance remains incomplete.

### Historical public-candidate Linux revalidation (2026-11-29)

Candidate `045c106` was revalidated in an independent final `git clone --no-local` clean clone: Gate A passed **252/252** and Gate B passed **54/54**, with zero failures; Gate B field wiring, dependency injection, direct-fire invocation, and comprehensive self-checks passed. The Linux build produced `v0.4.5+045c1062be11` and passed artifact checks; `AppVersion.cs` was restored and no `csc.rsp` remained. Under Xvfb with Mesa llvmpipe software rendering, the actual player completed first-run onboarding, main menu, About/version, scenario and loadout selection, countdown/fire, grenade and smoke, pause/resume, results, settings/language, statistics, and CSV/JSON export. Two session records were saved in the isolated profile, the application quit with code `0`, and the debug log reported `ERROR=0`. Xvfb mouse automation showed stale coordinates on the post-training result screen, so statistics export and final normal exit were completed from the main menu after restarting the player; a window-manager close was not used as proof of normal exit.

Screenshots from candidate `045c106` on 2026-11-29 (1280×720, Xvfb + llvmpipe):

| Main menu | Training HUD and smoke |
| --- | --- |
| ![Main menu](docs/images/main-menu.png) | ![Training HUD and smoke](docs/images/training.png) |

| Results | About and version |
| --- | --- |
| ![Results](docs/images/results.png) | ![About and version](docs/images/about.png) |

The player walkthrough and screenshots were completed in the final clean clone. These are local automated Linux results only; they do not establish physical hardware/GPU, controller, window-manager, or browser compatibility. Remote CI has not run; the presence of a workflow does not mean tests passed.

## Open from source

1. Install **2022.3.62f3** through Unity Hub and add this repository as a project.
2. The first restore of official Unity packages requires network access. Once dependencies are cached, development can be offline. See `Packages/manifest.json`; no private package registry is used.
3. Open `Assets/FPS_Training/Boot/BootstrapScene.unity` and enter Play mode.
4. Close any Unity Editor instance holding this project before running a command-line build, to avoid Library lock conflicts.

On Linux, native file dialogs use `zenity` first and fall back to `kdialog`. If neither is available, callers use their fixed-path fallback; core training does not depend on either program.

## Build

Shell scripts prefer `UNITY`, then probe `$HOME/Unity/Hub/Editor/2022.3.62f3/Editor/Unity`. Formal builds must come from a Git clone: the scripts fail before version injection if HEAD does not provide a valid commit hash, rather than generating `GitHash=unknown`. Source ZIPs are suitable for reading, not as the basis of a formal release build.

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

The WebGL script clears old output before building and requires both the current Unity success marker and non-empty `index.html`, loader, WASM, and Data files before archiving. It restores `AppVersion.cs` and removes `Assets/csc.rsp(.meta)` on exit. Do not run WebGL and another build concurrently in the same workspace.

Serve WebGL output over HTTP(S); do not open the local HTML file directly. WebGL output contains Gzip-compressed `.gz` assets, so the server must return `Content-Encoding: gzip` for them with correct WASM/JavaScript MIME types. A plain static server, including an unmodified `python3 -m http.server`, does not provide those headers and is not a valid preview server.

## Validation

Run these commands from the project root after closing any Editor instance holding the project:

```bash
# Build-script contract tests (do not launch Unity)
bash tests/build_contract_test.sh

# Gate A: in-house unit test framework
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Tests.TestHarness.Run -logFile -

# Gate B: framework smoke tests, dependency wiring, and full self-checks
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Boot.BatchTest.TestEntry -logFile -
```

Failures produce a non-zero exit code. Check that the logged pass count matches the current test total. The build-script contract suite currently reports 12 PASS results and does not require a Unity license. `.github/workflows/public-validation.yml` adds static checks, shell syntax and contract tests, plus an optional Unity job that is disabled by default and restricted to an explicitly enabled, protected self-hosted environment.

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
