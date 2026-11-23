namespace FPS_Training.Training.Targets
{
    /// <summary>敌人 AI 档位。</summary>
    public enum EnemyTier
    {
        /// <summary>AI 关闭（既有 13 种 TargetBehavior 全部走此值 → 零变更）</summary>
        None = 0,
        /// <summary>新兵：反应慢、命中低、不用道具</summary>
        Recruit = 1,
        /// <summary>老兵：会手雷 / 烟雾 / 绕侧翼</summary>
        Veteran = 2,
        /// <summary>精英：全套（手雷 + 烟雾 + 抢血包 + 绕侧翼）</summary>
        Elite = 3
    }

    /// <summary>
    /// 敌人 AI 档案（2026-10-20 战术对抗，设计文档 §5.1）。
    /// 单独成 struct 而不塞进 <c>TargetProfile</c>：后者已经 10+ 字段且被 12 个预设共享，
    /// 再堆 AI 参数会让"只想改移动行为"的调用方被迫填一堆无关字段；
    /// 零值 = Tier.None = 不启用 AI，既有档案零变更（满足自定义地图文档的"零回归"口径）。
    /// </summary>
    public struct EnemyAiProfile
    {
        public EnemyTier Tier;
        /// <summary>会扔手雷 / 烟雾弹。</summary>
        public bool UseGadgets;
        /// <summary>残血时会去捡血包。</summary>
        public bool UseHealthPack;
        /// <summary>会绕侧翼（未被发现时包抄到玩家侧后方）。</summary>
        public bool CanFlank;
        /// <summary>从"看见玩家"到打第一枪的反应延迟（秒）。</summary>
        public float ReactionSec;
        /// <summary>命中率倍率，乘在 AggressiveFireModel.Chance 结果上（不另起命中模型）。</summary>
        public float AccuracyScale;
        /// <summary>手雷冷却（秒）。</summary>
        public float GrenadeCdSec;
        /// <summary>烟雾冷却（秒）。</summary>
        public float SmokeCdSec;
        /// <summary>视野锥总角度（度）。</summary>
        public float ViewAngleDeg;
        /// <summary>视距 m。</summary>
        public float ViewDist;
        /// <summary>失去视野后仍记得玩家最后已知位置的时长（秒）。</summary>
        public float MemorySec;

        /// <summary>是否启用战术 AI（Tier=None 即不启用）。</summary>
        public bool Enabled => Tier != EnemyTier.None;

        /// <summary>合法性（防手改数据）：启用时必须给出正的反应/视距参数。</summary>
        public bool IsValid =>
            !Enabled
            || (ReactionSec > 0f && ViewDist > 0f && ViewAngleDeg > 0f && AccuracyScale > 0f);

        /// <summary>不启用 AI（TargetProfile 的默认零值即它）。</summary>
        public static EnemyAiProfile Off => new EnemyAiProfile
        {
            Tier = EnemyTier.None, ReactionSec = 0f, AccuracyScale = 1f
        };

        /// <summary>新兵：只会站着打，反应慢、枪法差。</summary>
        public static EnemyAiProfile Recruit => new EnemyAiProfile
        {
            Tier = EnemyTier.Recruit,
            UseGadgets = false, UseHealthPack = false, CanFlank = false,
            ReactionSec = 0.60f, AccuracyScale = 0.60f,
            GrenadeCdSec = 12f, SmokeCdSec = 18f,
            ViewAngleDeg = 120f, ViewDist = 45f, MemorySec = 2f
        };

        /// <summary>老兵：会手雷 + 烟雾 + 绕侧翼。</summary>
        public static EnemyAiProfile Veteran => new EnemyAiProfile
        {
            Tier = EnemyTier.Veteran,
            UseGadgets = true, UseHealthPack = false, CanFlank = true,
            ReactionSec = 0.35f, AccuracyScale = 0.85f,
            GrenadeCdSec = 10f, SmokeCdSec = 18f,
            ViewAngleDeg = 120f, ViewDist = 45f, MemorySec = 3f
        };

        /// <summary>精英：全套手段，含残血抢血包。</summary>
        public static EnemyAiProfile Elite => new EnemyAiProfile
        {
            Tier = EnemyTier.Elite,
            UseGadgets = true, UseHealthPack = true, CanFlank = true,
            ReactionSec = 0.22f, AccuracyScale = 1.00f,
            GrenadeCdSec = 8f, SmokeCdSec = 14f,
            ViewAngleDeg = 130f, ViewDist = 50f, MemorySec = 4f
        };

        /// <summary>按档位取预设（未知档回落新兵）。</summary>
        public static EnemyAiProfile Of(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Veteran: return Veteran;
                case EnemyTier.Elite: return Elite;
                case EnemyTier.Recruit: return Recruit;
                default: return Off;
            }
        }
    }
}
