using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 假人动作与速度口径模型（2026-10-19 玩家反馈三连修：太快 / 一直跳 / 一直躺）。
    ///
    /// 1) 速度上限：高强度综合局 SpawnConfig.Speed=7 × FastMoving 2.4 ≈ 16.8 m/s，
    ///    而玩家冲刺仅 7（FPSController._moveSpeed 5 × SPRINT_SPEED 1.4）——玩家反馈
    ///    "后面的训练有的假人移动太快"。统一封顶 6.5（略低于冲刺：追得上、打得中）；
    ///    Mirror/AntiMirror 位移由玩家驱动不走 _speed，不受此上限影响。
    /// 2) 跳跃靶节奏：旧实现原地连跳（歇 0.6~1.5s 就跳，滞空占比≈45%），玩家反馈"一直跳"；
    ///    改为"站定 → 助跑 → 起跳"循环，滞空占比降到约两成，起跳保留助跑水平惯性
    ///   （"跑着跳跃、跑跑跳跳相结合"）。落地一律钳回地面锚点，永不钻地。
    /// 3) 动作混合（趴靶）：旧 Prone 档全程趴着，玩家反馈"不要一直躺着"；
    ///    改为站/走为主（约七成时间）、趴/跳小比例（约三成）的加权状态机。
    ///
    /// 纯函数、无 Unity 运行时依赖，门禁直接断言口径（见 Tests/TargetActionModelTests）——
    /// 与 AggressiveFireModel / MirrorBehavior 同风格：模型自管口径与默认档，Target 只负责执行。
    /// </summary>
    public static class TargetActionModel
    {
        // ---- 1) 速度上限 ----
        /// <summary>假人有效移动速度上限（m/s）。玩家步行 5 / 冲刺 7，上限取 6.5。</summary>
        public const float MaxEffectiveSpeed = 6.5f;

        /// <summary>有效速度 = 基础速度 × 档案倍率，封顶 <see cref="MaxEffectiveSpeed"/>。</summary>
        public static float ClampSpeed(float speed, float scale) =>
            Mathf.Min(speed * scale, MaxEffectiveSpeed);

        // ---- 2) 跳跃靶：站定 → 助跑 → 起跳 ----
        /// <summary>起跳初速（m/s）：跳高 ≈0.9m、滞空 ≈0.86s（与旧版一致，只改节奏不改弹道手感）。</summary>
        public const float JumpVelY = 4.2f;
        /// <summary>滞空期水平速度 = 助跑速度 × 此值（"跑着跳跃"：起跳不归零水平动量）。</summary>
        public const float JumpAirHorizFactor = 0.75f;
        /// <summary>落地后站定时长区间（秒）——"不要一直跳"的第一道间隔。
        /// 下限 1.0 保证最坏情况（最短站定+最短助跑）滞空占比 ≈30% ≤ 1/3（门禁契约）。</summary>
        public const float RestMin = 1.0f, RestMax = 1.8f;
        /// <summary>每段助跑时长区间（秒）——"跑跑跳跳相结合"的跑动段。</summary>
        public const float RunMin = 1.0f, RunMax = 2.0f;

        // ---- 3) 动作混合（趴靶 Mixed）----
        /// <summary>混合靶的动作类型：站定 / 走位 / 趴下 / 原地小跳。</summary>
        public enum MixedAction { Stand, Move, Lie, Hop }

        // 权重：移动 + 静止 ≈ 70%（大部分时间），趴 + 跳 ≈ 30%（小比例动作）。
        public const float WeightStand = 0.36f;
        public const float WeightMove = 0.34f;
        public const float WeightLie = 0.18f;
        public const float WeightHop = 0.12f;

        /// <summary>站定时长区间（秒）。</summary>
        public const float StandMin = 1.0f, StandMax = 2.5f;
        /// <summary>走位时长区间（秒）。</summary>
        public const float MoveMin = 1.0f, MoveMax = 2.5f;
        /// <summary>趴下时长区间（秒）。</summary>
        public const float LieMin = 1.5f, LieMax = 3.5f;
        /// <summary>混合靶走位速度 = 有效速度 × 此值（慢跑，比移动靶温和）。</summary>
        public const float MixedMoveSpeedFactor = 0.6f;

        /// <summary>按 [0,1) 随机数抽下一个混合动作（阈值与权重常量一一对应，便于门禁断言）。</summary>
        public static MixedAction Pick(float roll)
        {
            if (roll < WeightStand) return MixedAction.Stand;
            if (roll < WeightStand + WeightMove) return MixedAction.Move;
            if (roll < WeightStand + WeightMove + WeightLie) return MixedAction.Lie;
            return MixedAction.Hop;
        }
    }
}
