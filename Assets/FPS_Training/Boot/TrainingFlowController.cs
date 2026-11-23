using System;
using System.Collections.Generic;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core;
using FPS_Training.Core.Time;
using FPS_Training.Data;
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
using FPS_Training.UI;
using FPS_Training.UI.Views;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FPS_Training.Boot
{
    /// <summary>
    /// 训练流程控制器（从 GameBootstrap 拆出）。
    /// 承载「一局训练的生命周期编排」：开局 / 暂停恢复 / Esc 返回 / 重开 / 退出到菜单 /
    /// 会话结束结算 / 训练计划（串场）推进。GameBootstrap 只保留组合根与每帧主循环。
    /// 本文件为主文件：字段、Init、死亡缓冲/复活与暂停恢复/Esc/重开/主动结束/退出流程；
    /// 开局管线在 TrainingFlowController.SessionStart.cs，会话结束结算在 TrainingFlowController.SessionEnd.cs，
    /// 训练计划串场在 TrainingFlowController.Plan.cs。
    /// 依赖均在服务就绪后由 GameBootstrap.Initialize 经 Init(...) 注入；
    /// _navigator/_audio/_planRunner/_configLoader 由本控制器自行从注册表解析（DI 单例，与启动器同实例）。
    /// </summary>
    public partial class TrainingFlowController
    {
        private IServiceRegistry _registry;
        private ITrainingSession _session;
        private ScopeController _scope;
        private IFPSController _controller;
        private WeaponSwitchController _weaponSwitch;
        private IWeaponService _weapon;
        private ITrainingHUD _hud;
        private GameSettings _settings;
        private ICrosshair _crosshairSvc;
        private IInputService _input;
        private ITimeService _time;
        private IViewNavigator _navigator;
        private ITrainingPlanRunner _planRunner;
        private IConfigLoader _configLoader;
        private IAudioService _audio;
        private EnvironmentField _env;
        private Transform _ownerTransform;

        // 训练流程状态（原 GameBootstrap 的会话级字段，随流程簇一并迁入）
        private bool _paused;
        private bool _suppressResult;
        /// <summary>
        /// 外部流程要求抑制结算面板（标准化自测用）：自测是连续三段，段与段之间会话结束
        /// **不该弹结算**，只有整轮跑完才回自测页。由 SelfTestController 在开始/结束时置位。
        /// </summary>
        public bool SuppressResultExternal { get; set; }
        private bool _inPlan;
        private string _currentModeId;
        private TrainingScenario _currentScenario;

        public void Init(
            IServiceRegistry registry,
            ScopeController scope,
            WeaponSwitchController weaponSwitch,
            GameSettings settings,
            EnvironmentField env,
            Transform ownerTransform)
        {
            _registry = registry;
            _scope = scope;
            _weaponSwitch = weaponSwitch;
            _settings = settings;
            _env = env;
            _ownerTransform = ownerTransform;
            // 以下服务从注册表解析（DI 单例，与 GameBootstrap 持有的是同一实例）
            _session = registry.Resolve<ITrainingSession>();
            _controller = registry.Resolve<IFPSController>();
            _weapon = registry.Resolve<IWeaponService>();
            _hud = registry.Resolve<ITrainingHUD>();
            _crosshairSvc = registry.Resolve<ICrosshair>();
            _input = registry.Resolve<IInputService>();
            _time = registry.Resolve<ITimeService>();
            _navigator = registry.Resolve<IViewNavigator>();
            _planRunner = registry.Resolve<ITrainingPlanRunner>();
            _configLoader = registry.Resolve<IConfigLoader>();
            _audio = registry.Resolve<IAudioService>();
            // 玩家阵亡立即结束对局：此前 OnDeath 无任何订阅者，hp=0 后仍可继续射击，
            // 必须等 5 分钟到时才由 ComprehensiveOutcomeEvaluator 判负，缺少即时失败反馈。
            // Init 在进程内只调用一次，无需重复订阅防护。
            registry.Resolve<IPlayerHealth>().OnDeath += OnPlayerDeath;
        }

        // 2026-10-12 死亡缓冲：阵亡后不立即 End()——旧实现同帧 End→ShowResult，结算面板把
        // 死亡反馈（红屏 0.85s 淡出 / HP 归零 / 重击飘字）整个盖住（用户报"闪红还没结束、
        // 血条还没清零就弹结算"）。缓冲期内会话保持运行 → TrainingLoopController 继续
        // 每帧推 HUD（血条动画清到 0/100），反馈播完再弹结算。
        private const float DeathFeedbackSeconds = 1.8f;
        private bool _deathPending;
        private float _deathTimer;

        /// <summary>
        /// 玩家生命值归零：先进入死亡缓冲（{DeathFeedbackSeconds}s），让红屏淡出/血条清零/飘字播完，
        /// 再结束会话走常规结算（综合模式由 ComprehensiveOutcomeEvaluator 按 hp=0 判 Defeat）。
        /// 计划串场中阵亡则中止整个计划，避免 OnSessionEnded 自动推进到下一节而掩盖失败。
        /// </summary>
        private void OnPlayerDeath()
        {
            GameDebugger.Section($"玩家阵亡（hp=0）-> 进入 {DeathFeedbackSeconds}s 死亡缓冲（红屏淡出/血条清零后再弹结算）");
            if (_session == null || !_session.IsRunning || _deathPending) return;
            // B7 命数/复活：Survival 类且仍有命数 -> 消耗一条命并复活续局（不进入结算）
            if (_session.Mode != null && _session.Mode.TryConsumeRevive())
            {
                RevivePlayer(_session.Mode.LivesRemaining);
                return;
            }
            if (_inPlan)
            {
                _planRunner.Abort();
                _inPlan = false;
            }
            _deathPending = true;
            _deathTimer = DeathFeedbackSeconds;
            _session?.Mode?.NotifyPlayerDeath();   // P0：通知模式玩家阵亡（置 Outcome 标记，不立即结束，保留死亡缓冲）
        }

        /// <summary>
        /// B7 复活：Survival 类消耗一条命后续局 —— 回满血 + 回出生点 + 清场
        /// （清场后由 Tick 的维持/生成逻辑自动补回靶体，无需手动重开）。
        /// 注：v1 复活期间不暂停计时（该项为用户待定项，待实机反馈后再定）。
        /// </summary>
        private void RevivePlayer(int livesLeft)
        {
            GameDebugger.Section($"复活：Survival 消耗一条命 -> 回满血 + 回出生点 + 清场（剩余命数={livesLeft}）");
            _registry.Resolve<IPlayerHealth>()?.Reset();
            _controller?.Teleport(new Vector3(0f, 0.9f, 0f), Quaternion.identity);   // 与 StartTraining 同一出生点
            if (_registry.IsRegistered<ITargetSpawner>()) _registry.Resolve<ITargetSpawner>()?.DespawnAll();
        }

        /// <summary>死亡缓冲倒计时（由 TrainingLoopController 每帧泵入，须在 IsRunning 门控之前）。
        /// 到点后真正结束对局弹结算；期间会话自然到时结束的话此处幂等跳过。</summary>
        public void TickDeathPause(float deltaTime)
        {
            if (!_deathPending) return;
            // D4（2026-10-21）：暂停时不推进死亡缓冲。本泵由 TrainingLoopController 在会话门控
            // **之前**每帧调用（缓冲期内会话仍算"运行"，故不能移到门控之后，否则缓冲永远不推进）；
            // 不看暂停位的话，玩家在死亡缓冲内按 Esc 暂停后，缓冲会在暂停菜单背后照常倒数
            // 并弹出结算面板，盖住暂停菜单。
            if (_paused) return;
            _deathTimer -= deltaTime;
            if (_deathTimer <= 0f)
            {
                _deathPending = false;
                GameDebugger.Section($"死亡缓冲结束（{DeathFeedbackSeconds}s）-> End() 弹结算");
                if (_session != null && _session.IsRunning) _session.End();
            }
        }

        /// <summary>设置变更时同步给本控制器（_settings 为按需加载对象，需随回调刷新引用）</summary>
        public void SetSettings(GameSettings s)
        {
            _settings = s;
            // 2026-10-22：设置页「恢复默认/导入」会整体替换实例——同步给 GadgetController，
            // 否则其 Bind 时缓存的旧实例永远读不到新背包数量（训练前背包分叉修复配套）。
            // Init 之前 _registry 尚未注入，此时无会话、无需传播。
            if (_registry != null && _registry.TryResolve<GadgetController>(out var gadget))
                gadget.SetSettings(s);
        }

        /// <summary>当前是否处于暂停态（供 HUD / 调试 / 烟雾测试观测）</summary>
        public bool IsPaused => _paused;

        /// <summary>
        /// 暂停标志的唯一写入口：<c>_paused</c> 与"世界冻结"开关 <see cref="GamePause"/> 必须同起同落。
        /// 只改其中一个会出两类事故：
        /// ① 清了 _paused 却没解冻世界 → 场上靶体/车辆在恢复后仍一动不动（世界冻结残留）；
        /// ② 解冻了世界却仍显示暂停菜单 → 玩家看着暂停界面被继续攻击。
        /// </summary>
        private void SetPausedState(bool paused)
        {
            _paused = paused;
            GamePause.SetPaused(paused);
        }

        /// <summary>是否有正在运行的训练会话（失焦自动暂停的门控条件）。</summary>
        public bool HasRunningSession => _session != null && _session.IsRunning;

        /// <summary>
        /// 暂停 / 恢复切换（Esc 与 HUD 暂停按钮共用）。
        /// 公开以便烟雾测试验证"暂停后能恢复"，避免暂停死锁类缺陷（暂停时若无法恢复即卡死）。
        /// </summary>
        public void TogglePause()
        {
            Debug.Log($"[FPS_Training][Bootstrap] TogglePause 调用: sessionRunning={_session != null && _session.IsRunning}, 当前暂停={_paused}");
            GameDebugger.Event("Boot", $"TogglePause 调用: sessionRunning={_session != null && _session.IsRunning}, 当前暂停={_paused}");
            if (_session == null || !_session.IsRunning) return;
            SetPausedState(!_paused);
            if (_paused)
            {
                _time.Pause();
                _crosshairSvc?.Hide();
                _input?.SetLockState(false);   // 解锁鼠标，便于操作暂停菜单
                // 打开暂停菜单时，把当前灵敏度同步到面板内的快捷滑块
                _hud?.BindQuickSensitivity(_settings != null ? _settings.MouseSensitivity : 1f);
                GameDebugger.Phase("Boot", "=> 已暂停：时间服务 Pause、准星隐藏、鼠标解锁（暂停期间移动/射击均被跳过，按 Esc 或『继续』恢复）");
            }
            else
            {
                _time.Resume();
                // D3（2026-10-21）：原无 ?.，准星服务缺席时抛异常 → 「点了继续仍暂停 + 鼠标没重锁」
                // （异常打断了后续 _input.SetLockState(true)）。与暂停分支 :202 的 ?.Hide() 口径一致。
                _crosshairSvc?.Show();
                _input?.SetLockState(true);
                GameDebugger.Phase("Boot", "=> 已恢复：时间服务 Resume、准星显示、鼠标锁定（移动/射击恢复响应）");
            }
            _hud?.SetPaused(_paused);
        }

        /// <summary>
        /// Esc 统一处理（键盘"返回"）：
        /// - 训练中（含暂停态）：切换暂停，与原 TogglePause 行为一致（解锁鼠标 + 弹暂停菜单）；
        /// - 菜单 / 子页面：逐级返回上一层（主菜单下不处理，避免无谓切换）。
        /// 解决"子页面只能点返回按钮、按 Esc 无反应"导致的被困感（G2）。
        /// </summary>
        public void OnEscape()
        {
            // 训练中：维持原暂停/恢复语义
            if (_session != null && _session.IsRunning)
            {
                GameDebugger.Event("Boot", "Esc: 会话运行中 -> TogglePause()");
                TogglePause();
                return;
            }
            // 菜单/子页面：Esc 返回上一层
            if (_navigator != null && _navigator.CurrentViewId != "MainMenu")
            {
                GameDebugger.Event("Boot", $"Esc: 菜单态当前页='{_navigator.CurrentViewId}' -> GoBack()");
                _navigator.GoBack();
            }
            else
            {
                GameDebugger.Trace("Boot", $"Esc: 主菜单/无导航，忽略（nav={_navigator != null} view={_navigator?.CurrentViewId ?? "null"}）", true);
            }
        }

        /// <summary>
        /// 重新开始当前训练模式
        /// </summary>
        public void RestartTraining()
        {
            GameDebugger.Section($"[RestartTraining] 初始化: mode={_currentModeId} 当前暂停={_paused} 运行={_session != null && _session.IsRunning} inPlan={_inPlan} 玩家将先传送回出生点再重建场地");
            if (_session == null || string.IsNullOrEmpty(_currentModeId)) return;
            if (_paused)
            {
                SetPausedState(false);
                _time?.Resume();
            }
            _hud?.SetPaused(false);
            if (_session.IsRunning)
            {
                _suppressResult = true;
                _session.End();
            }
            StartTraining(_currentScenario ?? MakeFallbackScenario(_currentModeId));
        }

        /// <summary>
        /// C9 主动结束并出结果：与 QuitToMenu（抑制结算、直接退出）区分——
        /// 走正常 End() 流程弹出结算面板，结果标记为 Abandoned（提前结束）。
        /// 解决"训练中想提前看成绩只能退出、而退出又不给结算"的缺口。
        /// </summary>
        public void FinishTraining()
        {
            GameDebugger.Section("主动结束 FinishTraining -> 走常规结算（OutcomeState=Abandoned）");
            if (_session == null || !_session.IsRunning)
            {
                GameDebugger.Event("Boot", "FinishTraining: 无运行中会话，忽略");
                return;
            }
            if (_paused)   // 暂停态主动结束：先恢复时间服务/输入锁，避免结算后计时仍冻结、鼠标解锁错位
            {
                SetPausedState(false);
                _time?.Resume();
                _hud?.SetPaused(false);
                _input?.SetLockState(true);
            }
            if (_inPlan)   // 计划串场中主动结束 = 放弃整个计划
            {
                _planRunner.Abort();
                _inPlan = false;
            }
            _session.Mode?.NotifyAbandon();
            _suppressResult = false;   // 关键：不抑制，正常弹结算
            _session.End();
        }

        public void QuitToMenu()
        {
            GameDebugger.Phase("Boot", $"退出到菜单 QuitToMenu: inPlan={_inPlan} sessionRunning={_session != null && _session.IsRunning} paused={_paused}");
            // 暂停态退出必须恢复时间服务：SetPausedState 只清 _paused/GamePause（世界冻结），
            // 不会解 ITimeService 的 Pause——残留到下一局会让 HUD 计时停摆、Timed 局永不结束。
            // （RestartTraining/FinishTraining 均已有此处理，此处补齐遗漏。）
            if (_paused)
            {
                SetPausedState(false);
                _time?.Resume();
            }
            if (_inPlan)
            {
                _planRunner.Abort();
                _inPlan = false;
            }
            // 2026-10-18：自测进行中必须先停编排再结束会话——否则 session.End() 触发的
            // OnSessionEnded 会把本轮采集后强开下一轮（退出被"绑架"到新一局），后续任意
            // StartTraining 再走"强停→End→强开"链就嵌套递归了。先 Abort 落盘部分成绩并
            // 置 _running=false，随后的 session.End() 才会被自测的轮次守卫安全跳过。
            var selfTest = _registry != null ? _registry.Resolve<SelfTestController>() : null;
            if (selfTest != null && selfTest.IsRunning) selfTest.Abort();
            if (_session != null && _session.IsRunning)
            {
                _suppressResult = true;
                _session.End();
            }
            _env?.Clear();
            _input?.SetLockState(false);
            SetPausedState(false);
            _hud?.SetPaused(false);
            _navigator?.NavigateTo("MainMenu");
        }
    }
}
