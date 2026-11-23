using FPS_Training.Debugging;

namespace FPS_Training.Training.Modes
{
    /// <summary>训练结束类型（三分法）：限时 / 有目标 / 对抗（无限时）</summary>
    public enum TrainingEndType
    {
        /// <summary>倒计时到即结束（默认，沿用旧 DurationSec 行为）</summary>
        Timed = 0,
        /// <summary>达到特定目标即结束</summary>
        Goal,
        /// <summary>无限时对抗：被击杀/命数耗尽即结算（可设软上限兜底）</summary>
        Survival
    }

    /// <summary>目标类型（v1 支持，依据用户 2026-10-12 选定）</summary>
    public enum GoalKind
    {
        /// <summary>累计击杀达到 N</summary>
        Kills = 0,
        /// <summary>命中率 ≥ GoalValue（0~1）</summary>
        Accuracy,
        /// <summary>最高连击 ≥ GoalValue</summary>
        Combo,
        /// <summary>平均反应 ≤ GoalValue（ms）</summary>
        ReactionUnder,
        /// <summary>限时内击杀 N（目标 + 时限双触发）</summary>
        TimedKills
    }

    /// <summary>
    /// 统一训练结束规则（数据驱动，作为 TrainingModeConfig.EndRule 注入）。
    /// </summary>
    public struct TrainingEndRule
    {
        public TrainingEndType Type;
        public GoalKind GoalKind;
        /// <summary>目标阈值（Kills 个数 / Accuracy 0~1 / Combo 数 / ReactionUnder ms / TimedKills 个数）</summary>
        public float GoalValue;
        /// <summary>时限（秒）：Timed/Goal 用；0 表示沿用 TrainingModeConfig.DurationSec 兜底</summary>
        public float TimeLimit;
        /// <summary>Survival：复活次数（0=单命即死）</summary>
        public int Lives;
        /// <summary>Survival 兜底最长时长（秒）；0 表示不兜底</summary>
        public float SoftCapSec;

        public static TrainingEndRule Timed(float timeLimit) => new TrainingEndRule { Type = TrainingEndType.Timed, TimeLimit = timeLimit };

        /// <summary>
        /// 目标型结束规则。阈值缺省（&lt;=0）时回退到该目标类型的默认阈值。
        /// 原因：达标判定是"当前值 &gt;= GoalValue"，若配置漏写 GoalValue 就是 0 &gt;= 0 ——
        /// 开局第一帧即判达标（Victory）并立刻结算，训练计划里这样的步骤等于整节被跳过。
        /// </summary>
        public static TrainingEndRule Goal(GoalKind kind, float value, float timeLimit = 0f)
        {
            if (value <= 0f)
            {
                value = DefaultGoalValue(kind);
                GameDebugger.Warn("Mode", $"目标型结束规则（{kind}）未配置 GoalValue，回退默认阈值 {value}（否则开局第一帧即判达标）");
            }
            return new TrainingEndRule { Type = TrainingEndType.Goal, GoalKind = kind, GoalValue = value, TimeLimit = timeLimit };
        }

        /// <summary>各目标类型的兜底阈值（配置漏写 GoalValue 时使用；单位见 <see cref="GoalValue"/>）</summary>
        public static float DefaultGoalValue(GoalKind kind)
        {
            switch (kind)
            {
                case GoalKind.Accuracy: return 0.5f;       // 命中率 50%
                case GoalKind.ReactionUnder: return 600f;  // 平均反应 600ms 以内
                case GoalKind.Combo: return 5f;            // 最高连击 5
                default: return 10f;                       // Kills / TimedKills：10 杀
            }
        }
        public static TrainingEndRule Survival(int lives, float softCapSec)
            => new TrainingEndRule { Type = TrainingEndType.Survival, Lives = lives, SoftCapSec = softCapSec };
    }
}
