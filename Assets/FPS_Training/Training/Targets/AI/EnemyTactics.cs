using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>敌人可选战术行为。</summary>
    public enum EnemyAction
    {
        /// <summary>兜底：待在掩体后（不可见/无敌情时的默认）</summary>
        HoldCover = 0,
        /// <summary>开火（可看见玩家时）</summary>
        Shoot,
        /// <summary>扔手雷（玩家躲在掩体后时用，逼位）</summary>
        Grenade,
        /// <summary>丢烟雾弹（残血暴露时撤退用）</summary>
        Smoke,
        /// <summary>去捡血包（残血且附近有包）</summary>
        SeekHealth,
        /// <summary>绕侧翼（未被发现时包抄）</summary>
        Flank,
        /// <summary>换掩体（在同一位置交火过久时）</summary>
        Reposition,
        /// <summary>突进（玩家看不见我时压上去）</summary>
        Advance,
        /// <summary>闪避（刚被命中时的短促横向冲刺）</summary>
        Evade
    }

    /// <summary>
    /// 决策输入快照（每 0.25s 由 EnemyBrain 采集一次）。纯数据，便于单测直接构造。
    /// </summary>
    public struct EnemyContext
    {
        public EnemyAiProfile Profile;
        /// <summary>当前是否能看见玩家（视野锥 + 无掩体遮挡 + 无烟雾遮挡）。</summary>
        public bool CanSeePlayer;
        /// <summary>记忆期内知道玩家在哪（含当前可见）。失去视野后仍保留 MemorySec。</summary>
        public bool PlayerKnownRecently;
        /// <summary>玩家是否正看着我（决定能否偷袭 / 包抄）。</summary>
        public bool PlayerSeesMe;
        /// <summary>到玩家的距离 m。</summary>
        public float Distance;
        /// <summary>自身血量比例 0~1。</summary>
        public float HpRatio;
        /// <summary>近 0.4s 内被命中（触发闪避）。</summary>
        public bool HitRecently;
        /// <summary>玩家正在换弹（突进/扔雷的窗口）。</summary>
        public bool PlayerReloading;
        /// <summary>手雷冷却已好。</summary>
        public bool GrenadeReady;
        /// <summary>烟雾冷却已好。</summary>
        public bool SmokeReady;
        /// <summary>8m 内有可用血包。</summary>
        public bool HasHealthPackNearby;
        /// <summary>距上次换掩体过去了多少秒（冷却内压制 Reposition，防抽搐乱窜）。</summary>
        public float SinceRepositionSec;
        /// <summary>已在同一位置交火多少秒。</summary>
        public float SinceEngagedSec;
    }

    /// <summary>
    /// 敌人战术效用评分（2026-10-20 战术对抗，设计文档 §5.3）。
    ///
    /// 为什么用效用评分（Utility）而不是硬状态机：
    /// ① 做"狡诈"会状态爆炸（假探头/扔雷/丢烟/抢包/绕后 的组合态太多）；
    /// ② 调难度 = 调权重，加新行为 = 加一个评分函数，可维护性远高于状态迁移表；
    /// ③ 评分是纯函数 → headless 可单测、同输入同输出（可复现），是本项目测试惯例。
    /// </summary>
    public static class EnemyTactics
    {
        /// <summary>手雷基础分（按档位）：新兵 45 / 老兵 60 / 精英 75。</summary>
        public const float GrenadeBaseRecruit = 45f;
        public const float GrenadeBaseVeteran = 60f;
        public const float GrenadeBaseElite = 75f;

        /// <summary>手雷适用距离区间 m（太近会炸自己，太远够不着）。
        /// 上限 26 是敌人出手速度 20m/s 的理论射程（400/15.7≈25.5m）之内的保守值——
        /// 超过就解不出弹道，AI 会放弃投掷（设计文档 §5.6 护栏）。</summary>
        public const float GrenadeMinDist = 8f;
        public const float GrenadeMaxDist = 26f;

        /// <summary>玩家换弹时"扔雷/突进"的加成（惩罚玩家在错误时机换弹）。</summary>
        public const float ReloadWindowBonus = 1.6f;

        /// <summary>换掩体冷却（秒）：冷却内 Reposition 分 ×0.3，防止敌人在两掩体间抽搐乱窜。</summary>
        public const float RepositionCooldownSec = 3f;
        private const float RepositionCooldownFactor = 0.3f;

        /// <summary>闪避优先级高于交火：被打中先躲，再打。</summary>
        public const float EvadeScore = 95f;

        // 平手时的固定优先级（数组顺序 = 优先级）：保证同输入同输出，可复现
        private static readonly EnemyAction[] Priority =
        {
            EnemyAction.Evade,
            EnemyAction.SeekHealth,
            EnemyAction.Smoke,
            EnemyAction.Shoot,
            EnemyAction.Grenade,
            EnemyAction.Advance,
            EnemyAction.Flank,
            EnemyAction.Reposition,
            EnemyAction.HoldCover
        };

        /// <summary>单个行为的效用分（不满足条件返回 0 = 不可选）。</summary>
        public static float Score(EnemyAction action, in EnemyContext c)
        {
            var p = c.Profile;
            switch (action)
            {
                case EnemyAction.HoldCover:
                    return 30f;

                case EnemyAction.Shoot:
                    if (!c.CanSeePlayer) return 0f;
                    // 距离衰减：贴脸 100，视距边缘 40。
                    // 刻意不给"受击后 ×1.3"——受击已由 Evade 独立表达，
                    // 再给开火加成会让 Evade 永远抢不过 Shoot，表现为"挨打也不躲"。
                    var d01 = p.ViewDist > 0f ? Mathf.Clamp01(c.Distance / p.ViewDist) : 0f;
                    return 100f * (1f - 0.6f * d01);

                case EnemyAction.Grenade:
                    if (!p.UseGadgets || !c.GrenadeReady || !c.PlayerKnownRecently) return 0f;
                    if (c.Distance < GrenadeMinDist || c.Distance > GrenadeMaxDist) return 0f;
                    var s = GrenadeBaseFor(p.Tier);
                    // 玩家看得见 = 直接用枪更划算；躲起来了才值得用雷逼位
                    if (c.CanSeePlayer) s *= 0.5f;
                    if (c.PlayerReloading) s *= ReloadWindowBonus;
                    return s;

                case EnemyAction.Smoke:
                    if (!p.UseGadgets || !c.SmokeReady || !c.CanSeePlayer) return 0f;
                    return c.HpRatio < 0.4f ? 70f : 0f;

                case EnemyAction.SeekHealth:
                    if (!p.UseHealthPack || !c.HasHealthPackNearby) return 0f;
                    return c.HpRatio < 0.5f ? 90f : 0f;

                case EnemyAction.Flank:
                    // 仅在"看不见玩家"时成立：能看见就是直接对枪，绕路反而是放弃自己的射击线
                    if (!p.CanFlank || c.CanSeePlayer || !c.PlayerKnownRecently || c.PlayerSeesMe) return 0f;
                    return c.Distance >= 20f && c.HpRatio > 0.6f ? 50f : 0f;

                case EnemyAction.Reposition:
                    // 只按"交火过久"触发：被命中已由 Evade 表达，共用会互相遮蔽
                    if (c.SinceEngagedSec <= 4f) return 0f;
                    return 55f * (c.SinceRepositionSec < RepositionCooldownSec
                        ? RepositionCooldownFactor
                        : 1f);

                case EnemyAction.Advance:
                    // 突进 = 趁玩家躲在掩体后（我看不见他）压上去。
                    // 能看见玩家时压上去毫无意义（已经能打了），被玩家盯着也不该送。
                    // 与 Flank 以 20m 互斥：近了压上去，远了绕侧翼包抄。
                    if (c.CanSeePlayer || !c.PlayerKnownRecently || c.PlayerSeesMe) return 0f;
                    if (c.HpRatio <= 0.7f || c.Distance >= 20f) return 0f;
                    return 65f * (c.PlayerReloading ? ReloadWindowBonus : 1f);

                case EnemyAction.Evade:
                    return c.HitRecently ? EvadeScore : 0f;

                default:
                    return 0f;
            }
        }

        /// <summary>取分最高的行为（平手按 Priority 数组顺序，保证可复现）。</summary>
        public static EnemyAction PickBest(in EnemyContext c)
        {
            var best = EnemyAction.HoldCover;
            var bestScore = Score(EnemyAction.HoldCover, in c);
            for (var i = 0; i < Priority.Length; i++)
            {
                var a = Priority[i];
                var s = Score(a, in c);
                // 严格大于：靠前的优先级在平手时胜出
                if (s > bestScore)
                {
                    bestScore = s;
                    best = a;
                }
            }
            return best;
        }

        /// <summary>手雷基础分（按档位；未知档回落新兵档）。</summary>
        public static float GrenadeBaseFor(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Veteran: return GrenadeBaseVeteran;
                case EnemyTier.Elite: return GrenadeBaseElite;
                default: return GrenadeBaseRecruit;
            }
        }
    }
}
