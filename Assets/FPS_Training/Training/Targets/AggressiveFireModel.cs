using FPS_Training.Core.Character;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 攻击型靶的命中率模型与默认调参（纯静态、无 MonoBehaviour / 无随机，可单测）。
    ///
    /// 背景（计划 6.4-1）：遮挡判定落地后掩体已能保命，但开阔地对射仍是"开火即必中"，
    /// 2 个攻击靶 × 均伤 10 ÷ 2s ≈ 10 DPS，玩家约 9~12 秒阵亡，300s 生存不可能。
    /// 此处补上三件事：
    ///   ① 数值调参：单发伤害 4~8、开火间隔 2.0~3.5s、首发宽限 ≥2.5s（默认档常量见下）；
    ///   ② 命中率模型：距离越远越打不准、玩家移动/蹲/趴降低被命中率（趴姿收益最大）；
    ///   ③ 期望 DPS 估算：供平衡性单测固化"开阔地不致死"这一约束。
    /// </summary>
    public static class AggressiveFireModel
    {
        // —— ① 默认调参（TargetProfile 对应字段 <=0 时取这里）——
        public const float DefaultDamageMin = 4f;
        public const float DefaultDamageMax = 8f;
        public const float DefaultIntervalMin = 2.0f;
        public const float DefaultIntervalMax = 3.5f;
        public const float DefaultFirstDelayMin = 2.5f;
        public const float DefaultFirstDelayMax = 4.0f;

        // —— ② 命中率模型参数 ——
        public const float BaseChance = 0.8f;      // 站姿静止、近距离的基准命中率
        public const float NearDistance = 10f;     // 该距离内无距离衰减
        public const float FarDistance = 45f;      // 该距离外吃满距离衰减
        public const float FarPenalty = 0.45f;     // 最远距离处命中率的衰减比例
        public const float MoveRefSpeed = 6f;      // 参考移动速度（m/s），达到即吃满移动衰减
        public const float MovePenalty = 0.3f;     // 全速移动时的命中率衰减比例
        public const float CrouchMultiplier = 0.8f; // 蹲姿被命中率（受弹面积更小）
        public const float ProneMultiplier = 0.55f; // 趴姿被命中率（身体平躺，最难打中）
        public const float MinChance = 0.15f;      // 下限：永远不会"完全打不中"
        public const float MaxChance = 0.9f;       // 上限：永远不会"必中"

        /// <summary>
        /// 攻击型靶一次开火命中玩家的概率。
        /// </summary>
        /// <param name="distance">靶与玩家的距离（米）</param>
        /// <param name="playerSpeed">玩家水平移动速度（m/s）</param>
        /// <param name="playerStance">玩家姿态（站/蹲/趴）</param>
        public static float Chance(float distance, float playerSpeed, Stance playerStance)
        {
            float distT = Mathf.Clamp01((distance - NearDistance) / (FarDistance - NearDistance));
            float distMul = 1f - FarPenalty * distT;
            float moveMul = 1f - MovePenalty * Mathf.Clamp01(playerSpeed / MoveRefSpeed);
            float stanceMul = playerStance == Stance.Prone
                ? ProneMultiplier
                : (playerStance == Stance.Crouch ? CrouchMultiplier : 1f);
            return Mathf.Clamp(BaseChance * distMul * moveMul * stanceMul, MinChance, MaxChance);
        }

        /// <summary>单个攻击靶的期望每秒伤害（命中率 × 均伤 ÷ 均间隔），用于平衡性断言。</summary>
        public static float ExpectedDps(float chance, float damageMin, float damageMax,
            float intervalMin, float intervalMax)
        {
            float damage = (damageMin + damageMax) * 0.5f;
            float interval = Mathf.Max(0.01f, (intervalMin + intervalMax) * 0.5f);
            return chance * damage / interval;
        }

        /// <summary>取整条档案的期望 DPS（伤害/间隔未在档案里配置时回落到默认档）。</summary>
        public static float ExpectedDps(TargetProfile profile, float chance)
        {
            float dmgMin = profile.DamageMin > 0f ? profile.DamageMin : DefaultDamageMin;
            float dmgMax = profile.DamageMax > 0f ? profile.DamageMax : DefaultDamageMax;
            float iMin = profile.FireIntervalMin > 0f ? profile.FireIntervalMin : DefaultIntervalMin;
            float iMax = profile.FireIntervalMax > 0f ? profile.FireIntervalMax : DefaultIntervalMax;
            return ExpectedDps(chance, dmgMin, dmgMax, iMin, iMax);
        }
    }
}
