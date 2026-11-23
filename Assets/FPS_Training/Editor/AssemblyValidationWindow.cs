using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using FPS_Training.Boot;
using FPS_Training.Core.Input;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Time;
using FPS_Training.Core.Character;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Targets;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Modes;
using FPS_Training.UI;
using FPS_Training.UI.Views;

namespace FPS_Training.Editor
{
    /// <summary>
    /// 架构接线自检工具（Editor-only，无需进入 Play Mode）
    /// 菜单：FPS_Training / 架构接线自检
    ///
    /// 校验范围：
    ///   A. DI 容器接口解析（全部服务/具体类型是否注册）
    ///   B. UI 视图注册（7 个 viewId 是否进入 ViewNavigator）
    ///   C. 纯逻辑功能烟雾（灵敏度换算 / 自测报告 / 会话启动 / 计划加载，无需 Awake）
    ///
    /// 不覆盖（需在 Play Mode 跑 FrameworkSmokeTest）：
    ///   - 事件订阅的实际触发（UI 事件 → Bootstrap 处理器）
    ///   - 视图可见性（依赖 ViewBase.Awake 构建 UI，编辑模式下不运行）
    /// </summary>
    public class AssemblyValidationWindow : EditorWindow
    {
        private Vector2 _scroll;
        private readonly List<string> _log = new List<string>();
        private int _passed;
        private int _failed;

        [MenuItem("FPS_Training/架构接线自检")]
        public static void Open()
        {
            var w = GetWindow<AssemblyValidationWindow>("架构接线自检");
            w.Run();
        }

