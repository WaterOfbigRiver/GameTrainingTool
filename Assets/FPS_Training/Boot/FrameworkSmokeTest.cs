using System.Collections.Generic;
using FPS_Training.Boot;
using FPS_Training.Core.Character;
using FPS_Training.Debugging;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using FPS_Training.UI;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 框架烟雾测试
    /// 验证 6 层模块可通过 DI 容器正确解析与拼接
    /// 挂载到启动场景，运行后查看 Console 输出
    /// </summary>
    public partial class FrameworkSmokeTest : MonoBehaviour
    {
        private GameBootstrap _bootstrap;
        // BatchTest 经反射读取这两个字段并入总失败数（门禁假绿的修复点，勿改名/改类型）
        private int _passed;
        private int _failed;

        // 逐条结果（收尾时按 #序号/总数 写进测试日志，供事后定位；Console 侧仍实时打印）
        private struct SmokeCase
        {
            public int Seq;
            public string Name;
            public bool Ok;
            public double Ms;
            public string Detail;
        }
        private readonly List<SmokeCase> _cases = new List<SmokeCase>();
        private readonly System.Diagnostics.Stopwatch _clock = new System.Diagnostics.Stopwatch();

        /// <summary>仅批处理测试显式置 true 才自跑：防止场景残留实例在每次 Play 后台抢跑
        /// （生成测试靶触发生成方向楔形、抢导航，2026-10-15 用户实测"主页出现 3 个橙色箭头"）。</summary>
        public bool AutoRun;

        private void Start()
        {
            if (!AutoRun) return;   // 场景残留/误挂载时不自跑；BatchTest 经反射手动 Invoke RunAllTests，不受此守卫影响
            _bootstrap = FindObjectOfType<GameBootstrap>();
            if (_bootstrap == null)
            {
                Debug.LogError("[SmokeTest] 未找到 GameBootstrap，请先在场景中挂载。");
                return;
            }

            // 确保 bootstrap 已初始化：正常由 GameBootstrap.Awake 完成；
            // 若注册表未就绪（编辑器特殊场景 / Awake 未触发 / 程序集未重编译）则补调用一次，
            // 避免在未就绪时跑出 46 项级联"未注册服务"误报掩盖真实问题。
            if (!EnsureInitialized()) return;

            RunAllTests();
        }

        /// <summary>
        /// 确认 bootstrap 已完成服务注册。未就绪时补调用 Initialize()（幂等），
        /// 失败则只报一条清晰错误并返回 false，由调用方跳过后续 46 项测试。
        /// </summary>
        private bool EnsureInitialized()
        {
            if (_bootstrap.Registry != null && _bootstrap.Registry.IsRegistered<IShootingService>())
                return true;
            try
            {
                _bootstrap.Initialize();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[SmokeTest] GameBootstrap 初始化失败，烟雾测试无法进行: {e}");
                return false;
            }
            return _bootstrap.Registry != null && _bootstrap.Registry.IsRegistered<IShootingService>();
        }

        private void RunAllTests()
        {
            _passed = 0;
            _failed = 0;
            _cases.Clear();
            _clock.Restart();
            TestRunLog.Init("smoke");

            Debug.Log("========== FPS_Training 框架烟雾测试开始 ==========");

            // Data 层
            Test("Data: GameSettings 仓库", () => _bootstrap.GetService<IRepository<GameSettings>>() != null);
            Test("Data: ISessionRepository", () => _bootstrap.GetService<ISessionRepository>() != null);
            Test("Data: IConfigLoader", () => _bootstrap.GetService<IConfigLoader>() != null);
            Test("Data: 预制训练计划≥3", () => _bootstrap.GetService<IConfigLoader>().LoadAllPlans().Count >= 3);

            // Core 层
            Test("Core: IInputService", () => _bootstrap.GetService<IInputService>() != null);
            Test("Core: IShootingService", () => _bootstrap.GetService<IShootingService>() != null);
            Test("Core: ITimeService", () => _bootstrap.GetService<ITimeService>() != null);
            Test("Core: IFPSController", () => _bootstrap.GetService<IFPSController>() != null);
            Test("Core: ICrosshair", () => _bootstrap.GetService<ICrosshair>() != null);
            Test("Core: IAudioService", () => _bootstrap.GetService<IAudioService>() != null);

            // Training 层
            Test("Training: ITargetPool", () => _bootstrap.GetService<ITargetPool>() != null);
            Test("Training: ITargetSpawner", () => _bootstrap.GetService<ITargetSpawner>() != null);
            Test("Training: IScoringSystem", () => _bootstrap.GetService<IScoringSystem>() != null);
            Test("Training: ITrainingSession", () => _bootstrap.GetService<ITrainingSession>() != null);
            Test("Training: StaticTargetMode", () => _bootstrap.GetService<StaticTargetMode>() != null);
            Test("Training: FlickTargetMode", () => _bootstrap.GetService<FlickTargetMode>() != null);
            Test("Training: TrackTargetMode", () => _bootstrap.GetService<TrackTargetMode>() != null);
            Test("Training: LongRangeTrackMode", () => _bootstrap.GetService<LongRangeTrackMode>() != null);

            // Features 层
            Test("Features: ISensitivityConverter", () => _bootstrap.GetService<ISensitivityConverter>() != null);
            Test("Features: ITrainingPlanRunner", () => _bootstrap.GetService<ITrainingPlanRunner>() != null);
            Test("Features: ISelfAssessmentService", () => _bootstrap.GetService<ISelfAssessmentService>() != null);
            Test("Features: IDataExportService", () => _bootstrap.GetService<IDataExportService>() != null);

            // Boot 层
            Test("Boot: ISceneLoader", () => _bootstrap.GetService<ISceneLoader>() != null);

            // UI 层
            Test("UI: UIRoot", () => _bootstrap.GetService<UIRoot>() != null);
            Test("UI: IViewNavigator", () => _bootstrap.GetService<FPS_Training.UI.Views.IViewNavigator>() != null);
            Test("UI: IMainMenuView", () => _bootstrap.GetService<FPS_Training.UI.Views.IMainMenuView>() != null);
            Test("UI: ITrainingHUD", () => _bootstrap.GetService<FPS_Training.UI.Views.ITrainingHUD>() != null);
            Test("UI: ISettingsPanel", () => _bootstrap.GetService<FPS_Training.UI.Views.ISettingsPanel>() != null);
            Test("UI: IStatsPanel", () => _bootstrap.GetService<FPS_Training.UI.Views.IStatsPanel>() != null);

            // 功能验证（非空测试）
            Test("功能: 灵敏度换算 cs2→valorant", () =>
            {
                var conv = _bootstrap.GetService<ISensitivityConverter>();
                var from = new SensitivityProfile("cs2", 2.0f, 800);
                var result = conv.Convert(from, "valorant");
                return result > 0;
            });

            Test("功能: 自测报告含免责声明", () =>
            {
                var svc = _bootstrap.GetService<ISelfAssessmentService>();
                var report = svc.GenerateReport(new List<SessionRecord>());
                return !string.IsNullOrEmpty(report.Disclaimer) &&
                       report.Disclaimer.Contains("仅供训练参考");
            });

            Test("功能: 训练会话可启动静态靶模式", () =>
            {
                var session = _bootstrap.GetService<ITrainingSession>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                session.Start(mode, TrainingModeConfig.Default);
                var running = session.IsRunning;
                session.End();
                return running;
            });

            // ===== 真实玩法链路验证（此前 35 项仅验证框架装配，未覆盖开火/命中/补靶）=====
            Test("功能: 训练会话启动后存在活跃靶体", () =>
            {
                var spawner = _bootstrap.GetService<ITargetSpawner>();
                var session = _bootstrap.GetService<ITrainingSession>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                try
                {
                    session.Start(mode, TrainingModeConfig.Default);
                    return spawner.ActiveCount > 0;
                }
                finally
                {
                    session.End();
                }
            });

            Test("功能: 击杀后自动补靶（P0 修复：避免靶场半程空场）", () =>
            {
                var spawner = _bootstrap.GetService<ITargetSpawner>();
                var session = _bootstrap.GetService<ITrainingSession>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                try
                {
                    session.Start(mode, TrainingModeConfig.Default);
                    var before = spawner.ActiveCount;
                    spawner.DespawnAll();           // 模拟靶体被全部击杀
                    session.Tick(0.1f);             // 触发 MaintainTargetCount 补靶
                    var after = spawner.ActiveCount;
                    return before > 0 && after > 0;
                }
                finally
                {
                    session.End();
                }
            });

            // 连击追踪：命中累加、落空清零、再命中重新计数（直接驱动 IScoringSystem，无需物理开火）
            Test("功能: 计分连击追踪（命中累加/落空清零）", () =>
            {
                var scoring = _bootstrap.GetService<IScoringSystem>();
                scoring.Reset();
                scoring.RegisterHit(null, default);
                scoring.RegisterHit(null, default);
                var afterTwo = scoring.GetScore().Combo;
                scoring.RegisterMiss();
                var afterMiss = scoring.GetScore().Combo;
                scoring.RegisterHit(null, default);
                var afterRestart = scoring.GetScore().Combo;
                return afterTwo == 2 && afterMiss == 0 && afterRestart == 1;
            });

            // 真实开火链路端到端：世界放靶 → 玩家传送到靶前 → 开火 → 断言命中且计分累加。
            // 必须走 TryFire：武器服务自身的 OnHit 才会触发，而 TrainingSession 订阅的正是它；
            // 兼容方法 Fire() 委托给内层 ShootingService，不触发武器服务 OnHit，故不计分。
            Test("功能: 真实开火→命中→计分（端到端全流程）", () =>
            {
                var spawner = _bootstrap.GetService<ITargetSpawner>();
                var session = _bootstrap.GetService<ITrainingSession>();
                var scoring = _bootstrap.GetService<IScoringSystem>();
                var weapon = _bootstrap.GetService<IWeaponService>();
                var controller = _bootstrap.GetService<IFPSController>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                try
                {
                    session.Start(mode, TrainingModeConfig.Default);

                    // 清掉随机靶，改放一个位置可控的靶（抬高 y 以避开掩体/地面遮挡）
                    spawner.DespawnAll();
                    var target = spawner.SpawnNext();
                    if (target == null)
                    {
                        Debug.LogWarning("[SmokeTest] 靶池未取到靶体，端到端开火用例无法判定");
                        return false;
                    }
                    var targetPos = new Vector3(0f, 2.5f, 25f);
                    target.Spawn(targetPos, 1.5f, 0f);   // 半径≈0.75，静止不动

                    // 玩家站到靶前 4m
                    var eye = targetPos + new Vector3(0f, 0f, -4f);
                    // 朝向：用玩家 GO 的 rotation 对准靶心（而非 CameraRig.LookAt）。
                    // 相机不翻转：相机视线方向 == 玩家 GO 的 forward == cam.forward；
                    // WeaponService.ComputeDirection 取 cam.rotation*Vector3.forward == 玩家 forward，
                    // 故只要玩家 forward 指向靶心，子弹必沿视线命中——与相机眼高/靶高错位解耦。
                    var aimDir = (targetPos - eye);
                    aimDir.y = 0f;
                    if (aimDir.sqrMagnitude < 1e-6f) aimDir = Vector3.forward;
                    var playerRot = Quaternion.LookRotation(aimDir.normalized, Vector3.up);
                    controller.Teleport(eye, playerRot);

                    scoring.Reset();
                    weapon.SetFiring(false);   // 构造"按下边沿"（半自动武器只在该沿出一发）
                    weapon.SetFiring(true);
                    var fired = weapon.TryFire(out var hit);
                    var hitCount = scoring.GetScore().Hits;
                    var pass = fired && hit.IsHit && hitCount >= 1;

                    // 诊断：端到端开火链路若失败，打印全部分量子条件，避免"只看到汇总 FAIL"无法定位。
                    if (!pass)
                    {
                        Debug.LogWarning(
                            $"[SmokeTest][开火链路诊断] pass={pass} fired={fired} hit.IsHit={hit.IsHit} " +
                            $"WasBlocked={hit.WasBlocked} Hits={hitCount} " +
                            $"camPos={controller.CameraTransform.position} " +
                            $"camRot={controller.CameraTransform.rotation.eulerAngles} " +
                            $"camForward={controller.CameraTransform.forward} " +
                            $"targetPos={targetPos} targetActive={target.IsActive} " +
                            $"hitPoint={(hit.IsHit ? hit.HitPoint.ToString() : "-")}");
                    }

                    if (!fired) Debug.LogWarning("[SmokeTest] TryFire 未发射（射速冷却/换弹中/弹药耗尽）");
                    else if (!hit.IsHit) Debug.LogWarning($"[SmokeTest] 开火未命中：被掩体挡={hit.WasBlocked}");

                    return pass;
                }
                finally
                {
                    weapon.SetFiring(false);
                    session.End();
                    spawner.DespawnAll();
                }
            });

            // 暂停 → 恢复健壮性：暂停后必须能恢复且对局继续运行（避免"暂停即卡死"类缺陷）。
            // 参考同类项目教训：暂停态若无法恢复，玩家只能强杀进程。
            Test("功能: 暂停后可恢复且对局继续（暂停健壮性）", () =>
            {
                var session = _bootstrap.GetService<ITrainingSession>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                try
                {
                    session.Start(mode, TrainingModeConfig.Default);
                    _bootstrap.TogglePause();
                    var paused = _bootstrap.IsPaused;
                    _bootstrap.TogglePause();          // 再次切换即恢复
                    var resumed = !_bootstrap.IsPaused;
                    return paused && resumed && session.IsRunning;
                }
                finally
                {
                    if (_bootstrap.IsPaused) _bootstrap.TogglePause();
                    session.End();
                }
            });

            // 反应靶模式（P3-2）：启动后应自动瞬现单靶、超时回收（记 miss）、tick 不报错、可正常结束。
            // 反应时由计分系统按"生成→命中"自动统计，本用例不射击，只验证瞬现/回收闭环与模式可运行。
            Test("功能: 反应靶模式可启动并自动瞬现/回收靶体", () =>
            {
                var session = _bootstrap.GetService<ITrainingSession>();
                var spawner = _bootstrap.GetService<ITargetSpawner>();
                var scoring = _bootstrap.GetService<IScoringSystem>();
                var mode = _bootstrap.GetService<ReactionTargetMode>();
                try
                {
                    scoring.Reset();
                    session.Start(mode, TrainingModeConfig.Default);
                    // 推进约 6s（0.05s/帧），越过开局冷却后应多次瞬现并被超时回收
                    for (int i = 0; i < 120; i++) session.Tick(0.05f);
                    // 无射击时，TotalShots 由超时 miss 累加 → 证明靶体确实被生成并回收
                    var total = scoring.GetScore().TotalShots;
                    // 注意：session.Result 仅在 End() 后才赋值，运行期读 ModeId 为 null；
                    // 故此处用模式实例的 ModeId 判定（End() 前的 Result 是默认值）。
                    return mode.ModeId == "reflex" && total >= 1;
                }
                finally
                {
                    session.End();
                    spawner.DespawnAll();
                }
            });

            RunCombatAndMovementTests();   // 武器 · 弹药 · 背包 / 身法闭环 P1~P4 / UI 功能验证（已拆到 FrameworkSmokeTest.Cases.cs）

            Debug.Log($"========== 测试完成: 通过 {_passed}, 失败 {_failed} ==========");

            // 收尾：把逐条结果按 #序号/总数 写进测试日志（Console 已实时打过，这里是事后取证用的完整清单）
            _clock.Stop();
            var total = _cases.Count;
            foreach (var c in _cases)
            {
                var seq = $"#{c.Seq}/{total}";
                if (c.Ok) TestRunLog.Case(seq, c.Name, true, c.Ms);
                else if (c.Detail != null && c.Detail.StartsWith("EX:", System.StringComparison.Ordinal))
                    TestRunLog.Error(seq, c.Name, new System.Exception(c.Detail.Substring(3)), c.Ms);
                else TestRunLog.Case(seq, c.Name, false, c.Ms, c.Detail);
            }
            var summary = $"框架烟雾测试：通过 {_passed} / 失败 {_failed}（共 {total} 条，用时 {_clock.Elapsed.TotalSeconds:F2}s）";
            // 用 Phase 而非 Shutdown：本方法常被 BatchTest 嵌套调用，
            // 若这里就关文件，上层的装配/开火条目会全部丢失（上层负责最终 Shutdown）。
            TestRunLog.Phase(summary);

            if (_failed == 0)
            {
                Debug.Log("[SmokeTest] ✅ 全部通过，框架可正常拼接运行。");
            }
            else
            {
                // 失败清单直接打在结尾：命令行下不必向上翻几百行找 [FAIL]
                var names = new System.Text.StringBuilder();
                foreach (var c in _cases)
                    if (!c.Ok) names.Append($"\n  [{c.Seq}] {c.Name}{(string.IsNullOrEmpty(c.Detail) ? "" : " — " + c.Detail)}");
                Debug.LogError($"[SmokeTest] ❌ 有 {_failed} 项失败：{names}");
            }
        }

        /// <summary>
        /// 通过按键切换把控制器带到目标姿态。UpdateStance 规则：蹲键 Stand↔Crouch（趴下时按蹲先回 Crouch），
        /// 趴键 Stand↔Prone。零 moveAxis 故不产生水平位移，仅走姿态机。
        /// </summary>
        private void ForceStance(IFPSController c, Stance target)
        {
            for (int i = 0; i < 4 && c.CurrentStance != target; i++)
            {
                if (target == Stance.Crouch)
                    c.TickMovement(Vector2.zero, Vector2.zero, false, true, false, false);
                else if (target == Stance.Prone)
                    c.TickMovement(Vector2.zero, Vector2.zero, false, false, true, false);
                else if (c.CurrentStance == Stance.Crouch)
                    c.TickMovement(Vector2.zero, Vector2.zero, false, true, false, false);
                else if (c.CurrentStance == Stance.Prone)
                    c.TickMovement(Vector2.zero, Vector2.zero, false, false, true, false);
                else break;
            }
        }

        private void Test(string name, System.Func<bool> test)
        {
            int seq = _cases.Count + 1;
            // 单条用例另起一个 Stopwatch：总计时 _clock 全程不停（否则会把用例耗时排除在外，
            // 收尾的"用时"就变成"用例之外的耗时"，实测曾显示 0.00s）。
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                bool ok = test();
                sw.Stop();
                if (ok)
                {
                    _passed++;
                    // 耗时打印：>50ms 的用例会拖慢门禁，值得在日志里可见（曾经只看 Console 无从对比）
                    Debug.Log($"  [PASS] #{seq} {name}（{sw.Elapsed.TotalMilliseconds:F1} ms）");
                    _cases.Add(new SmokeCase { Seq = seq, Name = name, Ok = true, Ms = sw.Elapsed.TotalMilliseconds });
                }
                else
                {
                    _failed++;
                    // 2026-10-17：失败由 Warning 升为 Error。此前只打 Warning，
                    // 走查与 CI 的"grep ERROR / ERROR=0"判绿口径抓不到失败项（红灯被藏在黄字里）。
                    Debug.LogError($"  [FAIL] #{seq} {name}（{sw.Elapsed.TotalMilliseconds:F1} ms）");
                    _cases.Add(new SmokeCase { Seq = seq, Name = name, Ok = false, Ms = sw.Elapsed.TotalMilliseconds,
                                               Detail = "断言不满足（用例返回 false；具体判据见该用例代码注释）" });
                }
            }
            catch (System.Exception e)
            {
                sw.Stop();
                _failed++;
                // 打印完整异常（含堆栈）：只打 Message 时"NullReferenceException"无法定位来源，
                // 命令行自检（BatchTest/TestHarness）没有 Console，只能靠日志定位。
                Debug.LogError($"  [ERROR] #{seq} {name}: {e}");
                _cases.Add(new SmokeCase { Seq = seq, Name = name, Ok = false, Ms = sw.Elapsed.TotalMilliseconds,
                                           Detail = "EX:" + e });
            }
        }
    }
}
