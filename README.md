# FPS Training Tool

[English](README.en.md) · [使用指南](docs/USER_GUIDE.zh-CN.md) · [更新记录](CHANGELOG.md) · [许可](LICENSE) · [第三方声明](NOTICE)

一个基于 Unity 的本地 FPS 瞄准与战术训练工具。公开版包含完整功能源码、测试、场景、配置、内容包和字体，不依赖私有服务。

仓库名称与历史标识 `261018` 的含义见 [项目名称说明](docs/PROJECT_NAME.md)。

## 功能

- 25 个内置训练场景、8 种模式（含 `skirmish`），支持场景选择、配装和训练计划。
- 射击、计分、成绩记录、统计与诊断；支持暂停、结算和参数设置。
- 战术对抗与手雷、烟雾、治疗道具；武器/皮肤内容包和玩家 Mods。
- 地图选择、自定义地图、手柄输入、14 种界面语言（13 个内置语言包，每包 513 个 key）和玩家语言包。
- 自研轻量测试框架与批处理自检入口，无需 NUnit。
- 构建脚本契约测试，覆盖版本注入、成功/失败判定、旧产物防误报和临时文件恢复。

## 当前交付状态

版本：`0.4.5`。Unity：**2022.3.62f3**。本次交付为公开源码，未提供下载资产。运行源码基线 `9073008` 已于 2026-11-30 在独立 `git clone --no-local` 干净克隆完成 A/B 门禁、Linux 构建和 WebGL2 构建/浏览器复验。下表区分“有构建入口”和“已交付/已验收”，二者不能混用。

| 平台 | 构建入口 | 本次公开交付状态 |
| --- | --- | --- |
| Linux x86_64 | `build_linux.sh` | 运行源码 `9073008` 已于 2026-11-30 在独立干净克隆通过 A/B 门禁与 Linux 构建；本次未提供下载资产 |
| Windows x86_64 | `build_windows.sh`、`build_windows.bat` | 本次未提供；未宣称 IL2CPP 或真机通过 |
| macOS | `build_macos.sh` | 本次未提供；未签名、未公证、未真机验收 |
| WebGL | `build_web.sh` | 本次未提供；运行源码 `9073008` 已于 2026-11-30 在独立干净克隆完成 WebGL2 构建与 Chrome/Firefox 自动化复验，边界见下文 |

### 公开干净克隆 WebGL2 验证（2026-11-30）

公开运行源码 `9073008` 的独立 `git clone --no-local` 干净克隆通过门禁 A **253/253**、门禁 B **54/54** 和全面自检 **0 失败**；Linux 与 WebGL2 产物均为 `v0.4.5+9073008b6bbe`，归档版本、关键文件、`AppVersion.cs` 恢复、`csc.rsp(.meta)` 清理和构建后工作树检查通过。下述浏览器结果来自该干净克隆 WebGL2 产物，不代表硬件 GPU、真实桌面或全浏览器验收。

该产物修复了 WebGL 成绩导出失败时不再回写 IndexedDB 虚拟文件系统并假报成功；语言包导出使用 Blob 真实下载，导入使用隐藏 `file` input 和 `FileReader`，不再以 IndexedDB 作为回退；`Alt+Enter` 由 `Assets/Plugins/FPS_Training_WebFullscreen.jslib` 在 `keydown` 同步请求 canvas Fullscreen API。

浏览器实测边界：

- Chrome 无头/SwiftShader：V1 持久化、V2-V4 调试与全屏、W1 暂停恢复指针锁和视角输入、W3 结算统计及 CSV/JSON 真实下载、强制下载失败路径均通过。
- Firefox 无头：V3 WebGL2、W1 的暂停/继续/实际视角输入/结算流程、W3 的 CSV/JSON 真实下载通过；V1/V2/V4 未在本次干净克隆复跑。首次 `Esc` 可能只退出全屏，需第二次 `Esc`；恢复后 `document.pointerLockElement` 仍可能为 `null`，即使 Unity `cursor.lockState=Locked` 且实际 RAW/PIXEL 视角输入有效。因此 Firefox W1 只能记为“核心流程通过、指针锁稳定恢复未通过”。
- Z5 竖屏/超宽屏的动态匹配轴已缓解外围裁切，但逐 View 安全区重排未完成，不能宣称完全不裁切。

这些无头浏览器/SwiftShader 结果不构成硬件 GPU、真实桌面、性能、音频、手柄或全浏览器兼容性验收；完整浏览器验收仍未完成。

### 公开候选 Linux 历史复验（2026-11-29）

候选 `045c106` 在独立 `git clone --no-local` 最终干净克隆中的复验结果：门禁 A **252/252**、门禁 B **54/54**，均无失败项；门禁 B 的字段接线、依赖注入、直接开火调用和全面自检通过。Linux 构建版本为 `v0.4.5+045c1062be11`，产物检查通过，构建后 `AppVersion.cs` 恢复且无 `csc.rsp` 残留。实际玩家在 Xvfb + Mesa llvmpipe 软件渲染下完成首次引导、主菜单、关于/版本、场景与配装、倒计时/开火、手雷/烟雾、暂停/继续、结算、设置/语言、统计与 CSV/JSON 导出；两条训练记录保存到隔离存档，应用内退出码为 `0`，调试日志 `ERROR=0`。训练后的结算页出现 Xvfb 自动化鼠标坐标失真，统计导出和最终正常退出在重启玩家后从主菜单完成；未用窗口关闭冒充正常退出。

