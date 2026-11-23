using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 爆炸伤害模型（2026-10-20 战术对抗，设计文档 §3.4）。纯静态函数，headless 可单测。
    ///
    /// 刻意不走 <c>TrainingSession.ZoneDamage</c>：那是"部位 × 武器配方"的枪械口径，
    /// 对 BodyPart.None 会回落到 BaseDamage，语义完全不对。手雷走独立的距离衰减 + 掩体系数。
    /// </summary>
    public static class Explosion
    {
        /// <summary>
        /// 距离衰减：爆心 = MaxDamage，边缘 = MaxDamage × MinDamageRatio，线性插值；半径外恒为 0。
        /// 单调不增是门禁断言项（近距离伤害必须 ≥ 远距离）。
        /// </summary>
        public static float DamageAt(float distance, in ThrowableDef def)
        {
            if (def.BlastRadius <= 0f || def.MaxDamage <= 0f) return 0f;
            if (distance >= def.BlastRadius) return 0f;
            var t = Mathf.Clamp01(distance / def.BlastRadius);
            return def.MaxDamage * (1f - t * (1f - Mathf.Clamp01(def.MinDamageRatio)));
        }

        /// <summary>目标是否在杀伤半径内（水平+竖直的欧氏距离，与衰减口径一致）。</summary>
        public static bool IsInBlast(Vector3 victimPos, Vector3 center, in ThrowableDef def)
            => def.BlastRadius > 0f && Vector3.Distance(victimPos, center) < def.BlastRadius;

        /// <summary>
        /// 掩体衰减：爆心→目标之间被 Environment 层挡住时伤害 × CoverDamageRatio。
        /// 不归零是刻意的——归零会让"隔一面薄墙站着"变成绝对安全，玩家会觉得爆炸没有存在感。
        /// </summary>
        public static float ApplyCover(float damage, bool blockedByCover, in ThrowableDef def)
            => blockedByCover ? damage * Mathf.Clamp01(def.CoverDamageRatio) : damage;

        /// <summary>一步算出最终伤害（距离衰减 + 掩体）。</summary>
        public static float Resolve(float distance, bool blockedByCover, in ThrowableDef def)
            => ApplyCover(DamageAt(distance, in def), blockedByCover, in def);
    }
}
