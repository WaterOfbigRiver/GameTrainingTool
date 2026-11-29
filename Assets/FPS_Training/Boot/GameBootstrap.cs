using System;
using System.Collections.Generic;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Data.Content;
using FPS_Training.Debugging;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Environment;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using FPS_Training.UI;
using FPS_Training.UI.Views;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FPS_Training.Boot
{
    /// <summary>
    /// 游戏启动器（依赖组装根）
    /// 按 Data → Core → Training → Features → UI 顺序组装全部服务
    /// 挂载到启动场景的 GameObject 上即可运行
    /// </summary>
    public class GameBootstrap : MonoBehaviour, IGameBootstrap
    {
        private IServiceRegistry _registry;
        private bool _initialized;

        // 场景中可拖拽引用的组件（可选）
        [SerializeField] private FPSController _fpsController;
        [SerializeField] private Crosshair _crosshair;

        // WireTrainingLoop 装配用的服务引用（每帧主循环所需服务已迁到 TrainingLoopController，由其自行从注册表解析）
        private IInputService _input;
        private IFPSController _controller;
        private IShootingService _shooting;
        private IWeaponService _weapon;
        private EnvironmentField _env;
        private ITrainingSession _session;   // WireTrainingLoop 内订阅会话结束事件
        private TrainingFlowController _trainingFlow;   // 训练流程（开局/暂停/重开/结算/计划串场），从本类拆出
        private GameSettings _settings;

        // 倍镜（右键循环切换）逻辑已拆为独立控制器 ScopeController
        private ScopeController _scope;   // 倍镜：FOV/灵敏度/HUD 倍率，从本类拆出
        // 开火视觉反馈 / 武器切换 / 每帧主循环 已拆为独立控制器
        private CombatFeedbackController _combatFeedback = new CombatFeedbackController();   // 开火视觉反馈（命中标记/刀光对象池），从本类拆出
        private WeaponSwitchController _weaponSwitch;   // 武器切换（配装槽位 + 换弹策略下发），从本类拆出
        private TrainingLoopController _trainingLoop;   // 每帧训练主循环（输入→移动→射击→会话→HUD），从本类拆出

        public IServiceRegistry Registry => _registry;

        private void Awake()
        {
            // 异步平台（WebGL/Android）的 StreamingAssets 无法用 File 同步读，
            // 必须先跑协程预载外置配置（maps/scenarios/gameprofiles/plans）再初始化 UI。
            // 桌面/编辑器保持同步 Initialize（零行为变化，烟雾测试照过）。
            if (StreamingAssetsReader.IsAsyncPlatform)
                StartCoroutine(BootAsync());
            else
                Initialize();
        }

        /// <summary>异步平台（WebGL）下用 WebRequest 加载皮肤包，完成后写入 SkinStore.Default。</summary>
        private System.Collections.IEnumerator LoadSkinsAsync()
        {
            var t = SkinStore.LoadDefaultAsync();
            yield return new WaitUntil(() => t.IsCompleted);
        }

        /// <summary>异步平台启动序列：先预载外置配置，再执行与桌面一致的初始化。</summary>
        private System.Collections.IEnumerator BootAsync()
        {
            yield return ExternalConfigPreloader.Preload();
            Initialize();
        }

        public void Initialize()
        {
            if (_initialized) return;   // 幂等守卫：Awake 已初始化或烟雾测试补调用时避免重复建 GameObject
            _initialized = true;
            Localization.Init();   // 运行时加载玩家语言包（必须在 ui.Register() 加载/校验 settings 之前）
            // 皮肤包（skins.json）加载进 SkinStore.Default（运行期读取皮肤的唯一来源）。
            // 异步平台（WebGL）StreamingAssets 是 URL，必须用 WebRequest，故走协程异步加载。
            if (StreamingAssetsReader.IsAsyncPlatform)
                StartCoroutine(LoadSkinsAsync());
            else
                SkinStore.LoadDefault();
            _registry = new ServiceRegistry();
            _trainingFlow = new TrainingFlowController();   // 训练流程控制器：先建实例（WireTrainingLoop / UIRegistrationController 内订阅其事件时需非 null），依赖待服务就绪后由 Init 注入
            // 服务注册（Data→Core→Training→Features）抽到 ServiceRegistration；场地基建（地面/灯光）抽到 EnvironmentBuilder
            var svc = new ServiceRegistration(_registry, transform, _fpsController, _crosshair);
            svc.RegisterAll();
            _env = svc.Environment;   // 场地（EnvironmentField）：登记后取出，注入训练流程控制器
            // UI 装配（创建视图 + 接好全部 UI 事件）抽到 UIRegistrationController
            var ui = new UIRegistrationController(_registry, transform, _trainingFlow, ApplyResolution, QuitApplication);
            ui.Register();
            _settings = ui.Settings;
            RegisterBoot();
            WireTrainingLoop();
            // 武器切换 / 倍镜 控制器（依赖 _weapon/_controller/_input/hud/_settings，已在 WireTrainingLoop 后就绪）
            var hud = _registry.Resolve<ITrainingHUD>();
            _weaponSwitch = new WeaponSwitchController(_weapon, _settings, hud, _input);
            _scope = new ScopeController(_controller, _input, hud, _settings);
            ui.Bind(_weaponSwitch, _scope);   // UI 装配控制器晚绑定运行期控制器（RegisterUI 时它们尚未实例化）
            _scope.InitScopes();   // 原在 WireTrainingLoop 内（131 行），延后到服务就绪后调用
            // 每帧训练主循环控制器（依赖 scope/combatFeedback/trainingFlow/weaponSwitch + 注册表内的服务）
            _trainingLoop = new TrainingLoopController(_registry, _scope, _combatFeedback, _trainingFlow, _weaponSwitch);
            // 标准化自测控制器：注入训练流程（启动各段训练），并交给每帧主循环做稳定段采样。
            // 放在主循环构造之后：SelfTestController 服务已在 RegisterAll 中注册，此处只补运行期依赖。
            var selfTest = _registry.Resolve<SelfTestController>();
            selfTest.Init(_trainingFlow);
            _trainingLoop.SelfTest = selfTest;
            // 训练流程控制器：所有服务已就绪，注入依赖（_navigator/_audio/_planRunner/_configLoader 由控制器自行从注册表解析）
            _trainingFlow.Init(_registry, _scope, _weaponSwitch, _settings, _env, transform);
            // 调试日志系统初始化（文件+Console；F8/F9/F10 热键）。必须在所有服务就绪后：
            // 横幅会打印层配置，后续各模块的 [DBG] 日志均写入同一会话文件。
            GameDebugger.Init();
            Debug.Log("[FPS_Training] 框架初始化完成，全部服务已注册。");
            Debug.Log($"[FPS_Training][诊断] input={_input!=null} controller={_controller!=null} shooting={_shooting!=null} session={_session!=null} crosshair={_registry.IsRegistered<ICrosshair>()} time={_registry.IsRegistered<ITimeService>()} hud={_registry.IsRegistered<ITrainingHUD>()}");
            GameDebugger.Event("Boot", $"Initialize 完成 | 服务就绪: input={_input!=null} controller={_controller!=null} shooting={_shooting!=null} weapon={_weapon!=null} session={_session!=null} spawner={_registry.IsRegistered<ITargetSpawner>()} hud={_registry.IsRegistered<ITrainingHUD>()} nav={_registry.IsRegistered<IViewNavigator>()} | 日志文件: {GameDebugger.LogPath}");
        }

        [System.Serializable]
        private class BrowserLangPackPayload
        {
            public string fileName;
            public string content;
            public string error;
        }

        /// <summary>WebGL 文件选择器读取完成后的回调；成功与失败都反馈到设置页。</summary>
        public void OnBrowserLangPackLoaded(string payloadJson)
        {
            if (!_initialized || string.IsNullOrEmpty(payloadJson)) return;
            var settings = _registry != null && _registry.IsRegistered<ISettingsPanel>()
                ? _registry.Resolve<ISettingsPanel>() as SettingsPanelView
                : null;
            try
            {
                var payload = JsonUtility.FromJson<BrowserLangPackPayload>(payloadJson);
                if (payload == null || string.IsNullOrEmpty(payload.fileName))
                    throw new Exception("invalid browser language pack payload");
                if (!string.IsNullOrEmpty(payload.error)) throw new Exception(payload.error);
                var safeName = payload.fileName.Replace('\\', '/');
                var lang = System.IO.Path.GetFileNameWithoutExtension(safeName);
                var imported = Localization.ImportLangPackFromJson(lang, payload.content ?? "");
                settings?.HandleBrowserLangPackResult(imported, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Localization] WebGL 语言包导入失败: {e.Message}");
                settings?.HandleBrowserLangPackResult(null, e.Message);
            }
        }

        // ========== 训练主循环装配 ==========
        private void Start()
        {
            // Awake 里 ApplyResolution 可能因窗口未就绪而失效（Linux 尤甚），
            // Start 阶段再套一次，并延迟 2 帧兜底，确保全屏生效、GTK 边框偏移消除。
            if (_settings != null) ApplyResolution(_settings);
            StartCoroutine(ReapplyResolutionAfterFrames());
        }

        private System.Collections.IEnumerator ReapplyResolutionAfterFrames()
        {
            yield return null;  // 等 1 帧
            yield return null;  // 等 2 帧
            if (_settings != null) ApplyResolution(_settings);
            // Linux 下再强制一次 legacy fullScreen 标记（部分 WM 对 FullScreenWindow 处理不一致）
            // 仅独立构建生效：编辑器内强置 fullScreen 同样会导致 Game 视图坐标错位。
#if UNITY_STANDALONE_LINUX
            if (!Application.isEditor && _settings != null && _settings.Fullscreen)
                Screen.fullScreen = true;
#endif
            Debug.Log($"[FPS_Training][分辨率] 已套用: {Screen.width}x{Screen.height} fullScreen={Screen.fullScreen} mode={Screen.fullScreenMode}");
#if UNITY_EDITOR_LINUX
            // 2026-10-15：并行批处理测试退出后编辑器 Game 视图会被重置成 640x480 窗口化，
            // Linux GTK 边框偏移随之复发——鼠标坐标整体错位，表现为"所有按钮点击没反应"
            //（当日 04:34/09:49 两局实锤：主菜单点击十余秒无一次导航成功；04:19 最大化会话一切正常）。
            // 编辑器内代码无法调整 Game 视图尺寸，只能醒目提示恢复 Maximize on Play。
            if (!Screen.fullScreen)
                GameDebugger.Warn("Boot",
                    $"Game 视图为窗口化（{Screen.width}x{Screen.height}, fullScreen={Screen.fullScreen}）：Linux 编辑器下窗口化运行会触发 GTK 边框偏移，" +
                    "鼠标点击坐标整体错位，表现为按钮/面板『点击没反应』。请勾选 Game 视图工具栏的 Maximize on Play（或最大化 Game 视图）后重新进入 Play。");
#endif
        }

        /// <summary>屏幕诊断条内容：输入链路（InputService.DiagLine）+ 流程（暂停/会话）+ 准星透明度。</summary>
        private string BuildOverlayLine()
        {
            var impl = _input as InputService;
            string inputPart = impl != null ? impl.DiagLine : Localization.Tr("input:未就绪");
            var ch = Crosshair.Current;
            string chPart = ch != null
                ? $"{Localization.Tr("准星α")}:{ch.Alpha:F1}{(ch.Alpha > 0.5f ? "" : Localization.Tr("被藏!"))} {Localization.Tr("激活")}:{(ch.gameObject.activeInHierarchy ? 1 : 0)}"
                : $"{Localization.Tr("准星")}:-";
            string flowPart = $"{Localization.Tr("暂停")}:{(_trainingFlow != null && _trainingFlow.IsPaused ? 1 : 0)} "
                + $"{Localization.Tr("会话")}:{(_trainingFlow != null && _trainingFlow.HasRunningSession ? 1 : 0)}";
            // 武器/连发热度段：验证 bloom 机制不用切 Console（切窗口会失焦暂停，形成死循环）
            string wpnPart = _weapon != null
                ? $" {Localization.Tr("武器")}:{(_weapon.CurrentWeapon != null ? _weapon.CurrentWeapon.WeaponId : "-")}"
                  + $" {Localization.Tr("热度")}:{_weapon.BloomHeat:F2} {Localization.Tr("后坐")}:{_weapon.RecoilDeg:F1}° {Localization.Tr("散布")}:{_weapon.EffectiveSpreadDeg:F2}°"
                : "";
            return $"{inputPart} | {flowPart} {chPart}{wpnPart} | {Localization.Tr("[F7隐藏 F11快照]")}";
        }

        private void WireTrainingLoop()
        {
            _input = _registry.Resolve<IInputService>();
            // 启动时即套用已保存的灵敏度（设置面板只在其变化时下发，这里保证首帧就生效）
            if (_settings != null)
            {
                _input.SetSensitivity(_settings.MouseSensitivity, _settings.MouseSensitivityY);
                _input.SetJumpBinding(_settings.JumpBinding);
                _input.SetMeleeTriggerBinding(_settings.MeleeTriggerBinding);
                _input.SetCrouchBinding(_settings.CrouchBinding);
                _input.SetProneBinding(_settings.ProneBinding);
                _input.SetSprintBinding(_settings.SprintBinding);
                _input.SetReloadBinding(_settings.ReloadBinding);
                // 2026-10-20 战术对抗：投掷键
                _input.SetGrenadeBinding(_settings.GrenadeBinding);
                _input.SetSmokeBinding(_settings.SmokeBinding);
                _input.SetAmmoBoxBinding(_settings.AmmoBoxBinding);
                _input.SetPrevWeaponBinding(_settings.PrevWeaponBinding);
                _input.SetSlotKeyScheme(_settings.SlotKeyScheme);
            }
            _input.OnPausePressed += _trainingFlow.OnEscape;   // Esc：训练中切暂停；菜单/子页逐级返回
            // 对局中失焦自动暂停（状态可见化）：Linux 下失焦会释放光标锁且 Unity 不自动恢复，
            // 原先表现为"鼠标脱离屏幕再回来 → 不能转向 + 准星消失"的静默漂移（2026-10-15 用户实测）。
            // 现在失焦即明确暂停（HUD 暂停面板 + 光标可见），回焦后按 Esc 或点"继续"恢复
            // （恢复分支会 Show 准星 + SetLockState(true) 重新锁光标），状态闭环。
            _input.OnFocusLost += () =>
            {
                if (_trainingFlow.HasRunningSession && !_trainingFlow.IsPaused)
                {
                    GameDebugger.Event("Boot", "对局中窗口失焦 -> 自动暂停（防止光标锁漂移导致的输入黑洞，回焦后按 Esc 或点\"继续\"恢复）");
                    _trainingFlow.TogglePause();
                }
            };
            // 【2026-10-15 移除"回焦自动恢复"】原实现：回焦即 TogglePause 恢复对局。用户实测翻车：
            // 失焦自动暂停后玩家点"退出到主菜单"，该点击先使窗口重新聚焦 -> 自动恢复瞬间解暂停藏面板，
            // 而这第一击在 Linux 下常被 WM 当作 click-to-focus 吞掉，根本没到按钮上 ->
            // 表现为"点了退出却回到游戏"。改回显式恢复（Esc/继续按钮）：第一击即使被吞，面板仍在，再点即可。
            // 屏幕诊断条（IMGUI，F7 显隐）：实时显示 输入/光标/流程/准星 链路状态——
            // 排障"鼠标脱离屏幕回来后不能转/没准星"：不看 Console 也能一眼看到哪个环节掉了（2026-10-15 加）。
            var overlayGo = new GameObject("InputDebugOverlay");
            overlayGo.transform.SetParent(transform);
            overlayGo.AddComponent<InputDebugOverlay>();
            GameDebugger.OverlayLineProvider = BuildOverlayLine;
            // 对局 HUD 视图（含暂停/结算，CurrentViewId=="TrainingHUD"）自动隐藏诊断条：
            // IMGUI 恒绘制在 UGUI 之上，常驻左上会压住顶栏得分/命中率，窄窗口下换行还会叠字
            // （2026-10-17 用户截图反馈）。菜单页照常显示；对局中看状态用 F11 快照或查日志。
            var overlayNav = _registry.IsRegistered<IViewNavigator>() ? _registry.Resolve<IViewNavigator>() : null;
            GameDebugger.OverlaySuppress = () => overlayNav != null && overlayNav.CurrentViewId == "TrainingHUD";
            _controller = _registry.Resolve<IFPSController>();
            _shooting = _registry.Resolve<IShootingService>();
            _weapon = _registry.Resolve<IWeaponService>();
            _weapon.SetController(_controller);
            _weapon.SetShooter(_controller?.CameraTransform?.gameObject);
            _shooting.SetShooter(_controller?.CameraTransform?.gameObject);
            // 曳光/子弹视觉：订阅武器开火事件，从枪口到命中点画短暂光束（弥补纯射线无可见弹道）
            var tracerGo = new GameObject("TracerSystem");
            tracerGo.transform.SetParent(transform);
            var tracer = tracerGo.AddComponent<TracerSystem>();
            _weapon.OnShotFired += (from, to) => tracer.Show(from, to);
            // 2026-10-12 命中点视觉：玩家打到墙壁/障碍物/地面（非靶体）时，在落点贴 5 秒斑点。
            // 命中靶体时 hitTarget=true → 由本回调过滤掉，避免与"靶倒下"反馈重复。
            // 【2026-10-16 双实例修复】唯一实例由 ServiceRegistration 创建/注册并负责子弹命中接线
            // （OnShotImpact → Show，见 ServiceRegistration.cs）。原先此处又 new 一个实例并重复订阅
            // OnShotImpact：两实例各持一份对象池，非靶体命中会画两份重叠弹孔。
            // 改为从注册表解析复用同一实例，本处只保留近战三段视觉（Stab/Slash/AirSlash）接线。
            var decal = _registry.Resolve<IImpactDecalSystem>();
            // 2026-10-12：近战（匕首）命中任意物体——按 comboIndex（刚命中的段 1/2/3）选不同视觉：
            //   - 段 1（划）→ 细长三角形 0.5m × 0.04m（面积 0.01m²），"从左下到右上"
            //   - 段 2（砍）→ 短粗近方形 0.20m × 0.20m（面积 0.020m²，段 1 的 2 倍），
            //                  "从右下到左上"，视觉上明显比段 1 短而宽
            //   - 段 3（刺）→ 扁黑点 0.05m 直径，高伤捅伤
            // 与子弹的"点状弹孔"形成视觉区分。3 套动作视觉上完全不一样。
            _weapon.OnMeleeImpact += (hit, slashWorld, heavy, comboIndex) =>
            {
                if (heavy || comboIndex >= 3)
                {
                    // 段 3（重击/刺）→ 扁黑点
                    decal.ShowStab(hit.HitPoint, hit.HitNormal);
                }
                else if (comboIndex == 2)
                {
                    // 段 2（砍）→ 短粗近方形，方向按段 2 默认（斜左上）
                    // 长度 = 0.20m（段 1 的 40%）、宽度 = 0.20m（段 1 的 5 倍）—— 一眼能区分
                    decal.ShowSlash(hit.HitPoint, hit.HitNormal, slashWorld,
                        length: 0.20f,
                        width:  0.20f);
                }
                else
                {
                    // 段 1（划）→ 细长三角形，方向按段 1 默认（斜右上）
                    decal.ShowSlash(hit.HitPoint, hit.HitNormal, slashWorld,
                        length: ImpactDecalSystem.SlashLength,            // 0.5m（长）
                        width:  ImpactDecalSystem.SlashWidth);            // 0.04m（细）
                }
            };
            // 2026-10-12 挥空反馈（用户选 C 方案）：挥空时在视线末端画淡色空中刀痕（0.2s 淡出），
            // 让玩家每刀都有视觉反馈。与命中的实体灰痕形成对比：命中=灰痕、挥空=淡白虚痕。
            _weapon.OnMeleeSwingMiss += (point, viewDir, slashWorld) =>
            {
                decal.ShowAirSlash(point, viewDir, slashWorld);
            };
            _session = _registry.Resolve<ITrainingSession>();
            // 计划运行器事件订阅交给训练流程控制器（_planRunner 字段已移除，这里局部解析一次实例）
            var planRunner = _registry.Resolve<ITrainingPlanRunner>();
            planRunner.OnStepStarted += _trainingFlow.OnPlanStepStarted;
            planRunner.OnPlanCompleted += _trainingFlow.OnPlanCompleted;

            _session.OnSessionEnded += _trainingFlow.OnSessionEnded;

            // 启动时下发靶体外观（颜色 / 尺寸倍率），与设置页同源
            var spawnerForLook = _registry.Resolve<ITargetSpawner>();
            if (spawnerForLook != null && _settings != null)
                spawnerForLook.SetAppearance(_settings.TargetColor, _settings.TargetSizeScale);
            spawnerForLook.SetCharacterSkin(SkinStore.Default.GetOrDefault(_settings.ActiveCharacterSkinId));
            _registry.Resolve<IWeaponService>().SetActiveWeaponSkin(SkinStore.Default.GetOrDefault(_settings.ActiveWeaponSkinId));

            // 生成方向预告 HUD：靶体生成瞬间在屏幕边缘楔形闪光提示方位（大扇形场景找靶辅助）。
            // 不进 DI 容器：UI 覆盖层小组件，由启动器直接创建并订阅生成器事件（此时 UIRoot Canvas 已就绪）。
            var hintCanvas = UIRoot.Instance != null ? UIRoot.Instance.Canvas : null;
            if (hintCanvas != null)
            {
                var hintGo = new GameObject("SpawnDirectionIndicator", typeof(RectTransform));
                hintGo.transform.SetParent(hintCanvas.transform, false);
                var hint = hintGo.AddComponent<SpawnDirectionIndicator>();
                // 相机优先取玩家控制器相机（IFPSController 只暴露 CameraTransform，取其挂载的 Camera），
                // 组件内部在拿不到时还会兜底 Camera.main
                var hintCam = _controller != null && _controller.CameraTransform != null
                    ? _controller.CameraTransform.GetComponent<Camera>()
                    : null;
                hint.SetCamera(hintCam != null ? hintCam : Camera.main);
                // 应用保存的开关（关闭时覆盖层整体隐藏、Flash 直接忽略）
                hint.SetEnabled(_settings == null || _settings.ShowSpawnHint);
                var spawnerForHint = _registry.Resolve<ITargetSpawner>();
                if (spawnerForHint != null) spawnerForHint.OnTargetSpawned += hint.Flash;
            }
            else
            {
                GameDebugger.Warn("Boot", "UIRoot Canvas 未就绪，生成方向预告 HUD 未创建（靶生成时将无方位提示）");
            }
        }


        /// <summary>当前是否处于暂停态（供 HUD / 调试 / 烟雾测试观测）。委托给训练流程控制器。</summary>
        public bool IsPaused => _trainingFlow.IsPaused;

        /// <summary>
        /// 暂停 / 恢复切换（Esc 与 HUD 暂停按钮共用）。委托给训练流程控制器。
        /// 公开以便烟雾测试验证"暂停后能恢复"，避免暂停死锁类缺陷。
        /// </summary>
        public void TogglePause() => _trainingFlow.TogglePause();


        /// <summary>
        /// 应用分辨率与全屏设置（真正调用 Screen.SetResolution）
        /// </summary>
        private void ApplyResolution(GameSettings s)
        {
            // 编辑器内不套用分辨率/全屏：Game 视图尺寸由编辑器窗口决定，强制
            // SetResolution(2560x1440) 在 1600x900 桌面上会让渲染区域与鼠标坐标错位，
            // 表现为"点击开始没反应"（实际点击落点偏到按钮外）。分辨率/全屏仅对独立构建生效。
            if (Application.isEditor) return;
            if (s == null || s.ResolutionX <= 0 || s.ResolutionY <= 0) return;
            // Linux 下避免独占全屏（exclusive fullscreen）导致 Esc/鼠标锁卡死，
            // 改用无边框窗口全屏（FullScreenWindow），Esc 解锁与退出均正常。
            var mode = s.Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.SetResolution(s.ResolutionX, s.ResolutionY, mode);
            // Linux 下部分 WM 对 FullScreenWindow 处理不一致，需再显式设置 fullScreen 标记，
            // 否则窗口可能仍带 GTK 装饰边框 → 鼠标位置偏移 + "Gtk wrong mouse position" 警告。
#if UNITY_STANDALONE_LINUX
            Screen.fullScreen = s.Fullscreen;
#endif
        }

        /// <summary>
        /// 退出应用（编辑器下停止播放，Standalone 下调用 Application.Quit）
        /// </summary>
        private void QuitApplication()
        {
            Debug.Log("[FPS_Training] 收到退出指令，正在退出应用。");
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }


        /// <summary>
        /// 每帧驱动：委托给 TrainingLoopController（训练主循环已抽到独立控制器）
        /// </summary>
        private void Update()
        {
            _trainingLoop?.Tick();
        }

        /// <summary>编辑器退出 Play Mode 时 OnDestroy 先于 Application.quitting 触发，兜底落盘日志。</summary>
        private void OnDestroy()
        {
            // T6（2026-10-21）：补对称清理——静态接线此前只赋值、从不清理。
            // 编辑器重复进出 Play Mode / 场景重载时，上一轮挂着的委托仍指向已销毁对象：
            // 轻则重复执行（F11 快照打印两遍），重则 NullReference。按"谁注册谁清理"逐条回退。
            _trainingLoop?.Dispose();                 // 退订 GameDebugger.OnSnapshotRequest
            GameDebugger.OverlayLineProvider = null;  // 由本类 BuildOverlayLine 注入（:228）
            Target.PlayerTransform = null;            // 由 ServiceRegistration 注入（:114）
            GameDebugger.Shutdown();
        }













        public T GetService<T>() => _registry.Resolve<T>();

        // ========== UI 层：已抽到 UIRegistrationController（视图创建 + 全部 UI 事件接线） ==========

        // ========== Boot 层 ==========
        private void RegisterBoot()
        {
            _registry.RegisterInstance<ISceneLoader>(new SceneLoader());
            _registry.RegisterInstance<IGameBootstrap>(this);
            _registry.RegisterInstance<IServiceRegistry>(_registry);
        }


    }
}