        private void Run()
        {
            _log.Clear();
            _passed = 0;
            _failed = 0;

            GameBootstrap bootstrap = null;
            UIRoot uiRoot = null;
            try
            {
                // 编辑模式下构建组合根：Awake 不会自动执行，手动调用 Initialize 完成全部注册
                var go = new GameObject("FPS_TrainingValidationTmp");
                bootstrap = go.AddComponent<GameBootstrap>();
                bootstrap.Initialize();
                uiRoot = FindObjectOfType<UIRoot>();

                var reg = bootstrap.Registry;

                // ---------- A. DI 接口解析 ----------
                Check("DI: IRepository<GameSettings>", reg.IsRegistered<IRepository<GameSettings>>());
                Check("DI: ISessionRepository", reg.IsRegistered<ISessionRepository>());
                Check("DI: IConfigLoader", reg.IsRegistered<IConfigLoader>());
                Check("DI: IInputService", reg.IsRegistered<IInputService>());
                Check("DI: IAudioService", reg.IsRegistered<IAudioService>());
                Check("DI: IShootingService", reg.IsRegistered<IShootingService>());
                Check("DI: IWeaponService", reg.IsRegistered<IWeaponService>());
                Check("DI: ITimeService", reg.IsRegistered<ITimeService>());
                Check("DI: IFPSController", reg.IsRegistered<IFPSController>());
                Check("DI: ICrosshair", reg.IsRegistered<ICrosshair>());
                Check("DI: ITargetPool", reg.IsRegistered<ITargetPool>());
                Check("DI: ITargetSpawner", reg.IsRegistered<ITargetSpawner>());
                Check("DI: IScoringSystem", reg.IsRegistered<IScoringSystem>());
                Check("DI: ITrainingSession", reg.IsRegistered<ITrainingSession>());
                Check("DI: StaticTargetMode", reg.IsRegistered<StaticTargetMode>());
                Check("DI: FlickTargetMode", reg.IsRegistered<FlickTargetMode>());
                Check("DI: TrackTargetMode", reg.IsRegistered<TrackTargetMode>());
                Check("DI: LongRangeTrackMode", reg.IsRegistered<LongRangeTrackMode>());
                Check("DI: ReactionTargetMode", reg.IsRegistered<ReactionTargetMode>());
                Check("DI: ComprehensiveMode", reg.IsRegistered<ComprehensiveMode>());
                Check("DI: IPlayerHealth", reg.IsRegistered<IPlayerHealth>());
                Check("DI: IImpactDecalSystem", reg.IsRegistered<IImpactDecalSystem>());
                Check("DI: ISensitivityConverter", reg.IsRegistered<ISensitivityConverter>());
                Check("DI: ITrainingPlanRunner", reg.IsRegistered<ITrainingPlanRunner>());
                Check("DI: ISelfAssessmentService", reg.IsRegistered<ISelfAssessmentService>());
                Check("DI: IDataExportService", reg.IsRegistered<IDataExportService>());
                Check("DI: ISceneLoader", reg.IsRegistered<ISceneLoader>());
                Check("DI: IServiceRegistry", reg.IsRegistered<IServiceRegistry>());
                Check("DI: IGameBootstrap", reg.IsRegistered<IGameBootstrap>());

                // ---------- B. UI 视图注册 ----------
                var nav = reg.Resolve<IViewNavigator>() as ViewNavigator;
                string[] viewIds = { "MainMenu", "TrainingHUD", "Settings", "Stats", "PlanSelection", "About" };
                foreach (var id in viewIds)
                    Check($"UI: 视图已注册 '{id}'", nav != null && nav.GetView<IView>(id) != null);

                // ---------- C. 纯逻辑功能烟雾（无需 Play Mode / Awake） ----------
                try
                {
                    var conv = reg.Resolve<ISensitivityConverter>();
                    var r = conv.Convert(new SensitivityProfile("cs2", 2.0f, 800), "valorant");
                    Check("功能: 灵敏度换算 cs2→valorant > 0", r > 0);
                }
                catch (Exception e) { Check("功能: 灵敏度换算", false, e.Message); }

                try
                {
                    var svc = reg.Resolve<ISelfAssessmentService>();
                    var rep = svc.GenerateReport(new List<SessionRecord>());
                    Check("功能: 自测报告含免责声明", !string.IsNullOrEmpty(rep.Disclaimer) && rep.Disclaimer.Contains("仅供训练参考"));
                }
                catch (Exception e) { Check("功能: 自测报告", false, e.Message); }

                try
                {
                    var session = reg.Resolve<ITrainingSession>();
                    var mode = reg.Resolve<StaticTargetMode>();
                    session.Start(mode, TrainingModeConfig.Default);
                    bool running = session.IsRunning;
                    session.End();
                    Check("功能: 训练会话可启动静态靶", running);
                }
                catch (Exception e) { Check("功能: 训练会话启动", false, e.Message); }

                try
                {
                    var cfg = reg.Resolve<IConfigLoader>();
                    Check("功能: 预制训练计划 ≥ 3", cfg.LoadAllPlans().Count >= 3);
                }
                catch (Exception e) { Check("功能: 训练计划加载", false, e.Message); }
            }
            catch (Exception ex)
            {
                Check("初始化: GameBootstrap.Initialize 未抛异常", false, ex.Message);
            }
            finally
            {
                // 清理：销毁临时对象，避免污染当前场景
                if (uiRoot != null) DestroyImmediate(uiRoot.gameObject);
                if (bootstrap != null) DestroyImmediate(bootstrap.gameObject);
            }

            _log.Add($"---- 通过 {_passed} / 失败 {_failed} ----");
            if (_failed == 0)
                _log.Add("✅ 架构接线自检全部通过（接口解析 + 视图注册 + 纯逻辑功能）。");
            else
                _log.Add("⚠ 存在失败项，见上方明细。事件订阅 / UI 可见性请在 Play Mode 运行 FrameworkSmokeTest 复核。");
            _scroll = Vector2.zero;
            Repaint();
        }

        private void Check(string name, bool ok, string detail = null)
        {
            if (ok)
            {
                _passed++;
                _log.Add($"  [PASS] {name}");
            }
            else
            {
                _failed++;
                _log.Add($"  [FAIL] {name}" + (detail != null ? $" ({detail})" : ""));
            }
        }

        private void OnGUI()
        {
            GUILayout.Label("FPS_Training 架构接线自检", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "编辑模式下校验：DI 接口解析 / UI 视图注册 / 纯逻辑功能。\n" +
                "事件订阅与 UI 可见性需在 Play Mode 运行 FrameworkSmokeTest 复核。",
                MessageType.Info);
            if (GUILayout.Button("重新运行自检")) Run();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var line in _log)
                EditorGUILayout.HelpBox(line, MessageType.None);
            EditorGUILayout.EndScrollView();
        }
    }
}
