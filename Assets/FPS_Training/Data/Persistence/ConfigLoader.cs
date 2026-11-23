using System;
using System.Collections.Generic;
using UnityEngine;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 配置加载器实现（预制训练计划内置，设置走 JSON）
    /// </summary>
    public class ConfigLoader : IConfigLoader
    {
        private readonly IRepository<GameSettings> _settingsRepo;
        private readonly Dictionary<string, TrainingPlanDefinition> _plans;

        public ConfigLoader(IRepository<GameSettings> settingsRepo)
        {
            _settingsRepo = settingsRepo;

            // 异步平台（WebGL/Android）：优先用启动预载结果（见 ExternalConfigPreloader），
            // 否则走同步 TryLoadFromFile（编辑器 / Standalone / iOS，行为不变）。
            if (StreamingAssetsReader.IsAsyncPlatform && ExternalConfigCache.Plans != null)
            {
                _plans = ExternalConfigCache.Plans;
                Debug.Log($"[ConfigLoader] 已加载外置训练计划 {_plans.Count} 套（预载，StreamingAssets/config/plans.json）");
            }
            else if (ExternalPlanConfig.TryLoadFromFile(out var external, out var error))
            {
                _plans = external;
                Debug.Log($"[ConfigLoader] 已加载外置训练计划 {external.Count} 套（StreamingAssets/config/plans.json）");
            }
            else
            {
                _plans = BuildDefaultPlans();
                Debug.LogWarning($"[ConfigLoader] 外置训练计划不可用，回落内置默认（{_plans.Count} 套）：{error}");
            }
        }

        public GameSettings LoadSettings()
        {
            var s = _settingsRepo.Load();
            if (s == null) s = new GameSettings();
            // 加载即净化：把数值钳制到合法范围并补齐缺失子配置。
            // 防止存档被手改/损坏后出现"灵敏度 0 → 鼠标完全不动"这类静默失效。
            s.Sanitize();
            return s;
        }

        public void SaveSettings(GameSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            _settingsRepo.Save(settings);
        }

        public TrainingPlanDefinition LoadPlan(string planId)
        {
            return _plans.TryGetValue(planId, out var p) ? p : null;
        }

        public IReadOnlyList<TrainingPlanDefinition> LoadAllPlans()
        {
            return new List<TrainingPlanDefinition>(_plans.Values);
        }

        private static Dictionary<string, TrainingPlanDefinition> BuildDefaultPlans()
        {
            var dict = new Dictionary<string, TrainingPlanDefinition>();

            var beginner = new TrainingPlanDefinition
            {
                Id = "plan_beginner",
                Name = "新手每日热身",
                Description = "5 分钟基础热身，适合每日开机后快速进入状态",
                Difficulty = 1,
                Steps = new List<TrainingPlanStep>
                {
                    new TrainingPlanStep { ModeId = "static", DurationSec = 120 },
                    new TrainingPlanStep { ModeId = "flick", DurationSec = 180 }
                }
            };
            dict[beginner.Id] = beginner;

            var advanced = new TrainingPlanDefinition
            {
                Id = "plan_advanced",
                Name = "进阶专项",
                Description = "10 分钟进阶训练，强化跟枪与甩枪",
                Difficulty = 3,
                Steps = new List<TrainingPlanStep>
                {
                    new TrainingPlanStep { ModeId = "flick", DurationSec = 180 },
                    new TrainingPlanStep { ModeId = "track", DurationSec = 240 },
                    new TrainingPlanStep { ModeId = "longrange", DurationSec = 180 }
                }
            };
            dict[advanced.Id] = advanced;

            // 2026-10-12 新增（方案 C）：进阶·建筑攻坚——把综合战术（建筑战场）独立成课，
            // 跟枪热身后直插实战、中段穿插保持手感多样，远距收尾。不动原"进阶专项"纯瞄准流。
            // comprehensive 步骤走 BuildComprehensive 铺密集建筑群（房屋/楼/车辆/马/窗墙/夹缝），
            // 时长显式给 150s（场景库综合战术自身 DurationSec=0 走默认 5 分钟，计划里明确更紧凑）。
            var building = new TrainingPlanDefinition
            {
                Id = "plan_building",
                Name = "进阶·建筑攻坚",
                Description = "跟枪热身→建筑实战→甩枪→远距，实战夹在中段保持手感多样",
                Difficulty = 3,
                Steps = new List<TrainingPlanStep>
                {
                    new TrainingPlanStep { ModeId = "track", DurationSec = 180 },
                    new TrainingPlanStep { ModeId = "comprehensive", DurationSec = 150,
                        // 精确套用场景库「综合战术·标准」场景的参数（而非综合战术模式默认值）
                        ParameterOverrides = new Dictionary<string, object>
                        {
                            ["TargetCount"] = 16f,
                            ["TargetSize"] = 0.7f,
                            ["TargetSpeed"] = 5f,
                            ["SpawnDistance"] = 26f
                        } },
                    new TrainingPlanStep { ModeId = "flick", DurationSec = 120 },
                    new TrainingPlanStep { ModeId = "longrange", DurationSec = 120 }
                }
            };
            dict[building.Id] = building;

            var pro = new TrainingPlanDefinition
            {
                Id = "plan_pro",
                Name = "青训高强度",
                Description = "20 分钟高强度训练，面向青训苗子",
                Difficulty = 5,
                Steps = new List<TrainingPlanStep>
                {
                    new TrainingPlanStep { ModeId = "flick", DurationSec = 300 },
                    new TrainingPlanStep { ModeId = "track", DurationSec = 420 },
                    new TrainingPlanStep { ModeId = "longrange", DurationSec = 480 }
                }
            };
            dict[pro.Id] = pro;

            return dict;
        }
    }
}
