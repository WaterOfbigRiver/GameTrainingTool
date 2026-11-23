using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 训练计划外置配置源（T4 配置外置第一刀，2026-10-16）。
    ///
    /// 数据文件：`StreamingAssets/config/plans.json`，带 `version` 字段；
    /// 缺失 / 损坏 / 版本不符 → 由调用方回落 ConfigLoader 内置四套计划。
    /// 说明：JsonUtility 不支持 Dictionary，ParameterOverrides 用平行数组（overrideKeys/overrideValues）表达，
    /// 仅支持 float 值——与现有四处 override（TargetCount/TargetSize/TargetSpeed/SpawnDistance）一致。
    /// </summary>
    public static class ExternalPlanConfig
    {
        /// <summary>当前 schema 版本。v1 = 与内置表字段一一对应；后续字段演进在本类追加迁移步骤。</summary>
        public const int CurrentVersion = 1;

        [Serializable]
        private class StepDto
        {
            public string modeId;
            public float durationSec;
            public string[] overrideKeys;
            public float[] overrideValues;
        }

        [Serializable]
        private class PlanDto
        {
            public string id;
            public string name;
            public string description;
            public int difficulty;
            public StepDto[] steps;
        }

        [Serializable]
        private class RootDto
        {
            public int version;
            public PlanDto[] plans;
        }

        /// <summary>解析计划 JSON。任何失败返回 false 并给出 error（调用方回落内置默认）。</summary>
        public static bool TryParse(string json, out Dictionary<string, TrainingPlanDefinition> plans, out string error)
        {
            plans = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            RootDto root;
            try { root = JsonUtility.FromJson<RootDto>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (root == null || root.plans == null || root.plans.Length == 0)
            { error = "结构不符或 plans 为空"; return false; }

            if (root.version != CurrentVersion)
            { error = $"version={root.version} 不受支持（当前支持 {CurrentVersion}）"; return false; }

            var dict = new Dictionary<string, TrainingPlanDefinition>();
            foreach (var p in root.plans)
            {
                if (string.IsNullOrEmpty(p.id) || p.steps == null || p.steps.Length == 0)
                { error = $"计划缺失 id 或 steps 为空: {p.id ?? "(null)"}"; return false; }

                var steps = new List<TrainingPlanStep>(p.steps.Length);
                foreach (var s in p.steps)
                {
                    if (string.IsNullOrEmpty(s.modeId))
                    { error = $"计划「{p.id}」存在缺失 modeId 的步骤"; return false; }

                    Dictionary<string, object> overrides = null;
                    if (s.overrideKeys != null && s.overrideKeys.Length > 0)
                    {
                        if (s.overrideValues == null || s.overrideKeys.Length != s.overrideValues.Length)
                        { error = $"计划「{p.id}」overrideKeys/overrideValues 长度不一致"; return false; }
                        overrides = new Dictionary<string, object>();
                        for (int i = 0; i < s.overrideKeys.Length; i++)
                            overrides[s.overrideKeys[i]] = s.overrideValues[i];
                    }

                    steps.Add(new TrainingPlanStep { ModeId = s.modeId, DurationSec = s.durationSec, ParameterOverrides = overrides });
                }

                dict[p.id] = new TrainingPlanDefinition
                {
                    Id = p.id,
                    Name = string.IsNullOrEmpty(p.name) ? p.id : p.name,
                    Description = p.description ?? "",
                    Difficulty = p.difficulty,
                    Steps = steps,
                };
            }
            plans = dict;
            return true;
        }

        /// <summary>从 StreamingAssets/config/plans.json 读取并解析；任何 IO 异常折算为 false + error。</summary>
        public static bool TryLoadFromFile(out Dictionary<string, TrainingPlanDefinition> plans, out string error)
        {
            plans = null;
            error = null;
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "config", "plans.json");
            if (!StreamingAssetsReader.TryReadSync(path, out var json, out error)) return false;
            return TryParse(json, out plans, out error);
        }
    }
}
