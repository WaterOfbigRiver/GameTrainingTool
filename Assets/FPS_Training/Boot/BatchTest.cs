using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using FPS_Training.Core.Audio;
using FPS_Training.Debugging;
// Stopwatch 需要 System.Diagnostics，而 Debug 要用 UnityEngine 的（避免 CS0104 歧义）
using Debug = UnityEngine.Debug;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Time;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Data.Persistence;
using FPS_Training.Training.Scoring;
using FPS_Training.UI;
using FPS_Training.UI.Views;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 命令行全面自检入口（无需进 Play 模式）。
    /// 用法：
    ///   Unity -batchmode -nographics -quit \
    ///     -executeMethod FPS_Training.Boot.BatchTest.TestEntry
    /// 直接在编辑器上下文构造 GameBootstrap 并调用 Initialize()，
    /// 运行框架烟雾测试 + 校验 WireTrainingLoop 所有字段装配 + 直接调用一次 Fire。
    /// 任一检查失败则抛出异常，使 Unity 以非零退出码结束（便于 CI 检测）。
    ///
    /// 日志（2026-10-17 细化）：分段耗时 + 逐项 PASS/FAIL + 结尾失败清单，
    /// 并落盘 <c>persistentDataPath/FPS_Training_batchtest_时间戳.log</c>。
    /// 此前只有一行"字段装配失败项 = N"，N>0 时还得回到几百行 Console 里找是哪一项。
    /// </summary>
    public static class BatchTest
    {
        public static void TestEntry()
        {
            int failed = 0;
            var failures = new List<string>();          // 失败项清单（收尾一次性打出）
            var sw = new Stopwatch();
            TestRunLog.Init("batchtest");
            sw.Start();
            try
            {
                var go = new GameObject("BatchTestBootstrap");
                var bootstrap = go.AddComponent<GameBootstrap>();
                bootstrap.Initialize();

                // EditMode 下 MonoBehaviour.Awake 不会自动触发，手动初始化各视图以模拟 Play 流程
                InitViewsForEditMode(bootstrap);

                // 1) 运行现有框架烟雾测试（30+ 项服务解析 + 关键功能）
                TestRunLog.Step("1) 框架烟雾测试");
                var smokeType = typeof(FrameworkSmokeTest);
                var smoke = go.AddComponent<FrameworkSmokeTest>();
                smoke.AutoRun = true;   // Play 模式批跑时允许 Start 自跑；EditMode 由下方反射手动 Invoke，不受影响
                var bf = smokeType.GetField("_bootstrap", BindingFlags.NonPublic | BindingFlags.Instance);
                bf.SetValue(smoke, bootstrap);
                var run = smokeType.GetMethod("RunAllTests", BindingFlags.NonPublic | BindingFlags.Instance);
                var smokeSw = Stopwatch.StartNew();
                run.Invoke(smoke, null);
                smokeSw.Stop();

                // 关键：把烟雾测试自己的失败数并入总失败数。
                // 旧实现只 Invoke 不看结果 → 烟雾测试实际 6 项失败时 BatchTest 仍打印"失败项 = 0"，
                // 门禁假绿（2026-10-12 实测：48 通过 / 6 失败，均为 EditMode 下 TracerSystem 未初始化 NRE）。
                var failedField = smokeType.GetField("_failed", BindingFlags.NonPublic | BindingFlags.Instance);
                var passedField = smokeType.GetField("_passed", BindingFlags.NonPublic | BindingFlags.Instance);
                int smokeFailed = failedField != null && failedField.GetValue(smoke) is int sf ? sf : 0;
                int smokePassed = passedField != null && passedField.GetValue(smoke) is int sp ? sp : 0;
                failed += smokeFailed;
                var smokeLine = $"框架烟雾测试：通过 {smokePassed} / 失败 {smokeFailed}（用时 {smokeSw.Elapsed.TotalSeconds:F2}s）";
                Debug.Log($"  [{(smokeFailed == 0 ? "PASS" : "FAIL")}] {smokeLine}");
                TestRunLog.Case("#1", "框架烟雾测试", smokeFailed == 0, smokeSw.Elapsed.TotalMilliseconds, smokeLine);
                if (smokeFailed > 0) failures.Add($"框架烟雾测试 {smokeFailed} 项失败（明细见上方 [FAIL]/[ERROR] 行与本日志文件）");

                // 2) 装配校验（控制器拆分后，原 GameBootstrap 的 _scoring/_time/_hud/_navigator/
                //    _planRunner/_configLoader/_audio/_crosshairSvc 字段已迁出，不能再反射这些名字
                //    ——否则恒为 null 造成假 FAIL。现在分两部分：
                //    a) GameBootstrap 自身在 Initialize/WireTrainingLoop 后应持有的字段；
                //    b) 已迁入控制器/注册表的服务，走公共 DI（GetService<T>）校验单例可用性。
                string[] fields =
                {
                    "_input", "_controller", "_shooting", "_weapon", "_env", "_session",
                    "_trainingFlow", "_settings", "_scope", "_weaponSwitch", "_trainingLoop"
                };
                Debug.Log("========== 运行时装配检查 a) GameBootstrap 字段 ==========");
                TestRunLog.Step("2) 运行时装配检查 a) GameBootstrap 字段");
                int idx = 0;
                foreach (var fld in fields)
                {
                    idx++;
                    var f = typeof(GameBootstrap).GetField(fld, BindingFlags.NonPublic | BindingFlags.Instance);
                    var val = f != null ? f.GetValue(bootstrap) : null;
                    bool ok = val != null;
                    if (!ok)
                    {
                        failed++;
                        failures.Add($"字段 {fld} 未装配（NULL）");
                    }
                    Debug.Log($"  [{(ok ? "PASS" : "FAIL")}] 字段 {fld} = {(ok ? "已赋值" : "NULL（字段缺失或未装配）")}");
                    TestRunLog.Case($"#a{idx}", $"字段 {fld}", ok, -1d, ok ? "已赋值" : "NULL（字段缺失或未装配）");
                }

                Debug.Log("========== 运行时装配检查 b) DI 注册表关键服务 ==========");
                TestRunLog.Step("2) 运行时装配检查 b) DI 注册表关键服务");
                CheckService<ICrosshair>(bootstrap, "ICrosshair", ref failed, failures);
                CheckService<IScoringSystem>(bootstrap, "IScoringSystem", ref failed, failures);
                CheckService<ITimeService>(bootstrap, "ITimeService", ref failed, failures);
                CheckService<ITrainingHUD>(bootstrap, "ITrainingHUD", ref failed, failures);
                CheckService<IViewNavigator>(bootstrap, "IViewNavigator", ref failed, failures);
                CheckService<ITrainingPlanRunner>(bootstrap, "ITrainingPlanRunner", ref failed, failures);
                CheckService<IConfigLoader>(bootstrap, "IConfigLoader", ref failed, failures);
                CheckService<IAudioService>(bootstrap, "IAudioService", ref failed, failures);
                CheckService<IPlayerHealth>(bootstrap, "IPlayerHealth", ref failed, failures);

                // 3) 直接调用开火路径，验证 _shooting 装配后不再 NRE
                TestRunLog.Step("3) 开火路径直接调用");
                try
                {
                    var shootField = typeof(GameBootstrap).GetField("_shooting", BindingFlags.NonPublic | BindingFlags.Instance);
                    var shooting = shootField.GetValue(bootstrap) as IShootingService;
                    if (shooting == null)
                    {
                        Debug.LogError("  [FAIL] 开火调用：_shooting 为 null");
                        failed++;
                        failures.Add("开火调用：_shooting 为 null");
                        TestRunLog.Case("#3", "开火调用", false, -1d, "_shooting 为 null");
                    }
                    else
                    {
                        var fireSw = Stopwatch.StartNew();
                        bool fired = shooting.Fire(Vector3.zero, Vector3.forward, out HitResult hit);
                        fireSw.Stop();
                        Debug.Log($"  [PASS] 开火调用成功，返回 {fired}（hit.IsHit={hit.IsHit}）");
                        TestRunLog.Case("#3", "开火调用", true, fireSw.Elapsed.TotalMilliseconds,
                            $"fired={fired} hit.IsHit={hit.IsHit}");
                    }
                }
                catch (Exception fe)
                {
                    Debug.LogError($"  [FAIL] 开火调用异常: {fe.Message}");
                    failed++;
                    failures.Add($"开火调用异常: {fe.Message}");
                    TestRunLog.Case("#3", "开火调用", false, -1d, fe.Message);
                }

                Debug.Log($"[BatchTest] 全面自检完成：失败项 = {failed}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[BatchTest] 执行异常: {e}");
                failed++;
                failures.Add($"执行异常: {e.Message}");
                TestRunLog.Error("#0", "BatchTest 执行", e);
            }

            sw.Stop();
            var conclusion = $"全面自检：失败项 = {failed}（用时 {sw.Elapsed.TotalSeconds:F2}s）";
            Debug.Log($"[BatchTest] {conclusion}");
            // 失败清单：N>0 时不必回翻日志，这一处就列出所有红灯
            if (failed > 0)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < failures.Count; i++) sb.Append($"\n  [{i + 1}] {failures[i]}");
                Debug.LogError($"[BatchTest] 失败清单（{failures.Count} 项）：{sb}");
            }
            TestRunLog.Shutdown(conclusion);

            if (failed > 0)
                throw new Exception($"[BatchTest] 存在 {failed} 项失败，详见上方日志与 {TestRunLog.LogPath}。");
        }

        // 校验 DI 注册表中的关键服务单例可解析（替代反射控制器拆分后已迁走的私有字段）
        private static void CheckService<T>(GameBootstrap bootstrap, string label, ref int failed, List<string> failures) where T : class
        {
            T svc = null;
            try { svc = bootstrap.GetService<T>(); }
            catch (Exception e)
            {
                Debug.LogError($"  [FAIL] 服务 {label} 解析异常: {e.Message}");
                failed++;
                failures.Add($"服务 {label} 解析异常: {e.Message}");
                TestRunLog.Case($"#b-{label}", $"服务 {label}", false, -1d, e.Message);
                return;
            }
            bool ok = svc != null;
            if (!ok)
            {
                failed++;
                failures.Add($"服务 {label} 未注册（NULL）");
            }
            Debug.Log($"  [{(ok ? "PASS" : "FAIL")}] 服务 {label} = {(ok ? "已注册" : "NULL（未注册）")}");
            TestRunLog.Case($"#b-{label}", $"服务 {label}", ok, -1d, ok ? "已注册" : "NULL（未注册）");
        }

        // EditMode 下 AddComponent 不会调用 Awake，这里手动触发以模拟 Play 模式初始化
        // （ViewBase.EnsureInitialized 幂等：注册期 BindPlans 懒初始化过的视图会直接跳过）
        private static void InitViewsForEditMode(GameBootstrap bootstrap)
        {
            var awake = typeof(ViewBase).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
            if (awake == null) return;
            void TryAwake<T>() where T : class
            {
                var v = bootstrap.GetService<T>() as ViewBase;
                if (v != null) awake.Invoke(v, null);
            }
            TryAwake<IMainMenuView>();
            TryAwake<ITrainingHUD>();
            TryAwake<ISettingsPanel>();
            TryAwake<IStatsPanel>();
        }
    }
}
