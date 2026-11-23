using System;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Features.Sensitivity;
using UnityEngine;

namespace FPS_Training.Features.GameProfiles
{
    /// <summary>
    /// 按游戏预设联动应用漏斗（M2）。
    /// 一键套用：灵敏度（cm/360 + 当前 DPI 反推，与设置页 ApplySensPreset 同公式、经既有
    /// SensitivityConverter 系数表换算）+ FOV + 推荐计划 + TargetGameProfileId 持久化。
    /// 显式接线风格（无事件总线）；套用后玩家仍可手动改任意设置 / 换计划 / 选任意场景（可覆盖）。
    /// 场景参数叠加（<see cref="ApplyScenarioOverride"/>）只发生在进局组装点：
    /// 克隆场景后仅填充「0 = 沿用默认」的字段，不改写 scenarios.json、不改 ScenarioLibrary 注册表实例。
    /// </summary>
    public static class GameProfileApplier
    {
        /// <summary>灵敏度反推钳制范围（与设置页 ApplySensPreset 一致）。</summary>
        private const float SensMin = 0.1f, SensMax = 5f;

        /// <summary>
        /// 套用游戏预设到设置。换算器不支持的游戏（外置 JSON 可扩条目）仅告警并跳过灵敏度步，
        /// FOV / 推荐计划 / 目标游戏 id 照常写入（不打断一键套用）。profile / settings 为空直接返回。
        /// </summary>
        public static void Apply(GameProfile profile, GameSettings settings, ISensitivityConverter converter)
        {
            if (profile == null || settings == null) return;

            settings.TargetGameProfileId = profile.GameId;
            settings.FOV = Mathf.Clamp(profile.FovSuggested, 60f, 120f);
            settings.RecommendedPlanId = profile.RecommendedPlanId ?? "";

            // 灵敏度：cm/360 + DPI 反推。经 Convert(同游戏→同游戏) 复用系数表（cs2 0.022 / valorant 0.07），
            // 不在本地重写系数（M1 红线：系数表唯一事实源在 SensitivityConverter）。
            bool sensDone = false;
            if (converter != null && profile.CmPer360Suggested > 0f && converter.SupportedGames != null)
            {
                bool isSupported = false;
                foreach (var g in converter.SupportedGames)
                    if (string.Equals(g, profile.GameId, StringComparison.Ordinal))
                    {
                        isSupported = true;
                        break;
                    }
                if (isSupported)
                {
                    var dpi = Mathf.Max(100, settings.DPI);
                    // 同游戏换算即按 cm/360 反推灵敏度：sens = 914.4 / (cm × 系数 × DPI)，与 ApplySensPreset 同式
                    var from = new SensitivityProfile(profile.GameId, 1f, dpi) { CmPer360 = profile.CmPer360Suggested };
                    var sens = Mathf.Clamp(converter.Convert(from, profile.GameId), SensMin, SensMax);
                    settings.MouseSensitivity = sens;
                    settings.MouseSensitivityY = sens;
                    settings.SensitivityGameId = profile.GameId;
                    sensDone = true;
                }
            }
            if (!sensDone)
                Debug.LogWarning($"[GameProfileApplier] 换算器不支持游戏 '{profile.GameId}'，跳过灵敏度套用（FOV/计划/目标游戏照写）");
        }

        /// <summary>
        /// 进局组装点叠加（M2）：未选目标游戏 / 库内查不到预设 / 无 defaultScenario 时原样返回（零改动）；
        /// 有预设时克隆场景后仅填充「0 = 沿用默认」的字段——场景显式值与注册表共享实例一律不触碰
        /// （硬约束：不改写 ScenarioLibrary 注册表，防污染 T4 数据链）。
        /// difficulty 当前无进局消费点（仅展示层），保留字段不叠加。
        /// </summary>
        public static TrainingScenario ApplyScenarioOverride(TrainingScenario sc, GameSettings settings)
        {
            if (sc == null || settings == null || string.IsNullOrEmpty(settings.TargetGameProfileId))
                return sc;
            if (!GameProfileLibrary.TryGet(settings.TargetGameProfileId, out var profile) || profile.DefaultScenario == null)
                return sc;
            var d = profile.DefaultScenario;
            var copy = CloneScenario(sc);
            if (d.targetCount > 0 && copy.TargetCount <= 0) copy.TargetCount = d.targetCount;
            if (d.durationSec > 0f && copy.DurationSec <= 0f) copy.DurationSec = d.durationSec;
            if (d.targetSpeed > 0f && copy.TargetSpeed <= 0f) copy.TargetSpeed = d.targetSpeed;
            if (d.spawnArcHalfDeg > 0f && copy.SpawnArcHalfDeg <= 0f) copy.SpawnArcHalfDeg = d.spawnArcHalfDeg;
            return copy;
        }

        /// <summary>场景浅克隆：显式逐字段复制（值类型为主），确保叠加产新实例、注册表零污染。
        /// 2026-10-20 public 化：训练库劫匪人数覆盖（ScenarioToConfig）等链路外调用方共用。</summary>
        public static TrainingScenario CloneScenario(TrainingScenario s)
        {
            return new TrainingScenario
            {
                ModeId = s.ModeId,
                DisplayName = s.DisplayName,
                Category = s.Category,
                Difficulty = s.Difficulty,
                Description = s.Description,
                Author = s.Author,
                TargetCount = s.TargetCount,
                DurationSec = s.DurationSec,
                TargetSpeed = s.TargetSpeed,
                TargetSize = s.TargetSize,
                SpawnDistance = s.SpawnDistance,
                SpawnArcHalfDeg = s.SpawnArcHalfDeg,
                ReflexWindowSec = s.ReflexWindowSec,
                RespawnDelaySec = s.RespawnDelaySec,
                MinAlive = s.MinAlive,
                DeployQuota = s.DeployQuota,
                TargetBehavior = s.TargetBehavior,
                EndType = s.EndType,
                GoalKind = s.GoalKind,
                GoalValue = s.GoalValue,
                TimeLimit = s.TimeLimit,
                Lives = s.Lives,
                SoftCapSec = s.SoftCapSec,
            };
        }
    }
}