2026-11-29 候选 `045c106` 的实测截图（1280×720，Xvfb + llvmpipe）：

| 主菜单 | 训练 HUD 与烟雾 |
| --- | --- |
| ![主菜单](docs/images/main-menu.png) | ![训练 HUD 与烟雾](docs/images/training.png) |

| 结算 | 关于与版本 |
| --- | --- |
| ![结算](docs/images/results.png) | ![关于与版本](docs/images/about.png) |

最终干净克隆的玩家走查和截图均已实际完成。以上仅为本地自动化 Linux 复验，不代表真实硬件/显卡、手柄、窗口管理器或浏览器兼容性。远程 CI 尚未运行；工作流文件存在不代表测试通过。

## 从源码打开

1. 在 Unity Hub 安装 **2022.3.62f3**，并用 Hub 添加本仓库目录。
2. 首次恢复 Unity 官方包需要网络；已缓存依赖后可离线工作。包清单见 `Packages/manifest.json`，没有私有包源。
3. 打开 `Assets/FPS_Training/Boot/BootstrapScene.unity`，进入 Play 模式。
4. 若使用命令行构建，请先关闭占用此工程的 Unity 编辑器，避免 Library 锁冲突。

Linux 原生文件对话框优先使用 `zenity`，回退到 `kdialog`。两者都不可用时，相关调用方回退固定路径；核心训练不依赖这两个程序。

## 构建

Shell 脚本优先读取 `UNITY`，否则探测 `$HOME/Unity/Hub/Editor/2022.3.62f3/Editor/Unity`。正式构建必须来自 Git 克隆；无法从 HEAD 取得有效提交哈希时会立即失败，不再生成 `GitHash=unknown`。源码 ZIP 可用于阅读，但不作为正式发布构建依据。

```bash
UNITY="$HOME/Unity/Hub/Editor/2022.3.62f3/Editor/Unity" bash build_linux.sh
```

其他入口：

```bash
bash build_windows.sh   # Linux 主机上的 Windows 构建入口，需对应模块
bash build_macos.sh     # 需 Mac Build Support，产物不自动签名或公证
bash build_web.sh       # 需 WebGL Build Support
```

Windows 也可在工程根目录运行 `build_windows.bat`。可用 `UNITY` 环境变量覆盖默认 Unity 路径；脚本沿用当前工程的 Scripting Backend。

WebGL 构建前清理旧输出，归档前要求本次 Unity 成功日志以及非空的 `index.html`、loader、WASM 和 Data 文件；构建结束会恢复 `AppVersion.cs` 并删除 `Assets/csc.rsp(.meta)`。WebGL 与其他构建不得在同一工作区并发执行。

WebGL 产物必须通过 HTTP(S) 提供，不能直接打开本地 HTML 文件。WebGL 产物包含 Gzip 压缩的 `.gz` 资源，服务器必须为它们返回 `Content-Encoding: gzip` 和正确的 WASM/JavaScript MIME 类型；未配置该响应头的普通静态服务器（包括直接使用 `python3 -m http.server`）不能作为有效预览。

## 验证

以下命令在工程根目录执行，需先关闭占用工程的编辑器：

```bash
# 构建脚本契约测试（不启动 Unity）
bash tests/build_contract_test.sh

# 门禁 A：自研单元测试框架
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Tests.TestHarness.Run -logFile -

# 门禁 B：框架烟雾测试、依赖装配与全面自检
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod FPS_Training.Boot.BatchTest.TestEntry -logFile -
```

测试失败会产生非零退出码；日志中的通过数量应与当前用例总数一致。构建脚本契约测试当前为 12 条 PASS，不需 Unity 许可证。`.github/workflows/public-validation.yml` 另提供静态检查、脚本语法与契约测试，以及默认关闭、仅在受保护 self-hosted 环境显式启用的 Unity 任务。

## 数据与外置配置

- 设置和训练记录保存在 Unity `Application.persistentDataPath`，完全在本地；路径随操作系统而变。
- `persistentDataPath/Mods/<包目录>/` 存放玩家内容包。base 先加载，Mods 按依赖排序，同 ID 后注册项覆盖；坏包被隔离，内置内容作为回退。
- `persistentDataPath/Lang/` 存放玩家语言包。
- 编辑器和桌面构建中的 `StreamingAssets/config/maps.json` 一旦有效存在，会整体接管地图库；缺失、损坏或版本不符时回退内置表。修改前请备份。
- `scenarios.json`、`gameprofiles.json`、`plans.json` 也支持外置配置；WebGL/Android 在启动时异步预载。

详细操作与限制见[使用指南](docs/USER_GUIDE.zh-CN.md)。

## 隐私与限制

训练工具不需要账号，不上传训练记录或设置。首次 Unity 包恢复、构建模块下载，以及你自行部署的 Web 服务器仍可能产生各自网络请求或日志。

存档提供版本迁移和容错读取，但不承诺所有未来版本或手工修改存档均可兼容。手柄真机、各桌面平台和浏览器仍需分别验收；训练内手柄支持不等于全部菜单都可脱离键鼠。

## 许可证

项目源码与原创项目资产采用 **GPL-3.0-only**。分发本项目或修改版时，必须在同一许可证下提供对应源码和构建说明。完整正文见 [LICENSE](LICENSE)。

捆绑字体继续采用 **SIL OFL-1.1**，不并入项目 GPL；版权、文件映射和 SHA-256 见 [NOTICE](NOTICE)。Unity 编辑器、模块、包与运行时不受本项目 GPL 覆盖，仍须遵守 Unity 自身条款。
