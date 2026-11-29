# Changelog

本文件记录公开源码版本及明确标注的验证状态。日期采用 ISO 格式，版本号遵循语义化版本。

## [Unreleased]

### Content and localization

- Current source baseline: 25 built-in scenarios across 8 modes, including `skirmish`.
- The interface supports 14 languages; the localization baseline is 13 built-in language packs with 513 keys each.

### WebGL

- Fix WebGL score export so a failed browser download returns failure instead of writing to the IndexedDB virtual filesystem and reporting false success.
- Export language packs through real Blob downloads and import them with a hidden `file` input plus `FileReader`; remove the IndexedDB fallback description and behavior.
- Handle `Alt+Enter` in `Assets/Plugins/FPS_Training_WebFullscreen.jslib` by synchronously requesting the canvas Fullscreen API during `keydown`.
- Dynamic matching-axis changes for Z5 portrait and ultrawide layouts reduce peripheral clipping, but per-View safe-area reflow remains incomplete; do not claim zero clipping.

### Build and validation

- Require a valid Git HEAD hash before version injection in all four Shell build scripts; non-Git source archives can no longer produce formal `GitHash=unknown` builds.
- Make the WebGL script reject stale output, require the current Unity success marker and non-empty HTML/loader/WASM/Data artifacts before archiving, and propagate version-file restoration failures while always removing `Assets/csc.rsp(.meta)`.
- Correct the preview documentation: Gzip WebGL assets require a server that returns `Content-Encoding: gzip`; an unmodified `python3 -m http.server` is not sufficient.
- Preserve `UnityEngine.SphereCollider` in `Assets/link.xml` after headless Chrome under SwiftShader exposed a stripped collider class and a follow-on null reference. The rebuilt WebGL player contains its radius ICalls and again shows the complete first-run onboarding under WebGL2.
- Add `tests/build_contract_test.sh` with twelve PASS scenarios covering success, failure, stale-output, missing-module, non-Git, restoration, language-pack download/import, synchronous fullscreen, and `SphereCollider` linker preservation; run it together with shell syntax checks in the public static workflow.

### Validation status

- The current `tests/build_contract_test.sh` reports 12 PASS results. These checks do not establish browser, Windows, macOS, controller, or remote CI acceptance.
- This update is delivered as public source; no downloadable build is included.
- Public runtime source `9073008` passed an independent `git clone --no-local` clean-clone revalidation on 2026-11-30: Gate A **253/253**, Gate B **54/54**, comprehensive self-checks with **0 failures**, and both Linux and WebGL2 builds. Artifacts were `v0.4.5+9073008b6bbe`; archive versions, key files, `AppVersion.cs` restoration, `csc.rsp(.meta)` cleanup, and the post-build worktree check passed.
- Headless Chrome with SwiftShader passed V1 persistence, V2-V4 diagnostics and fullscreen, W1 pause/resume pointer-lock restoration and view input, W3 result statistics and real CSV/JSON downloads, and the forced-download failure path.
- Headless Firefox passed V3 WebGL2, the W1 pause/resume/view-input/results flow, and real W3 CSV/JSON downloads; V1/V2/V4 were not rerun in this clean clone. The first `Esc` may only exit fullscreen and require a second `Esc`; after resume, `document.pointerLockElement` may still be `null` even when Unity `cursor.lockState=Locked` and actual RAW/PIXEL view input works. Firefox W1 is therefore recorded only as "core flow passed; stable pointer-lock restoration did not pass."
- These headless-browser/SwiftShader results do not establish hardware-GPU, real-desktop, performance, audio, controller, or all-browser compatibility acceptance. Full browser acceptance remains incomplete.

#### Historical public-candidate validation (2026-11-29)

