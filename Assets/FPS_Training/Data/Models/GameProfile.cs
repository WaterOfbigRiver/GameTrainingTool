using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 按游戏预设联动（M2）：单款目标游戏的推荐配置（纯数据模型）。
    /// 数据源：StreamingAssets/config/gameprofiles.json（外置优先，缺失/损坏回落 GameProfileLibrary 内置表）。
    /// 硬约束：纯 JSON 配置，不含任何运行时脚本；换算系数不在本类出现（唯一事实源在 SensitivityConverter）。
    /// </summary>
    [Serializable]
    public class GameProfile
    {
        /// <summary>游戏 id（与 SensitivityConverter.SupportedGames 对齐：cs2/apex/valorant/deltaforce），同时作为预设主键。</summary>
        public string GameId;
        /// <summary>本地化显示名：中文源文案即 Localization key（如「三角洲行动」），各语言包按 key 提供译文。</summary>
        public string DisplayName;
        /// <summary>建议水平 FOV（与 GameSettings.FOV 同语义：水平视野）。</summary>
        public float FovSuggested;
        /// <summary>建议 cm/360：套用时按当前 DPI 反推灵敏度（不直接存灵敏度值，避免与 DPI 耦合）。</summary>
        public float CmPer360Suggested;
        /// <summary>推荐训练计划 id（套用时记录为当前选中计划，不自动开训）。</summary>
        public string RecommendedPlanId;
        /// <summary>进局场景参数叠加层（0 = 不覆盖；详见 <see cref="GameProfileScenarioOverride"/>）。</summary>
        public GameProfileScenarioOverride DefaultScenario;

        /// <summary>
        /// 进局组装点对场景「0 = 沿用模式默认」字段做叠加的预设值。
        /// 各字段 0 = 不覆盖（沿用场景自带显式值）；叠加只填 0 值字段，产新实例、不改场景库注册表对象。
        /// </summary>
        [Serializable]
        public class GameProfileScenarioOverride
        {
            public float targetSpeed;
            public int targetCount;
            public float spawnArcHalfDeg;
            public float durationSec;
            /// <summary>保留字段：当前无进局消费点（难度仅展示层用），解析保存但不叠加。</summary>
            public int difficulty;
        }
    }
}
