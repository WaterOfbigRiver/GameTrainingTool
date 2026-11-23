using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 游戏预设外置配置源（M2，复制 ExternalScenarioConfig 模式）。
    ///
    /// 数据文件：`StreamingAssets/config/gameprofiles.json`，带 `version` 字段；
    /// 缺失 / 损坏 / 版本不符 → 由调用方回落 GameProfileLibrary 内置默认表。
    /// 宽松解析：未知 gameId / 未知计划 id 的条目仅由消费层告警校验，不在解析层拒绝
    /// （换算器不认识的游戏在套用时跳过灵敏度步；库查不到的 id 在 Sanitize 置空）——
    /// 只有结构损坏 / 空 id 才影响条目或整文件回落。
    /// 解析实现为纯函数（不碰 IO），便于 EditMode 单测覆盖。
    /// 平台适配：编辑器/Standalone/iOS 由 TryLoadFromFile 经 StreamingAssetsReader 同步读；
    /// WebGL/Android 无法用 File 同步读，改由 ExternalConfigPreloader 启动预载（同样经
    /// StreamingAssetsReader.TryReadAsync），预载失败才回落内置默认表（与 JSON 内容一致，行为不变）。
    /// </summary>
    public static class ExternalGameProfileConfig
    {
        /// <summary>当前 schema 版本。v1 = 与内置表字段一一对应；后续字段演进在本类追加迁移步骤。</summary>
        public const int CurrentVersion = 1;

        [Serializable]
        private class ScenarioDto
        {
            public float targetSpeed;
            public int targetCount;
            public float spawnArcHalfDeg;
            public float durationSec;
            public int difficulty;
        }

        [Serializable]
        private class ProfileDto
        {
            public string gameId;
            public string displayName;
            public float fovSuggested;
            public float cmPer360Suggested;
            public string recommendedPlanId;
            public ScenarioDto defaultScenario;
        }

        [Serializable]
        private class RootDto
        {
            public int version;
            public ProfileDto[] profiles;
        }

        /// <summary>解析游戏预设 JSON。任何失败返回 false 并给出 error（调用方回落内置默认）。</summary>
        public static bool TryParse(string json, out List<GameProfile> profiles, out string error)
        {
            profiles = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            RootDto root;
            try { root = JsonUtility.FromJson<RootDto>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (root == null || root.profiles == null || root.profiles.Length == 0)
            { error = "结构不符或 profiles 为空"; return false; }

            // 版本门：当前仅 v1；未来版本先在此补迁移逻辑再放行
            if (root.version != CurrentVersion)
            { error = $"version={root.version} 不受支持（当前支持 {CurrentVersion}）"; return false; }

            var list = new List<GameProfile>(root.profiles.Length);
            foreach (var d in root.profiles)
            {
                if (string.IsNullOrEmpty(d.gameId))
                {
                    // 空 id 条目无法被任何消费者引用：告警跳过本条，但不拒收整文件（宽松解析）
                    Debug.LogWarning("[ExternalGameProfileConfig] 跳过缺失 gameId 的游戏预设条目");
                    continue;
                }
                list.Add(new GameProfile
                {
                    GameId = d.gameId,
                    // 显示名缺省回落 gameId（外置新游戏未配名时至少可读）
                    DisplayName = string.IsNullOrEmpty(d.displayName) ? d.gameId : d.displayName,
                    FovSuggested = d.fovSuggested,
                    CmPer360Suggested = d.cmPer360Suggested,
                    RecommendedPlanId = d.recommendedPlanId ?? "",
                    DefaultScenario = d.defaultScenario == null
                        ? new GameProfile.GameProfileScenarioOverride()
                        : new GameProfile.GameProfileScenarioOverride
                        {
                            targetSpeed = d.defaultScenario.targetSpeed,
                            targetCount = d.defaultScenario.targetCount,
                            spawnArcHalfDeg = d.defaultScenario.spawnArcHalfDeg,
                            durationSec = d.defaultScenario.durationSec,
                            difficulty = d.defaultScenario.difficulty,
                        },
                });
            }
            if (list.Count == 0) { error = "无有效条目（全部缺失 gameId）"; return false; }
            profiles = list;
            return true;
        }

        /// <summary>从 StreamingAssets/config/gameprofiles.json 读取并解析；任何 IO 异常折算为 false + error。</summary>
        public static bool TryLoadFromFile(out List<GameProfile> profiles, out string error)
        {
            profiles = null;
            error = null;
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "config", "gameprofiles.json");
            if (!StreamingAssetsReader.TryReadSync(path, out var json, out error)) return false;
            return TryParse(json, out profiles, out error);
        }
    }
}