- On 2026-11-29, public candidate `045c106` passed Gate A **252/252**, Gate B **54/54**, comprehensive self-checks, the Linux build, and the player walkthrough in an independent final `git clone --no-local` clean clone. The Linux artifact was `v0.4.5+045c1062be11`; two isolated session records were saved, CSV/JSON export worked, the application quit with code `0`, and the runtime log reported `ERROR=0`.
- The final clean-clone screenshots replace the earlier `b3bbd95` images. Post-training Xvfb mouse automation showed stale result-screen coordinates, so statistics export and final normal exit were completed from the main menu after restarting the player; a window-manager close was not counted as normal exit.
- A temporary invalid C# file exercised the real WebGL compile-failure path: the build returned non-zero, stale output was removed, and `AppVersion.cs` plus `Assets/csc.rsp(.meta)` were restored/cleaned.
- The real WebGL success build then produced `v0.4.5+045c1062be11` in the final clean clone. Unity confirmed success (198.1 MB, 406.7s); HTML, loader, WASM, Data, and archive `version.json` checks passed, and the tracked worktree was clean after restoring `AppVersion.cs` and removing `Assets/csc.rsp(.meta)`.

## [0.4.5] - 2026-11-23

### Added

- 完整公开 FPS 训练源码、Unity 工程设置、启动场景、运行配置、内容包、测试与字体许可。
- 多类训练场景与四种训练模式，支持场景选择、配装、训练计划、成绩记录和统计诊断。
- 战术对抗、手雷/烟雾/治疗道具、武器与皮肤内容包、地图选择及自定义地图。
- 手柄输入、14 种界面语言、玩家语言包，以及 Linux/Windows/macOS 原生文件选择支持。
- 自研轻量测试框架与两个批处理验收入口，不依赖 NUnit。
- Linux、Windows、macOS、WebGL 构建脚本；Unity 路径可由 `UNITY` 环境变量指定。
- 中文与 English README、用户指南和公开变更记录。
- GitHub Actions 静态验证工作流；Unity 验证任务默认关闭，只能在显式启用且受保护的 self-hosted 环境运行。

### Changed

- 构建脚本统一到 Unity `2022.3.62f3`，移除私人绝对路径，并在编辑器或 WebGL 模块缺失时明确失败。
- Windows 批处理脚本检查 Unity 退出码、编译错误和实际产物，不再无条件报告成功。
- 公开历史独立建立，不包含私有开发历史、内部评估文档、构建产物或本机日志。
- 清理工程设置中的非必要平台口令字段和源码中的内部文档引用。

### Licensing

- 项目公开源码采用 **GPL-3.0-only**，完整正文见 `LICENSE`。
- 第三方字体继续采用各自的 **SIL OFL-1.1**；版权、版本、文件映射与 SHA-256 见 `NOTICE` 和字体目录。
- Unity 编辑器、模块、包和运行时不受本项目 GPL 授权覆盖。

### Validation status

- 2026-11-25 对公开候选 `b3bbd95` 完成本地复验：门禁 A **252/252**、门禁 B **54/54**；Linux 构建和产物检查通过。
- 实际玩家在 Xvfb + Mesa llvmpipe 软件渲染下完成首次引导、菜单与版本检查、场景/配装、倒计时/开火、手雷/烟雾、暂停/继续、结算、设置/语言、返回菜单和正常退出（退出码 `0`）。训练记录已保存，调试日志 `ERROR=0`；唯一警告为初始虚拟窗口失焦，恢复后输入正常。当前构建截图见 `docs/images/`。
- 独立 `git clone --no-local` 干净克隆已复跑门禁 A/B 与 Linux 构建并通过；实际玩家走查和截图来自公开工作副本，尚未在最终干净克隆重复。上述结果仅适用于本地自动化 Linux 复验，不代表真实硬件/显卡、手柄、窗口管理器或浏览器兼容性。
- 远程 CI 尚未实际运行；静态工作流存在不代表 Unity 或任何平台已经通过。
- 本次未提供 Linux、Windows、macOS 或 WebGL 下载资产，未提供签名、公证或 SHA-256 发布清单。本地构建与归档不是可下载发布资产。
- Windows、macOS、WebGL、手柄真机和浏览器兼容性不得据构建入口推断为已验收。
