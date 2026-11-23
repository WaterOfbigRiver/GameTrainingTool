using FPS_Training.Core.Character;
using UnityEngine;

namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 综合战术胜负判定（从 TrainingFlowController 抽出，便于单元测试）。
    /// 以"是否阵亡 + 剩余血量比例 + 击杀数"综合评定：
    ///   阵亡        = 失败(Defeat)
    ///   生存且 merit ≥ MeritThreshold = 胜利(Victory)
    ///   生存但一般   = 正常完成(Completed)
    /// merit = 血量比×0.5 + 归一化击杀×0.5（KillTarget 杀为"优秀"基准）。
    /// T5⑤（2026-10-16）：直接产出统一结果状态 OutcomeState，WinLoseState 双轨已删。
    /// </summary>
    public static class ComprehensiveOutcomeEvaluator
    {
        public const float KillTarget = 25f;       // 优秀击杀基准（5 分钟多目标混编，节奏中等）
        public const float MeritThreshold = 0.6f;  // 生存且综合表现达标线

        public static OutcomeState Evaluate(TrainingSessionResult result, IPlayerHealth playerHealth)
        {
            if (result.Score.Kills < 0) { /* 防御性：不应发生 */ }

            float hp = playerHealth != null ? playerHealth.Hp : 0f;
            float maxHp = playerHealth != null ? playerHealth.MaxHp : 1f;
            bool survived = hp > 0f;
            float hpRatio = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            float killScore = Mathf.Clamp01((float)result.Score.Kills / KillTarget);
            float merit = hpRatio * 0.5f + killScore * 0.5f;

            if (!survived) return OutcomeState.Defeat;
            if (merit >= MeritThreshold) return OutcomeState.Victory;
            return OutcomeState.Completed;
        }
    }
}
