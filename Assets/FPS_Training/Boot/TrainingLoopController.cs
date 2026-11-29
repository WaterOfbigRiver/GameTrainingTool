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
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Aim;
using FPS_Training.Training.Environment;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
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
    /// 训练主循环控制器：承接 GameBootstrap.Update 的每帧逻辑
    /// 输入 → 移动/视角 → 射击 → 会话推进 → HUD 刷新，并把调试快照 / TickFlush 一并收口。
    /// 服务从注册表解析（与 Initialize 内 WireTrainingLoop 解析的是同一批实例），
    /// 运行期控制器（Scope / CombatFeedback / TrainingFlow / WeaponSwitch）由外部注入。
    /// </summary>
    public class TrainingLoopController
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern void WebFullscreen_InstallShortcut();
#endif

        private readonly IServiceRegistry _registry;
        private readonly ScopeController _scope;
        private readonly CombatFeedbackController _combatFeedback;
        private readonly TrainingFlowController _trainingFlow;
        private readonly WeaponSwitchController _weaponSwitch;

        // 每帧主循环所需的服务（自行解析，避免每帧 Resolve；与 WireTrainingLoop 解析的是同一批实例）
        private IInputService _input;
        private IFPSController _controller;
        private ITrainingSession _session;
        private IWeaponService _weapon;
        private ITargetSpawner _spawner;
        private ITimeService _time;
        private ITrainingHUD _hud;
        // 上一次下发到 HUD 的姿态（缓存，避免每帧重复写文本）
        private FPS_Training.Core.Character.Stance? _lastStanceLabel;
        private IViewNavigator _navigator;
        private ICrosshair _crosshairSvc;
        private IScoringSystem _scoring;
        private IAimSampleCollector _aimCollector;   // M3：细粒度瞄准采样（单例，TrainingSession 管生命周期）
        private IPlayerHealth _playerHealth;
        // 2026-10-20 战术对抗：手雷/烟雾弹 与 拾取物（每帧由本循环驱动，暂停时不调即冻结）
        private IThrowableSystem _throwables;
        private IPickupSystem _pickups;
        private GadgetController _gadget;
        /// <summary>标准化自测控制器（由 GameBootstrap 注入；仅在自测进行中做段内采样）。</summary>
        public SelfTestController SelfTest { get; set; }

        // 调试：每秒会话汇总计时（训练后回看日志不必逐帧翻）+ "暂停中给了移动输入"的节流计时
        private float _summaryTimer;
        private float _lastPausedMoveWarn = -10f;

        public TrainingLoopController(
            IServiceRegistry registry,
            ScopeController scope,
            CombatFeedbackController combatFeedback,
            TrainingFlowController trainingFlow,
            WeaponSwitchController weaponSwitch)
        {
            _registry = registry;
            _scope = scope;
            _combatFeedback = combatFeedback;
            _trainingFlow = trainingFlow;
            _weaponSwitch = weaponSwitch;
            // 解析每帧主循环所需的服务（与 Initialize 内 WireTrainingLoop 解析的是同一批实例）
            _input = registry.Resolve<IInputService>();
            _controller = registry.Resolve<IFPSController>();
            _session = registry.Resolve<ITrainingSession>();
            _weapon = registry.Resolve<IWeaponService>();
            _spawner = registry.Resolve<ITargetSpawner>();
            _time = registry.Resolve<ITimeService>();
            _hud = registry.Resolve<ITrainingHUD>();
            _navigator = registry.Resolve<IViewNavigator>();
            _crosshairSvc = registry.Resolve<ICrosshair>();
            _scoring = registry.Resolve<IScoringSystem>();
            _aimCollector = registry.Resolve<IAimSampleCollector>();
            _playerHealth = registry.Resolve<IPlayerHealth>();
            // 战术系统缺席（注册表未装配）时留 null：下文 Tick 一律用 ?. 调用，不阻塞既有训练主链
            _throwables = registry.IsRegistered<IThrowableSystem>() ? registry.Resolve<IThrowableSystem>() : null;
            _pickups = registry.IsRegistered<IPickupSystem>() ? registry.Resolve<IPickupSystem>() : null;
            // 玩家道具控制器：到这里 ITrainingHUD 才注册完，此刻才具备完整依赖
            if (registry.IsRegistered<GadgetController>())
            {
                _gadget = registry.Resolve<GadgetController>();
                _gadget.Bind(_throwables, _input, _hud, _controller, _pickups, _playerHealth, registry.Resolve<GameSettings>(),
                    registry.IsRegistered<IWeaponService>() ? registry.Resolve<IWeaponService>() : null);
            }
            // F11「现场快照」：把当前关键状态一次性写进日志。排障时按一下即留下完整现场切片，
            // 无需在几千行 TRACE 里翻找（控制器与进程同生命周期，注册一次即可）。
            GameDebugger.OnSnapshotRequest += DumpSnapshot;
#if UNITY_WEBGL && !UNITY_EDITOR
            WebFullscreen_InstallShortcut();
#endif
        }

        /// <summary>
        /// T6（2026-10-21）：对称清理——构造里注册的静态事件订阅在此退订。
        /// 此前只挂不摘：重复进出 Play Mode 或重建控制器时，旧实例的 <c>DumpSnapshot</c>
        /// 仍会被 F11 快照调用（现场打印两遍，或指向已销毁对象）。由 GameBootstrap.OnDestroy 调用。
        /// </summary>
        public void Dispose()
        {
            GameDebugger.OnSnapshotRequest -= DumpSnapshot;
        }

        /// <summary>每帧训练主循环：输入 → 移动/视角 → 射击 → 会话推进 → HUD 刷新</summary>
        public void Tick()
        {
            if (_input == null) return;
            // 调试热键优先轮询（F8 开关 / F9 每帧 / F10 标记）
            GameDebugger.PollHotkeys();
            _input.Tick();
            // 2026-10-12 死亡缓冲泵：阵亡后延迟 1.8s 再弹结算（红屏淡出/血条清零播完）。
            // 必须在下方 IsRunning 门控之前推进——缓冲期内会话仍运行故门控可过，
            // 但泵放门控前语义最稳（即使未来门控调整也不受影响）。
            _trainingFlow?.TickDeathPause(Time.deltaTime);
            // TRACE 静音门控（方案 A）：非会话阶段（主菜单/结算）挂机时不再刷"无输入帧"的节流 TRACE。
            // 输入帧照打、训练中节流行为不变；菜单期的输入与流程仍可从 [Input] 输入帧 / EVENT / F11 快照排查。
            GameDebugger.TraceIdleFrames = _session != null && _session.IsRunning;
            // 倍镜（右键循环切换）：仅训练中、未暂停时响应右键；FOV/灵敏度/HUD 每帧套用。
            // 2026-10-11 修正：持刀（近战）时右键是"近战触发键"（IsMeleePressed 同为右键边沿），
            // 若这里不排除近战武器，一次右键会同时挥砍 + 切倍镜（键位冲突）。
            bool meleeEquipped = _weapon != null && _weapon.CurrentWeapon != null && _weapon.CurrentWeapon.IsMelee;
            if (_session != null && _session.IsRunning && !_trainingFlow.IsPaused && _input.IsAimingPressed && !meleeEquipped)
                _scope.CycleScope();
            // 持刀时强制退出倍镜：从步枪切到匕首时若倍镜仍处于开镜，会残留 FOV 缩放与暗角。
            if (meleeEquipped && _scope.IsAiming)
            {
                _scope.Reset();
                GameDebugger.Event("Boot", "持刀：已强制退出倍镜（右键归近战触发键专用）");
            }
            _scope.ApplyScopeVisuals();
            // 开镜放大时同步放大准星，使其相对目标保持合适大小（未开镜恢复 1x）
            if (_crosshairSvc != null)
                _crosshairSvc.SetScopeScale(_scope.IsAiming ? Mathf.Max(1f, _scope.CurrentMagnification) : 1f);
            // 同步倍率到武器服务：弹道抖动/散布角按倍率反向缩放，使屏幕上弹着三角不变（误差不放大）
            _weapon?.SetMagnification(_scope.IsAiming ? Mathf.Max(1f, _scope.CurrentMagnification) : 1f);
            _combatFeedback.Recycle();
            // WebGL 的 Alt+Enter 由 .jslib 在 keydown 同步请求 Fullscreen API，避免丢失用户激活。
#if !UNITY_WEBGL
            // Alt+Enter：全屏 ⇄ 窗口（暂停时也可用，解决全屏退不出来）
            if (UnityEngine.Input.GetKeyDown(KeyCode.Return) &&
                (UnityEngine.Input.GetKey(KeyCode.LeftAlt) || UnityEngine.Input.GetKey(KeyCode.RightAlt)))
            {
                bool fs = !Screen.fullScreen;
                Screen.fullScreen = fs;
                GameDebugger.Event("Boot", $"Alt+Enter 切换全屏 -> {fs}");
            }
#endif
            // 移动 / 视角始终可用：菜单下也能自由走动预览；但暂停时锁定（避免暂停菜单背后仍在移动）。
            // 匕首突进劈砍：鼠标全程自由瞄准（不再锁镜头、不再用手势决定方向）；
            // 突进方向由移动键（WASD）或正前决定，触发由"近战触发键"（默认右键）边沿，见下方近战分支。
            Vector2 rawLook = _input.LookDelta;
            var look = rawLook;                 // 视角增量始终来自鼠标（近战也不锁镜头）
            if (_controller != null && !_trainingFlow.IsPaused)
                _controller.TickMovement(_input.MoveAxis, look, _input.IsJumping, _input.IsCrouchPressed, _input.IsPronePressed, _input.IsSprintHeld);
            // 「按了 WASD 却不动」的高频原因之一：暂停中 TickMovement 被整段跳过（设计如此，
            // 防止暂停菜单背后角色还在走）。这里显式提示，避免被误判成输入失效。
            else if (_trainingFlow != null && _trainingFlow.IsPaused && _input.MoveAxis.sqrMagnitude > 1e-8f)
            {
                float nowT = UnityEngine.Time.time;
                if (nowT - _lastPausedMoveWarn > 2f)
                {
                    _lastPausedMoveWarn = nowT;
                    GameDebugger.Warn("Boot", "检测到移动键输入，但当前处于【暂停】态：暂停时移动被跳过（设计如此）。恢复对局（Esc 或继续按钮）后即生效");
                }
            }

            // 姿态标识实时同步到 HUD：蹲/趴此前没有任何视觉反馈，玩家只能靠猜当前状态。
            // 只在姿态真正变化时下发，避免每帧重复写文本。
            if (_controller != null && _hud != null)
            {
                var st = _controller.CurrentStance;
                if (!_lastStanceLabel.HasValue || _lastStanceLabel.Value != st)
                {
                    _lastStanceLabel = st;
                    _hud.SetStance(st == FPS_Training.Core.Character.Stance.Crouch ? Localization.Tr("姿态: 蹲")
                        : st == FPS_Training.Core.Character.Stance.Prone ? Localization.Tr("姿态: 趴") : Localization.Tr("姿态: 站"));
                }
            }

            // 全局逐帧快照（移动执行之后）：一页看清"界面状态 / 鼠标锁定 / 玩家位姿 / 相机位姿 /
            // 视角增量 / 移动轴 / 开火"。与同帧 [Input]/[Move] 日志按帧号串联，是排查
            // "鼠标移动↔空间移动"关系的主入口。
            if (_controller != null)
            {
                var ct = _controller.CameraTransform;
                var pt = ct.parent != null ? ct.parent : ct; // CameraRig（local 位姿为零，世界位姿 == 玩家 GO）
                var lookRaw = _input.LookDelta;
                var move = _input.MoveAxis;
                bool firingNow = _input.IsFiring;
                bool hasInput = lookRaw.sqrMagnitude > 1e-8f || move.sqrMagnitude > 1e-8f || firingNow || _input.IsJumping;
                // X1（2026-10-21）：关闭调试时不再构造这条逐帧大字符串（多次插值 + Fmt + 查表）。
                // 旧写法即便 Enabled=false，实参也在调用点先拼好才进 Trace 早退——等于关了仍在每帧分配。
                if (GameDebugger.Enabled)
                    GameDebugger.Trace("Game",
                        $"view={_navigator?.CurrentViewId ?? "?"} running={_session != null && _session.IsRunning} paused={_trainingFlow.IsPaused} "
                        + $"cursor={Cursor.lockState}/{(Cursor.visible ? "可见" : "隐藏")} | "
                        + $"playerPos={GameDebugger.Fmt(pt.position)} euler={pt.eulerAngles:F2} | "
                        + $"camPos={GameDebugger.Fmt(ct.position)} camFwd={GameDebugger.Fmt(ct.forward)} | "
                        + $"look={GameDebugger.Fmt(lookRaw)} move={GameDebugger.Fmt(move)} fire={firingNow} "
                        + $"targets={_spawner?.ActiveCount.ToString() ?? "-"} time={_time?.ElapsedSeconds.ToString("F1") ?? "-"}s",
                        hasInput);
            }

            // 敌人 AI 的思考开关：只跟"会话是否运行"绑定（暂停由各 brain 自己的 GamePause 门控负责）。
            // 放在会话门控之前：结算/菜单阶段也要能被关掉，否则上一局的敌人会继续包抄到菜单里。
            EnemyDirector.Active = _session != null && _session.IsRunning;

            // 仅训练会话运行中、未暂停时才处理射击 / 会话推进 / HUD 刷新
            if (_session == null || !_session.IsRunning || _trainingFlow.IsPaused) { GameDebugger.TickFlush(); return; }

            // 细粒度瞄准采样（M3）：look 为本帧视角增量（与 TickMovement 同源同帧），
            // dt 无效由采集器内部跳过；暂停/菜单帧不走此处（上面的 return 门控）
            _aimCollector?.Record(Time.deltaTime, look);

            if (_weapon != null)
            {
                _weapon.SetFiring(_input.IsFiring);
                _weapon.Tick(Time.deltaTime);
                // 弹药/换弹实时推送到 HUD（近战武器显示 0/0）
                _hud?.SetAmmo(_weapon.AmmoInMag, _weapon.MagCapacity, _weapon.ReserveAmmo);
                _hud?.SetReloading(_weapon.IsReloading, _weapon.ReloadProgress01);
                // 近战（匕首）：用进度条显示挥砍冷却就绪度 + 连击段数
                // D2（2026-10-21）：与同函数 meleeEquipped / :248 / :272 的口径一致补判空——
                // CurrentWeapon 为 null（武器服务未装配或切换中间态）时，此处是全函数唯一的
                // 未判空解引用点，会直接把整条 Tick 打断（HUD 停更 + 会话不推进）。
                if (_weapon.CurrentWeapon != null && _weapon.CurrentWeapon.IsMelee)
                {
                    _hud?.SetMeleeCooldown(true, _weapon.MeleeCooldown01);
                    _hud?.SetMeleeCombo(_weapon.MeleeComboIndex);
                }
            }
            _weaponSwitch.HandleWeaponSwitch();
            // 换弹键走设置绑定（默认 R，可在设置里改成 F/E/G/X），不再硬编码 KeyCode.R
            if (_input.IsReloadPressed) _weapon?.Reload();

            // 2026-10-14：近战触发键只在"确实持近战武器"时占用本帧输入。
            // 旧写法不论持什么武器，只要按下该键就进本分支空转，导致下方 else if (IsFiring) 被跳过——
            // 而该键默认是右键、右键同时又是开镜键（IsAimingPressed 同为右键边沿），
            // 于是"按下右键开镜的那一帧"必然丢一次扳机：连发少一发、半自动同帧左键被吞。
            if (_input.IsMeleePressed && meleeEquipped)
            {
                // 匕首突进劈砍：由"近战触发键"（默认右键）边沿触发；方向取自移动键（WASD）/ 正前，
                // 鼠标全程自由瞄准（不再锁镜头、不再用手势）。一次按下=一次挥砍，连击由武器冷却/连击窗口控制。
                // 注意：装配异常只跳过本分支，绝不 return —— 否则当帧 _session.Tick/HUD 刷新被吞，对局冻结。
                if (_weapon == null)
                {
                    Debug.LogError("[FPS_Training] Update: _weapon 为 null（IWeaponService 未注册），跳过近战");
                }
                else if (_weapon.CurrentWeapon != null && _weapon.CurrentWeapon.IsMelee)
                {
                    var mv = _input.MoveAxis;
                    Vector2 slashDir = mv.sqrMagnitude > 1e-6f ? Quantize8(mv) : Vector2.zero;
                    bool meleeOk = _weapon.TryMeleeDir(out var mhit, slashDir);
                    if (meleeOk)
                    {
                        var cam = _controller != null ? _controller.CameraTransform : null;
                        _combatFeedback.SpawnHitMarker(mhit, cam);
                        // 2026-10-12 去掉青色刀光（"笔球"）——用户原话"不需要看到笔球"。
                        // 划痕视觉由 ImpactDecalSystem.ShowSlash 在命中物体上画三角形，
                        // 不再在相机前生成 0.45x1.4m 的青色挥砍动画。
                        // Vector3 worldDir = cam != null ? ProjectSlashDir(cam, slashDir) : Vector3.forward;
                        // _combatFeedback.SpawnMeleeSlash(cam, worldDir);
                    }
                }
                // 非近战武器：近战触发键不触发开火（枪械仍只由左键开火），此处忽略。
            }
            else if (_input.IsFiring)
            {
                if (_weapon == null)
                {
                    Debug.LogError("[FPS_Training] Update: _weapon 为 null（IWeaponService 未注册），跳过开火");
                }
                else if (_weapon.CurrentWeapon != null && _weapon.CurrentWeapon.IsMelee)
                {
                    // 持刀时左键不再触发任何开火（已由近战触发键接管）
                }
                else
                {
                    // 换弹中扣扳机 = 打断换弹（真实 FPS 手感，也避免"换弹中白嫖满弹"）
                    if (_weapon.IsReloading) _weapon.CancelReload();
                    var cam = _controller != null ? _controller.CameraTransform : null;
                    if (cam == null) Debug.LogError("[FPS_Training] Update: CameraTransform 为 null，跳过开火");
                    else FireOnce(cam);
                }
            }
            else
            {
                if (_crosshairSvc != null) _crosshairSvc.SetSpread(0f);
            }

            _session.Tick(Time.deltaTime);
            // 玩家战术道具：投掷键 + 冷却 + HUD（必须早于战术系统推进，
            // 否则本帧投出的手雷要等下一帧才开始飞，手感上有一帧延迟）
            _gadget?.Tick(Time.deltaTime);
            // 战术对抗系统：手雷飞行/引爆 + 烟雾膨胀 + 拾取判定。
            // 放在会话推进之后：手雷炸死的靶要在本帧的回收/补靶节奏之前结算完。
            // 且二者只在"会话运行且未暂停"时被推进 —— 暂停时手雷会定格（Rigidbody 方案做不到这点）。
            _throwables?.Tick(Time.deltaTime);
            _pickups?.Tick(Time.deltaTime);
            var score = _scoring.GetScore();
            _hud.UpdateScore(score);
            _hud.UpdateTimer(_time.ElapsedSeconds);
            if (_spawner != null)
            {
                // 自测局"剩余"显示 5/10（30_1）：活靶/场上最大同场（该项目第几轮、每轮 30 靶）；
                // 普通训练局维持"活靶/总配额"（2026-10-18 自测六项目版）
                if (SelfTest != null && SelfTest.IsRunning)
                    _hud.UpdateRemainingSelfTest(_spawner.ActiveCount, SelfTest.CurrentMaxTargets, SelfTest.RoundTag);
                else
                {
                    // F1：分子默认用瞬时活靶；模式覆写 DisplayDeployedCount（>=0）时改用已投放数（如 Flick 配额口径）
                    int remainingNumerator = (_session.Mode != null && _session.Mode.DisplayDeployedCount >= 0)
                        ? _session.Mode.DisplayDeployedCount
                        : _spawner.ActiveCount;
                    _hud.UpdateRemaining(remainingNumerator, _session.Mode?.TotalQuota ?? 0);
                }
            }
            _hud.UpdateCombo(score.Combo);
            SelfTest?.TickSelfTest(Time.deltaTime);   // 标准化自测：稳定项目按 5s 窗口采样区间命中率（仅自测进行中有动作）
            // Goal 类目标进度提示（如"目标 击杀 12/30"）；非目标类返回空串 -> HUD 隐藏该行
            if (_session.Mode != null) _hud?.SetGoalProgress(_session.Mode.GoalProgressText());
            // 玩家生命值（被攻击型靶扣减）：实时推送到 HUD 血条
            if (_playerHealth != null) _hud.SetPlayerHealth(_playerHealth.Hp, _playerHealth.MaxHp);
            // 每秒一条会话汇总：训练后回看日志时，无需逐帧翻 TRACE 也能看到全程趋势与异常计数
            _summaryTimer += Time.deltaTime;
            if (_summaryTimer >= 1f)
            {
                _summaryTimer = 0f;
                LogSessionSummary(score);
            }
            GameDebugger.TickFlush();
        }



        /// <summary>每秒会话汇总：命中率 / 连击 / 反应 / 靶数 / 血量 / 异常计数一行看完。
        /// 训练后回看日志时不必逐帧翻 TRACE，也能看到全程趋势与"哪一秒开始不对"。</summary>
        private void LogSessionSummary(TrainingScore score)
        {
            var hp = _playerHealth != null ? _playerHealth.Hp.ToString("F0") + "/" + _playerHealth.MaxHp.ToString("F0") : "-";
            var pos = _controller != null ? GameDebugger.Fmt(_controller.CameraTransform.position) : "-";
            var acc = (score.Accuracy * 100f).ToString("F1");
            var tSec = _time != null ? _time.ElapsedSeconds.ToString("F1") : "-";
            GameDebugger.Event("Summary",
                $"t={tSec}s | 命中 {score.Hits}/{score.TotalShots} 命中率={acc}% 连击={score.Combo} 最高={score.MaxCombo} "
                + $"击杀={score.Kills} 反应={score.AvgReactionMs.ToString("F0")}ms 得分={score.Score} | "
                + $"靶数={(_spawner != null ? _spawner.ActiveCount.ToString() : "-")} hp={hp} "
                + $"姿态={(_controller != null ? _controller.CurrentStance.ToString() : "-")} pos={pos} | "
                + $"累计 ERROR={GameDebugger.ErrorCount} WARN={GameDebugger.WarnCount}");
        }

        /// <summary>F11「现场快照」：一次性输出排查所需的全部关键状态（比逐帧 TRACE 更聚焦）。
        /// 遇上"跑到一半不对劲"时按 F11，日志里就留下一份完整切片。</summary>
        private void DumpSnapshot()
        {
            var score = _scoring != null ? _scoring.GetScore() : TrainingScore.Zero;
            var ct = _controller != null ? _controller.CameraTransform : null;
            var pos = ct != null ? GameDebugger.Fmt(ct.position) : "-";
            var fwd = ct != null ? GameDebugger.Fmt(ct.forward) : "-";
            var move = _input != null ? GameDebugger.Fmt(_input.MoveAxis) : "-";
            var look = _input != null ? GameDebugger.Fmt(_input.LookDelta) : "-";
            var weapon = _weapon != null && _weapon.CurrentWeapon != null ? _weapon.CurrentWeapon.DisplayName : "-";
            var ammo = _weapon != null ? _weapon.AmmoInMag + "/" + _weapon.ReserveAmmo : "-";
            var ch = Crosshair.Current;
            var inputImpl = _input as InputService;
            GameDebugger.Event("Snapshot",
                $"界面={(_navigator != null ? _navigator.CurrentViewId : "?")} 会话运行={(_session != null && _session.IsRunning)} "
                + $"暂停={(_trainingFlow != null && _trainingFlow.IsPaused)} | 光标={Cursor.lockState} 聚焦={Application.isFocused} | "
                + $"准星={(ch != null ? $"α={ch.Alpha:F1} 激活={ch.gameObject.activeInHierarchy}" : "-")} | "
                + $"玩家 pos={pos} 朝向={fwd} 姿态={(_controller != null ? _controller.CurrentStance.ToString() : "-")} | "
                + $"输入 移动轴={move} 视角增量={look} 开火={(_input != null && _input.IsFiring)} | "
                + $"输入诊断={(inputImpl != null ? inputImpl.DiagLine : "-")} | "
                + $"{(inputImpl != null ? inputImpl.LookStatsLine() : "-")} | "
                + $"武器={weapon} 弹匣/备弹={ammo} | 靶数={(_spawner != null ? _spawner.ActiveCount.ToString() : "-")} "
                + $"时间={(_time != null ? _time.ElapsedSeconds.ToString("F1") : "-")}s | "
                + $"计分 命中 {score.Hits}/{score.TotalShots} 命中率={(score.Accuracy * 100f).ToString("F1")}% "
                + $"连击={score.Combo}/{score.MaxCombo} 击杀={score.Kills} | "
                + $"累计 ERROR={GameDebugger.ErrorCount} WARN={GameDebugger.WarnCount} | 日志={GameDebugger.LogPath}");
        }

        /// <summary>把屏幕空间滑动向量量化到 8 个方向（y 向上），返回单位方向</summary>
        private static Vector2 Quantize8(Vector2 v)
        {
            if (v.sqrMagnitude < 1e-6f) return Vector2.zero;
            float ang = Mathf.Atan2(v.y, v.x);
            float step = Mathf.PI / 4f;                                       // 45°
            float q = Mathf.Round(ang / step) * step;
            return new Vector2(Mathf.Cos(q), Mathf.Sin(q));
        }

        /// <summary>把屏幕空间挥砍方向投影到世界水平面（用于挥砍射线与刀光朝向）</summary>
        private static Vector3 ProjectSlashDir(Transform cam, Vector2 d)
        {
            if (cam == null) return Vector3.forward;
            var flatFwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            var flatRight = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            return (flatRight * d.x + flatFwd * d.y).normalized;
        }

        /// <summary>
        /// 单帧开火：走到这里说明"确实打出了一发"，据此刷新准星扩散与落点标记。
        /// （半自动/点射/全自动的节奏判定都在 WeaponService.TryFire 内部。）
        /// </summary>
        private void FireOnce(Transform cam)
        {
            if (_weapon == null || cam == null) return;
            if (_weapon.TryFire(out var hit))
            {
                // 准星扩散反映当前武器有效扩散（度→像素近似）。
                // 2026-10-14：上限 40 会让机枪/霰弹等大散布武器恒定顶格（张开反馈失效、看不出变化），
                // 放宽到 60——机枪约 45px、霰弹约 53px，仍留有余量不越界。
                if (_crosshairSvc != null)
                    _crosshairSvc.SetSpread(Mathf.Clamp(_weapon.EffectiveSpreadDeg * 8f, 1f, 60f));
                _combatFeedback.SpawnHitMarker(hit, cam);
            }
        }
    }
}
