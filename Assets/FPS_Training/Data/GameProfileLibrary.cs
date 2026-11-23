using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Data
{
    /// <summary>
    /// 按游戏预设（Game Profile）库（M2）。
    /// 复制 ScenarioLibrary 模式：运行时优先读外置 StreamingAssets/config/gameprofiles.json，
    /// 缺失 / 损坏 / 版本不符回落内置默认表（与 JSON 等值，行为不变）。
    /// 消费层仅按 gameId 查询（TryGet），不依赖文件路径。
    /// 内置 4 条参数取公开常识值（可经外置 JSON 覆盖调整）；DefaultScenario 多为全 0（= 完全沿用场景默认），
    /// 仅 deltaforce 收窄生成扇形到 ±45°（长距离/反应场景靶在屏内的比例更高）。
    /// </summary>
    public static class GameProfileLibrary
    {
        // 此表为回落默认；运行时优先读 StreamingAssets/config/gameprofiles.json
        private static readonly List<GameProfile> _builtin = new List<GameProfile>
        {
            new GameProfile
            {
                GameId = "cs2", DisplayName = "CS2",
                FovSuggested = 90f, CmPer360Suggested = 50f,
                RecommendedPlanId = "plan_advanced",
                DefaultScenario = new GameProfile.GameProfileScenarioOverride()
            },
            new GameProfile
            {
                GameId = "apex", DisplayName = "Apex 英雄",
                FovSuggested = 100f, CmPer360Suggested = 36f,
                RecommendedPlanId = "plan_advanced",
                DefaultScenario = new GameProfile.GameProfileScenarioOverride()
            },
            new GameProfile
            {
                GameId = "valorant", DisplayName = "VALORANT",
                FovSuggested = 103f, CmPer360Suggested = 55f,
                RecommendedPlanId = "plan_beginner",
                DefaultScenario = new GameProfile.GameProfileScenarioOverride()
            },
            new GameProfile
            {
                GameId = "deltaforce", DisplayName = "三角洲行动",
                FovSuggested = 103f, CmPer360Suggested = 42f,
                RecommendedPlanId = "plan_advanced",
                DefaultScenario = new GameProfile.GameProfileScenarioOverride { spawnArcHalfDeg = 45f }
            },
        };

        /// <summary>全部游戏预设（外置 JSON 优先，缺失/损坏/版本不符回落内置默认表）。</summary>
        public static IReadOnlyList<GameProfile> All
        {
            get
            {
                if (_all != null) return _all;
                // 异步平台（WebGL/Android）：优先用启动预载结果（见 ExternalConfigPreloader）
                if (StreamingAssetsReader.IsAsyncPlatform)
                {
                    _all = ExternalConfigCache.GameProfiles ?? _builtin;
                    if (ExternalConfigCache.GameProfiles == null)
                        Debug.LogWarning($"[GameProfileLibrary] 异步平台未预载到 gameprofiles.json，回落内置默认表（{_builtin.Count} 条）");
                    return _all;
                }
                if (ExternalGameProfileConfig.TryLoadFromFile(out var external, out var error))
                {
                    _all = external;
                    Debug.Log($"[GameProfileLibrary] 已加载外置游戏预设 {external.Count} 条（StreamingAssets/config/gameprofiles.json）");
                }
                else
                {
                    _all = _builtin;
                    Debug.LogWarning($"[GameProfileLibrary] 外置游戏预设不可用，回落内置默认表（{_builtin.Count} 条）：{error}");
                }
                return _all;
            }
        }

        private static List<GameProfile> _all;

        /// <summary>按 gameId 取预设；未配置 / 不存在返回 false（= 不联动）。</summary>
        public static bool TryGet(string gameId, out GameProfile profile)
        {
            profile = null;
            if (string.IsNullOrEmpty(gameId)) return false;
            // 经 All 属性懒加载（外置 JSON 优先、回落内置表）；直接遍历 _all 字段在该字段未初始化时会 NRE
            foreach (var p in All)
                if (string.Equals(p.GameId, gameId, StringComparison.Ordinal))
                {
                    profile = p;
                    return true;
                }
            return false;
        }
    }
}
