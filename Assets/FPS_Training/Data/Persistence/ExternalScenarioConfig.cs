using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 场景库外置配置源（T4 配置外置第一刀，2026-10-16）。
    ///
    /// 数据文件：`StreamingAssets/config/scenarios.json`，带 `version` 字段；
    /// 缺失 / 损坏 / 版本不符 → 由调用方回落 ScenarioLibrary 内置默认表（纯数据搬家，不动运行时逻辑）。
    /// 解析实现为纯函数（不碰 IO），便于 EditMode 单测覆盖损坏回落（T4 判据）。
    /// 平台适配：编辑器/Standalone/iOS 由 TryLoadFromFile 经 StreamingAssetsReader 同步读；
    /// WebGL/Android 改由 ExternalConfigPreloader 启动预载（同样经 StreamingAssetsReader.TryReadAsync），
    /// 预载失败才回落内置默认表（与 JSON 内容一致，行为不变）。
    /// </summary>
    public static class ExternalScenarioConfig
    {
        /// <summary>当前 schema 版本。v1 = 与内置表字段一一对应；后续字段演进在本类追加迁移步骤。</summary>
        public const int CurrentVersion = 1;

        [Serializable]
        private class ScenarioDto
        {
            public string modeId;
            public string displayName;
            public string category;
            public int difficulty;
            public string description;
            public string author;
            public int targetCount;
            public float durationSec;
            public float targetSpeed;
            public float targetSize;
            public float spawnDistance;
            public float spawnArcHalfDeg;
            public float reflexWindowSec;
            public string targetBehavior;
            // 2026-10-19 自定义地图：可选地图绑定；旧 v1 文件没有该字段 → 空 = 沿用默认布局（不 bump schema）
            public string mapId;
            public string endType;
            public string goalKind;
            public float goalValue;
            public float timeLimit;
            public int lives;
            public float softCapSec;
            // 2026-10-20 战术对抗：乱斗敌人档位（recruit/veteran/elite）；
            // 旧文件没有该字段 → 空 = 沿用模式默认（与 targetBehavior 同口径，故不 bump schema 版本）
            public string enemyTier;
        }

        [Serializable]
        private class RootDto
        {
            public int version;
            public ScenarioDto[] scenarios;
        }

        /// <summary>解析场景库 JSON。任何失败返回 false 并给出 error（调用方回落内置默认）。</summary>
        public static bool TryParse(string json, out List<TrainingScenario> scenarios, out string error)
        {
            scenarios = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            RootDto root;
            try { root = JsonUtility.FromJson<RootDto>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (root == null || root.scenarios == null || root.scenarios.Length == 0)
            { error = "结构不符或 scenarios 为空"; return false; }

            // 版本门：当前仅 v1；未来版本先在此补迁移逻辑再放行
            if (root.version != CurrentVersion)
            { error = $"version={root.version} 不受支持（当前支持 {CurrentVersion}）"; return false; }

            var list = new List<TrainingScenario>(root.scenarios.Length);
            foreach (var d in root.scenarios)
            {
                if (string.IsNullOrEmpty(d.modeId) || string.IsNullOrEmpty(d.displayName))
                { error = "存在缺失 modeId / displayName 的条目"; return false; }
                if (!Enum.TryParse(d.category, true, out ScenarioCategory category))
                { error = $"条目「{d.displayName}」category 非法: {d.category}"; return false; }

                list.Add(new TrainingScenario
                {
                    ModeId = d.modeId,
                    DisplayName = d.displayName,
                    Category = category,
                    Difficulty = d.difficulty,
                    Description = d.description ?? "",
                    Author = string.IsNullOrEmpty(d.author) ? "FPS_Training Tool" : d.author,
                    TargetCount = d.targetCount,
                    DurationSec = d.durationSec,
                    TargetSpeed = d.targetSpeed,
                    TargetSize = d.targetSize,
                    SpawnDistance = d.spawnDistance,
                    SpawnArcHalfDeg = d.spawnArcHalfDeg,
                    ReflexWindowSec = d.reflexWindowSec,
                    // M1：旧 v1 文件没有该字段 → 空 = 沿用模式默认（故不 bump schema 版本）
                    TargetBehavior = d.targetBehavior ?? "",
                    MapId = d.mapId ?? "",
                    EndType = d.endType ?? "",
                    GoalKind = d.goalKind ?? "",
                    GoalValue = d.goalValue,
                    TimeLimit = d.timeLimit,
                    Lives = d.lives,
                    SoftCapSec = d.softCapSec,
                    EnemyTier = d.enemyTier ?? "",
                });
            }
            scenarios = list;
            return true;
        }

        /// <summary>从 StreamingAssets/config/scenarios.json 读取并解析；任何 IO 异常折算为 false + error。</summary>
        public static bool TryLoadFromFile(out List<TrainingScenario> scenarios, out string error)
        {
            scenarios = null;
            error = null;
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "config", "scenarios.json");
            if (!StreamingAssetsReader.TryReadSync(path, out var json, out error)) return false;
            return TryParse(json, out scenarios, out error);
        }
    }
}
