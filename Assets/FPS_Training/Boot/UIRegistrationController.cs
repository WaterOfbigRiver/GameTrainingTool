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
using FPS_Training.Features.GameProfiles;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Environment;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using FPS_Training.Training.Projectiles;
using FPS_Training.UI;
using FPS_Training.UI.Views;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FPS_Training.Boot
{
    /// <summary>
    /// UI 装配控制器：创建 UIRoot / 各视图 / 导航器，并接好全部 UI 事件。
    /// 从 GameBootstrap.RegisterUI 拆出，消除 god-object 中最长的单方法（~270 行），
    /// 把"界面构建 + 事件接线"这块自包含逻辑独立出来。
    /// 运行期控制器（WeaponSwitchController / ScopeController）在 UI 注册完成后才实例化，
    /// 故通过 Bind(...) 晚绑定。
    /// </summary>
    // T4（2026-10-21）：装配辅助方法已移到 UIRegistrationController.Wiring.cs（单文件 <500 行纪律）
    public sealed partial class UIRegistrationController
    {
        private readonly IServiceRegistry _registry;
        private readonly Transform _owner;
        private readonly TrainingFlowController _trainingFlow;
        private readonly Action<GameSettings> _applyResolution;
        private readonly Action _quitApplication;

        // 晚绑定：依赖的控制器在 UI 注册完成后才创建
        private WeaponSwitchController _weaponSwitch;
        private ScopeController _scope;

        private GameSettings _settings;
        private TrainingScenario _pendingScenario;
        private bool _cameFromResult;   // 统计页是否从结算面板进入（决定"返回"回到结算而非主菜单）

        public UIRegistrationController(
            IServiceRegistry registry,
            Transform owner,
            TrainingFlowController trainingFlow,
            Action<GameSettings> applyResolution,
            Action quitApplication)
        {
            _registry = registry;
            _owner = owner;
            _trainingFlow = trainingFlow;
            _applyResolution = applyResolution;
            _quitApplication = quitApplication;
        }

        /// <summary>晚绑定运行期控制器（配装切换 / 倍镜），它们在 UI 注册完成后才实例化。</summary>
        public void Bind(WeaponSwitchController weaponSwitch, ScopeController scope)
        {
            _weaponSwitch = weaponSwitch;
            _scope = scope;
        }

        /// <summary>加载出的用户设置（GameBootstrap 初始化后取回，供 Start / 训练主循环使用）。</summary>
        public GameSettings Settings => _settings;

        public void Register()
        {
            // 加载用户设置（HUD 配置 / 灵敏度等共享数据源）
            // 2026-10-22：改用 ServiceRegistration 已注册的 GameSettings 单例——此前二次 LoadSettings()
            // 会产生分叉实例：整个 UI 写实例 A（训练前背包/劫匪人数），GadgetController 经
            // Resolve<GameSettings> 读实例 B（背包字段永远 -1）→ 局内永远发不出道具。
            _settings = _registry.TryResolve<GameSettings>(out var registeredSettings)
                ? registeredSettings
                : _registry.Resolve<IConfigLoader>().LoadSettings();
            _settings.EnsureHudDefaults();
            // 启动时即套用分辨率/全屏（否则 Unity 默认窗口化，Linux 下触发
            // "Gtk is reporting wrong mouse position" 且光标锁定可能失败）。
            _applyResolution(_settings);
            // 按存档恢复界面语言（G1：多语言）与字体套（须在创建视图前，保证首建即用所选字体）
            Localization.SetLanguage(_settings.Language);
            UITheme.PackId = _settings.UiFontPackId;
            // 语言-字体套联动：存档语言当前套显示不了时自动切（如韩文 UI → 韩文黑体套），
            // 并把联动结果写回存档字段（与下面非法 id 归一同一时机持久化）
            UITheme.EnsurePackSupports(_settings.Language);
            // 存档里非法/被联动改写的字体套 id 归一写回（Data 层 Sanitize 不引用 UI 程序集，
            // 故合法性归一在此处完成）
            if (UITheme.PackId != _settings.UiFontPackId) _settings.UiFontPackId = UITheme.PackId;

            // UIRoot（单一 Canvas + EventSystem，必须为根对象）
            var uiRootGo = new GameObject("UIRoot");
            var uiRoot = uiRootGo.AddComponent<UIRoot>();
            uiRoot.EnsureCanvas();
            // 将准星挂到 Canvas 下，确保 UGUI 正确布局与可见
            var crosshairObj = _registry.Resolve<ICrosshair>() as Crosshair;
            if (crosshairObj != null && uiRoot.CanvasRect != null)
                crosshairObj.transform.SetParent(uiRoot.CanvasRect, false);

            // 创建各视图
            var mainMenu = CreateView<MainMenuView>("MainMenuView");
            var trainingHud = CreateView<TrainingHUDView>("TrainingHUDView");
            var settings = CreateView<SettingsPanelView>("SettingsPanelView");
            var stats = CreateView<StatsPanelView>("StatsPanelView");   // 成绩中心（已合并自测评估）
            var planSelection = CreateView<PlanSelectionView>("PlanSelectionView");
            var about = CreateView<AboutView>("AboutView");
            var scenarioBrowser = CreateView<ScenarioBrowserView>("ScenarioBrowserView");
            var countdown = CreateView<CountdownView>("CountdownView");
            var loadout = CreateView<LoadoutView>("LoadoutView");

            // 视图导航器
            var navigator = new ViewNavigator();
            navigator.RegisterView("MainMenu", mainMenu);
            navigator.RegisterView("TrainingHUD", trainingHud);
            navigator.RegisterView("ScenarioBrowser", scenarioBrowser);
            navigator.RegisterView("Countdown", countdown);
            navigator.RegisterView("Loadout", loadout);

            var leaderboard = CreateView<LeaderboardView>("LeaderboardView");
            navigator.RegisterView("Leaderboard", leaderboard);

            var splash = CreateView<SplashView>("SplashView");
            var onboarding = CreateView<OnboardingView>("OnboardingView");
            navigator.RegisterView("Splash", splash);
            navigator.RegisterView("Onboarding", onboarding);

            // 训练 HUD 面板事件（暂停/恢复切换本体走 ESC：OnPausePressed → OnEscape；
            // 2026-10-18 移除顶栏暂停/退出按钮——对局中鼠标锁定点不到，退出走暂停/结算面板）
            trainingHud.OnResumeRequested += _trainingFlow.TogglePause;
            trainingHud.OnRestartRequested += _trainingFlow.RestartTraining;
            trainingHud.OnFinishRequested += _trainingFlow.FinishTraining;   // C9：主动结束本局并出结算
            trainingHud.OnQuitRequested += _trainingFlow.QuitToMenu;
            trainingHud.OnNextStepRequested += _trainingFlow.OnPlanStepAdvanceConfirmed;

            // 暂停内快捷灵敏度：即时生效并保存（训练中途微调，无需回主菜单进设置页）
            trainingHud.OnQuickSensitivityChanged += v =>
            {
                if (_settings == null) return;
                _settings.MouseSensitivity = v;
                _settings.MouseSensitivityY = v;
                ApplyInputSettings(_registry.Resolve<IInputService>(), _settings);
                _registry.Resolve<IConfigLoader>().SaveSettings(_settings);
            };
            trainingHud.OnOpenBrowserRequested += () => navigator.NavigateTo("ScenarioBrowser");
            // 应用 HUD 组件配置（开关 / 透明度）到对局 HUD
            trainingHud.ApplyHudConfig(_settings.HudComponents);
            navigator.RegisterView("Settings", settings);
            navigator.RegisterView("Stats", stats);
            stats.BindExporter(_registry.Resolve<IDataExportService>());

            // 训练计划选择
            navigator.RegisterView("PlanSelection", planSelection);
            planSelection.BindPlans(_registry.Resolve<IConfigLoader>().LoadAllPlans());
            // M2：推荐计划徽标随设置恢复（套用游戏预设后记录在 RecommendedPlanId）
            planSelection.BindRecommendedPlanId(_settings != null ? _settings.RecommendedPlanId : "");
            planSelection.OnSelectPlan += _trainingFlow.StartPlan;

            // 子页面"返回"统一走导航器 GoBack，避免只 Hide 导致黑屏
            settings.OnBackRequested += () => navigator.GoBack();
            stats.OnBackRequested += () =>
            {
                if (_cameFromResult)
                {
                    _cameFromResult = false;
                    navigator.GoBack();          // 退回 TrainingHUD（结算面板所在视图）
                    trainingHud.ReopenResult();  // 重新弹出结算面板（含"重新开始"），避免落到不可玩状态
                }
                else
                {
                    navigator.GoBack();
                }
            };
            planSelection.OnBackRequested += () => navigator.GoBack();

            // 关于页
            navigator.RegisterView("About", about);
            about.OnBackRequested += () => navigator.GoBack();

            // 帮助 / FAQ 页（短板 #19：三条高频误区在游戏内呈现）
            var help = CreateView<HelpView>("HelpView");
            navigator.RegisterView("Help", help);
            help.OnBackRequested += () => navigator.GoBack();

            // 设置页注入灵敏度换算服务
            settings.BindConverter(_registry.Resolve<ISensitivityConverter>());
            // 设置页注入准星服务，使"准星"分区改动即时生效
            settings.BindCrosshair(_registry.Resolve<ICrosshair>());
            // 2026-10-15：BindPersistence 注入已随"导出/导入设置"功能精简移除；
            // 设置持久化仍由 Boot 经 ConfigLoader 直读直写，语言包导入导出走 Localization 自身文件 IO。

            // 注册到 DI
            _registry.RegisterInstance<UIRoot>(uiRoot);
            _registry.RegisterInstance<IViewNavigator>(navigator);
            _registry.RegisterInstance<IMainMenuView>(mainMenu);
            _registry.RegisterInstance<ITrainingHUD>(trainingHud);
            _registry.RegisterInstance<ISettingsPanel>(settings);
            _registry.RegisterInstance<IStatsPanel>(stats);

            // 接线：主菜单按钮 → 进入场景浏览器（选关后再倒计时开局）
            mainMenu.OnStartTraining += () => navigator.NavigateTo("ScenarioBrowser");

            // ===== M2 按游戏预设联动：主菜单选择器（下拉选目标游戏 + 一键套用） =====
            // 下拉选中值存 GameSettings.TargetGameProfileId（持久层），Rebuild 后从设置回读，不依赖 UI 字段存活；
            // 套用走 GameProfileApplier（灵敏度经既有换算器反推 / FOV / 推荐计划 / 目标游戏 id），
            // 可手动覆盖：套用后玩家仍可改任意设置 / 换计划 / 选任意场景。
            mainMenu.BindGameProfile(GameProfileLibrary.All, _settings != null ? _settings.TargetGameProfileId : "");
            mainMenu.OnGameProfileSelected += gid =>
            {
                if (_settings == null) return;
                _settings.TargetGameProfileId = gid ?? "";
                // 选择即持久化：重启 / 语言切换重建 UI 后仍从设置回读
                _registry.Resolve<IConfigLoader>().SaveSettings(_settings);
                GameDebugger.Event("Boot", $"目标游戏选择: {(_settings.TargetGameProfileId.Length == 0 ? "不联动" : _settings.TargetGameProfileId)}");
            };
            mainMenu.OnApplyGameProfile += () =>
            {
                var s = _settings;
                if (s == null) return;
                if (string.IsNullOrEmpty(s.TargetGameProfileId) ||
                    !GameProfileLibrary.TryGet(s.TargetGameProfileId, out var profile))
                {
                    mainMenu.ShowApplyFeedback(Localization.Tr("套用失败：请先选择目标游戏"));
                    return;
                }
                GameProfileApplier.Apply(profile, s, _registry.Resolve<ISensitivityConverter>());
                _trainingFlow.SetSettings(s);   // 训练主循环持最新设置引用（进局场景叠加依据）
                _registry.Resolve<IConfigLoader>().SaveSettings(s);
                planSelection.BindRecommendedPlanId(s.RecommendedPlanId);   // 推荐徽标即时刷新（视图是注册时一次性绑定，不刷新则套用后看不到）
                ApplyInputSettings(_registry.Resolve<IInputService>(), s);
                _registry.Resolve<IFPSController>().SetFOV(s.FOV);
                mainMenu.ShowApplyFeedback(Localization.Tr(
                    "已套用 {0} 预设（灵敏度/FOV/计划/场景参数）", Localization.Tr(profile.DisplayName)));
                GameDebugger.Event("Boot", $"已套用游戏预设: {profile.GameId} fov={s.FOV} sens={s.MouseSensitivity:F2} plan={s.RecommendedPlanId}");
            };

            // 场景浏览器 → 倒计时 → 对局 HUD
            var sessionRepo = _registry.Resolve<ISessionRepository>();
            scenarioBrowser.BindScenarios(ScenarioLibrary.All, sessionRepo);
            // 注入设置：训练库内可调人质局劫匪人数（±步进写 GameSettings，变更即持久化）
            scenarioBrowser.BindSettings(_settings);
            scenarioBrowser.OnScenarioSettingsChanged += () =>
            {
                if (_settings != null) _registry.Resolve<IConfigLoader>().SaveSettings(_settings);
            };
            // 选完任务先进"配装（背包）"，确定后再倒计时开局
            scenarioBrowser.OnPlayScenario += sc =>
            {
                _pendingScenario = sc;
                loadout.SetReloadDuration(_settings != null ? _settings.ReloadSecOverride : 0f);
                loadout.Bind(_settings != null ? _settings.Loadout : LoadoutConfig.Default, sc);
                navigator.NavigateTo("Loadout");
            };
            scenarioBrowser.OnBackRequested += () => navigator.GoBack();

            // 配装：长枪槽 1/2 可选；确定后进入倒计时
            loadout.OnSlotChanged += (slot, weaponId) =>
            {
                if (_settings == null) return;
                if (slot == 0) _settings.Loadout.PrimaryId = weaponId;
                else if (slot == 1) _settings.Loadout.SecondaryId = weaponId;
                _registry.Resolve<IConfigLoader>().SaveSettings(_settings);
                loadout.Bind(_settings.Loadout, _pendingScenario);
                GameDebugger.Event("Boot", $"配装变更: 槽{slot} -> {weaponId}（已保存）");
            };
            loadout.OnConfirm += sc =>
            {
                if (sc != null)
                {
                    countdown.Begin(sc);
                    navigator.NavigateTo("Countdown");
                }
                else
                {
                    // 从主菜单进的配装（还没选任务）：确认后回训练库选任务
                    navigator.NavigateTo("ScenarioBrowser");
                }
            };
            loadout.OnBackRequested += () => navigator.GoBack();
            scenarioBrowser.OnOpenLeaderboard += mode =>
            {
                leaderboard.BindLeaderboard(mode, sessionRepo.GetByMode(mode));
                navigator.NavigateTo("Leaderboard");
            };
            countdown.OnCountdownFinished += sc => { _trainingFlow.StartTraining(sc); navigator.NavigateTo("TrainingHUD"); };
            // 取消倒计时：本意是回到训练库（倒计时之前隔着配装页），
            // 用两次 GoBack 跳过配装直接回到训练库，且不会把倒计时/配装压进返回栈
            // （若误用 NavigateTo("ScenarioBrowser")，会把当前页压栈，导致训练库再点"返回主菜单"落回倒计时）。
            countdown.OnCancel += () => { navigator.GoBack(); navigator.GoBack(); };
            // 本地排行是从训练库打开的子页，其"返回"就是回训练库：必须用 GoBack 而不是 NavigateTo。
            // 否则 NavigateTo 的"去重"会把已在栈里的训练库移除、反而把排行榜压栈，
            // 训练库再点"返回主菜单"就会错误地又显示回排行榜（表现为回不到主菜单）。
            leaderboard.OnBackRequested += () => navigator.GoBack();
            mainMenu.OnOpenSettings += () =>
            {
                var s = _registry.Resolve<IConfigLoader>().LoadSettings();
                settings.BindSettings(s);
                navigator.NavigateTo("Settings");
            };

            // ===== 标准化自测（v3）+ 成绩中心合并（v4）=====
            // 自测相关入口统一在成绩页（StatsPanelView）：开始自测 / 去练推荐 / 结果对比 / 诊断处方。
            var selfTest = _registry.Resolve<SelfTestController>();
            var selfTestRepo = _registry.Resolve<ISelfTestRepository>();
            var assessSvc = _registry.Resolve<ISelfAssessmentService>();
            // 刷新成绩中心：记录/趋势 + 历史多维画像 + 标准化自测对比 + 诊断处方（合并后统一进成绩页）
            System.Action refreshAssessment = () =>
            {
                var records = _registry.Resolve<ISessionRepository>().GetAll();
                stats.BindRecords(records);
                stats.BindTrend(records);
                var all = selfTestRepo.GetAll();
                var current = all.Count > 0 ? all[0] : null;      // GetAll 已按时间倒序（新的在前）
                // 三核心维度与综合得分取自最近一次自测（与右侧"自测综合 xx"同源），
                // 否则自测不入训练库、玩家测几次维度都不变（2026-10-14 用户实测）
                stats.BindProfile(assessSvc.GenerateReport(records, current));
                // 2026-10-18 部分成绩（中断退出落盘，Partial=true）不进正式对比流：
                // 其 Overall 口径是"已完成项目平均"，与完整局不可比——previous/best/count 只取完整局
                SelfTestRecord previous = null, best = null;
                int fullCount = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    var r = all[i];
                    if (r.Partial) continue;
                    fullCount++;
                    if (!ReferenceEquals(r, current) && previous == null) previous = r;
                    if (best == null || r.Overall > best.Overall) best = r;
                }
                // 有自测记录用其诊断；否则用历史画像最短维度的诊断（始终给玩家一个下一步方向）
                var advice = current != null ? assessSvc.Diagnose(current) : assessSvc.Diagnose(assessSvc.GenerateReport(records).Dimensions);
                stats.BindSelfTest(current, previous, best, fullCount, advice);
            };
            // 结算面板（对局 HUD）进成绩中心：与主菜单入口共用同一条 refreshAssessment——
            // 旧实现只绑记录/趋势，画像与自测区从未绑定，雷达图停留在 3 顶点空网格、
            // 无顶点标签、维度行空白（2026-10-18 用户反馈"一开始只有三个维度，要和结果一样显示全部维度"）
            trainingHud.OnOpenStatsRequested += () =>
            {
                _cameFromResult = true;   // 标记来自结算面板，统计页"返回"应回到结算（含"重新开始"）
                refreshAssessment();
                navigator.NavigateTo("Stats");
            };
            stats.OnStartSelfTest += () =>
            {
                selfTest.Start();
                // 切到对局 HUD 看六项目进度（HUD 场景名即"自测·XX（第 n/3 轮）"，每项目 3 轮×30 靶）；
                // 项目/轮间不弹结算，六项跑完 OnCompleted 会自动回成绩中心刷新结果。与"去练"路径一样
                // 必须显式导航，否则成绩中心页面留在最上层，自测在背后空跑（2026-10-15 用户实测）。
                navigator.NavigateTo("TrainingHUD");
            };
            stats.OnStartRecommended += modeId =>
            {
                // 处方开局：取场景库中该模式的第一条场景（保证与库内参数一致）
                TrainingScenario sc = null;
                foreach (var s in ScenarioLibrary.All)
                {
                    if (s.ModeId == modeId) { sc = s; break; }
                }
                if (sc == null)
                {
                    GameDebugger.Warn("Boot", $"处方推荐模式 '{modeId}' 在场景库中无对应场景，忽略");
                    return;
                }
                _trainingFlow.StartTraining(sc);
                navigator.NavigateTo("TrainingHUD");
            };
            // 成绩中心 → 本地排行榜：带当前模式筛选进入（全部 → GetAll；GetByMode 对 null/空返回空列表）。
            // 排行榜「返回」走 GoBack，会回到成绩中心。
            stats.OnOpenLeaderboard += modeId =>
            {
                var records = string.IsNullOrEmpty(modeId) ? sessionRepo.GetAll() : sessionRepo.GetByMode(modeId);
                leaderboard.BindLeaderboard(string.IsNullOrEmpty(modeId) ? "全部" : modeId, records);
                navigator.NavigateTo("Leaderboard");
            };
            selfTest.OnCompleted += _ =>
            {
                refreshAssessment();
                navigator.NavigateTo("Stats");   // 六项目跑完回成绩中心看结果（项目/轮间不弹结算）
            };

            mainMenu.OnOpenStats += () =>
            {
                refreshAssessment();   // 记录 + 趋势 + 多维画像 + 自测对比，统一刷新
                navigator.NavigateTo("Stats");
            };
            mainMenu.OnOpenPlans += () => navigator.NavigateTo("PlanSelection");
            mainMenu.OnOpenAbout += () => navigator.NavigateTo("About");
            mainMenu.OnOpenHelp += () => navigator.NavigateTo("Help");
            // 主菜单直接进配装（未选任务）：确认后回训练库
            mainMenu.OnOpenLoadout += () =>
            {
                _pendingScenario = null;
                loadout.SetReloadDuration(_settings != null ? _settings.ReloadSecOverride : 0f);
                loadout.Bind(_settings != null ? _settings.Loadout : LoadoutConfig.Default, null);
                navigator.NavigateTo("Loadout");
            };
            mainMenu.OnQuit += _quitApplication;

            // 新手引导：采集 DPI / 目标游戏 / 灵敏度（与设置页共用 GameSettings 数据源）
            onboarding.BindSettings(_settings);
            onboarding.BindConverter(_registry.Resolve<ISensitivityConverter>());
            onboarding.OnOnboardingComplete += s =>
            {
                _registry.Resolve<IConfigLoader>().SaveSettings(s);
                ApplyInputSettings(_registry.Resolve<IInputService>(), s);
                PlayerPrefs.SetInt("FPS_Training.Onboarded", 1);
                PlayerPrefs.Save();
                splash.Hide();
                navigator.NavigateTo("MainMenu");
            };
            onboarding.OnSkip += () =>
            {
                PlayerPrefs.SetInt("FPS_Training.Onboarded", 1);
                PlayerPrefs.Save();
                splash.Hide();
                navigator.NavigateTo("MainMenu");
            };

            // 启动闪屏：加载过渡后分流到「引导」或「大厅」
            splash.OnSplashDone += () =>
            {
                splash.Hide();
                if (PlayerPrefs.GetInt("FPS_Training.Onboarded", 0) == 0)
                    navigator.NavigateTo("Onboarding");
                else
                    navigator.NavigateTo("MainMenu");
            };

            _registry.RegisterInstance<ISplashView>(splash);
            _registry.RegisterInstance<IOnboardingView>(onboarding);
            _registry.RegisterInstance<ILeaderboardView>(leaderboard);

            // 设置面板：应用设置
            settings.OnSettingsChanged += s =>
            {
                // 同步内存中的设置对象（普通改动与导入都走这里），避免后续分辨率等应用基于旧对象
                _settings = s;
                // 2026-10-22：「恢复默认/导入」会整体替换实例——注册表同步覆盖注册（WARN 属预期），
                // 并回绑场景浏览器（背包/劫匪人数写新实例）；GadgetController 经 _trainingFlow.SetSettings 传播
                if (!ReferenceEquals(_registry.Resolve<GameSettings>(), s))
                    _registry.RegisterInstance<GameSettings>(s);
                scenarioBrowser.BindSettings(s);
                _weaponSwitch.SetSettings(s);
                _scope.SetSettings(s);
                _trainingFlow.SetSettings(s);
                // 语言/字体套变更即时生效（设置页改动会改 s.Language / s.UiFontPackId 并触发本回调；
                // 字体套版本自增后各视图在 Show 时懒重建，设置页自身立即 Rebuild）
                Localization.SetLanguage(s.Language);
                UITheme.PackId = s.UiFontPackId;
                UITheme.EnsurePackSupports(s.Language);   // 语言-字体套联动（覆盖非设置页的语言变更路径）
                _registry.Resolve<IConfigLoader>().SaveSettings(s);
                ApplyInputSettings(_registry.Resolve<IInputService>(), s);
                _registry.Resolve<IFPSController>().SetFOV(s.FOV);
                _scope.InitScopes();   // 倍镜列表/基础 FOV 随设置刷新（开镜状态重置为腰射）
                _registry.Resolve<IAudioService>().SetMasterVolume(s.MasterVolume);
                _applyResolution(s);
                // HUD 组件配置改动即时应用（_hud 在 WireTrainingLoop 后才就绪，这里从注册表取最新实例）
                var hud = _registry.Resolve<ITrainingHUD>();
                hud?.ApplyHudConfig(s.HudComponents);
                _weaponSwitch.ApplyAmmoPolicy();   // 换弹时长/备弹改动即时下发
                // 手雷自伤开关（设置页改动即时生效，下一颗玩家手雷即按新口径判定）
                _registry.Resolve<IThrowableSystem>().SelfDamageEnabled = s != null && s.GrenadeSelfDamage;
                // 配装卡片上的"换弹 X.Xs"同步为生效值（设置改动后重开配装页不会再看到旧秒数）
                loadout.SetReloadDuration(s != null ? s.ReloadSecOverride : 0f);
                // 靶体外观（颜色 / 尺寸倍率）：对下一局生成的靶生效
                _registry.Resolve<ITargetSpawner>().SetAppearance(s.TargetColor, s.TargetSizeScale);
                // 人物皮肤（靶体人形）：对下一局生成的靶生效；default/未知 id 回落内置程序化外观
                _registry.Resolve<ITargetSpawner>().SetCharacterSkin(SkinStore.Default.GetOrDefault(s.ActiveCharacterSkinId));
                // 武器皮肤（第一人称视图模型）：即时应用；default/未知 id 回落占位枪模
                _registry.Resolve<IWeaponService>().SetActiveWeaponSkin(SkinStore.Default.GetOrDefault(s.ActiveWeaponSkinId));
                // 生成方向预告开关即时下发（HUD 覆盖层组件，随设置变化立即显隐；未创建时静默跳过）
                if (SpawnDirectionIndicator.Current != null)
                    SpawnDirectionIndicator.Current.SetEnabled(s.ShowSpawnHint);
            };

            // 清空历史记录：成绩中心清库后立即重算，并同步刷新记录/趋势/画像
            System.Action clearAllRecords = () =>
            {
                var repo = _registry.Resolve<ISessionRepository>();
                repo.Clear();
                var fresh = repo.GetAll();
                refreshAssessment();   // 清零训练记录后：重算历史画像/趋势；标准化自测结果独立存档，对比区自动隐藏
                stats.BindRecords(fresh);
                stats.BindTrend(fresh);
            };
            stats.OnClearRequested += clearAllRecords;

            // 默认显示主菜单（其下叠加启动闪屏，闪屏结束后分流到引导或大厅）
            navigator.NavigateTo("MainMenu");
            splash.Begin();

            SetupUiClickLog(navigator);   // 开发期点击埋点，实现见 UIRegistrationController.Wiring.cs
        }

    }
}
