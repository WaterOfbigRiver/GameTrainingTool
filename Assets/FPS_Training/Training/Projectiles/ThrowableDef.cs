using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>投掷物种类。</summary>
    public enum ThrowableKind
    {
        /// <summary>手雷（弹跳 + 引信 + 范围伤害）</summary>
        Frag = 0,
        /// <summary>烟雾弹（起雾 + 膨胀 + 遮蔽视线）</summary>
        Smoke = 1
    }

    /// <summary>
    /// 投掷物数值档案（2026-10-20 战术对抗，见《战术对抗系统设计文档_20261020.md》§3）。
    /// 纯数据 struct（C# 9 不允许字段初始化器，默认值一律由静态预设提供）。
    /// 两类共用一个结构：Frag 消费引信/爆炸段，Smoke 消费烟雾段，互不干扰。
    /// </summary>
    public struct ThrowableDef
    {
        public ThrowableKind Kind;

        // —— 两类共用 ——
        /// <summary>出手初速 m/s（玩家按相机朝向，敌人按弹道解算）。</summary>
        public float ThrowSpeed;
        /// <summary>碰撞半径 m（自定义运动学积分用，不进物理引擎）。</summary>
        public float Radius;

        // —— Frag ——
        /// <summary>引信时长（秒）：出手即开始倒计时，到点爆炸。</summary>
        public float FuseSec;
        /// <summary>爆炸杀伤半径 m。</summary>
        public float BlastRadius;
        /// <summary>爆心伤害。</summary>
        public float MaxDamage;
        /// <summary>边缘伤害占爆心伤害的比例（线性衰减终点）。</summary>
        public float MinDamageRatio;
        /// <summary>被掩体挡住时的伤害系数（不归零，避免"隔薄墙完全无伤"过于宽容）。</summary>
        public float CoverDamageRatio;
        /// <summary>是否伤及投掷者自己（玩家手雷自伤；敌雷不伤敌人）。</summary>
        public bool SelfDamage;

        // —— Smoke ——
        /// <summary>起雾延迟（秒）。2026-10-22 起雾时机改为「落地（IsResting）才触发」——
        /// 旧实现出手即倒计时，抛高时会在空中开花；本字段现仅计入 SmokeLifeSec 寿命口径。</summary>
        public float SmokeGrowSec;
        /// <summary>起雾膨胀到满半径的时长（秒）。</summary>
        public float SmokeExpandSec;
        /// <summary>满半径维持时长（秒）。</summary>
        public float SmokeHoldSec;
        /// <summary>淡出时长（秒）。</summary>
        public float SmokeFadeSec;
        /// <summary>起雾时的初始半径 m。</summary>
        public float SmokeMinRadius;
        /// <summary>膨胀终态半径 m（遮蔽判定用此值）。</summary>
        public float SmokeMaxRadius;
        /// <summary>满半径维持期的峰值不透明度 0~1。</summary>
        public float SmokeOpacity;

        /// <summary>结构合法性（防手改数据 / 未初始化 struct 直接参与运算）。</summary>
        public bool IsValid =>
            ThrowSpeed > 0.01f && Radius > 0f
            && (Kind != ThrowableKind.Frag
                || (FuseSec > 0f && BlastRadius > 0f && MaxDamage > 0f))
            && (Kind != ThrowableKind.Smoke
                || (SmokeMaxRadius > 0f && SmokeHoldSec > 0f));

        // ===== 预设 =====

        /// <summary>玩家手雷：引信 3s（短、进攻性强）、半径 5m、爆心 100。
        /// 出手 22m/s → 理论射程 v²/g = 484/15.7 ≈ 30.8m（够扔到掩体后）。</summary>
        public static ThrowableDef PlayerFrag => new ThrowableDef
        {
            Kind = ThrowableKind.Frag,
            ThrowSpeed = 22f,
            Radius = 0.12f,
            FuseSec = 3.0f,
            BlastRadius = 5f,
            MaxDamage = 100f,
            MinDamageRatio = 0.25f,
            CoverDamageRatio = 0.25f,
            SelfDamage = true,
            SmokeMinRadius = 0.5f,
            SmokeMaxRadius = 3.5f,
            SmokeOpacity = 0.85f
        };

        /// <summary>
        /// 敌人手雷：引信 3.5s（比玩家的更长，给玩家"看见→跑开"的窗口）、
        /// 半径 4.5m、爆心 70（低于玩家的，避免远处一发致残）。不伤投掷者。
        /// </summary>
        public static ThrowableDef EnemyFrag => new ThrowableDef
        {
            Kind = ThrowableKind.Frag,
            // 20m/s → 射程 400/15.7 ≈ 25.5m，略短于玩家，保证玩家能"扔得比敌人远"
            ThrowSpeed = 20f,
            Radius = 0.12f,
            FuseSec = 3.5f,
            BlastRadius = 4.5f,
            MaxDamage = 70f,
            MinDamageRatio = 0.25f,
            CoverDamageRatio = 0.25f,
            SelfDamage = false,
            SmokeMinRadius = 0.5f,
            SmokeMaxRadius = 3.5f,
            SmokeOpacity = 0.85f
        };

        /// <summary>玩家烟雾弹：延迟 1s 起雾、2s 膨胀到 3.5m、维持 10s、2s 淡出。</summary>
        public static ThrowableDef PlayerSmoke => Smoke(1.0f, 2.0f, 10f, 2.0f);

        /// <summary>敌人烟雾弹：起雾更快（0.8s），维持略短（8s）——撤退用，不给玩家长时致盲。</summary>
        public static ThrowableDef EnemySmoke => Smoke(0.8f, 1.6f, 8f, 1.5f);

        /// <summary>烟雾弹构造器（与手雷共用结构，只填烟雾段 + 通用段）。</summary>
        public static ThrowableDef Smoke(float grow, float expand, float hold, float fade) => new ThrowableDef
        {
            Kind = ThrowableKind.Smoke,
            // 烟雾弹扔的是"自己脚下/前方一小段"，18m/s → 射程 ≈ 20.6m 足够
            ThrowSpeed = 18f,
            Radius = 0.12f,
            FuseSec = 0f,        // 烟雾弹无引信（起雾时间由 SmokeGrowSec 决定）
            BlastRadius = 0f,
            MaxDamage = 0f,
            MinDamageRatio = 0f,
            CoverDamageRatio = 0f,
            SelfDamage = false,
            SmokeGrowSec = grow,
            SmokeExpandSec = expand,
            SmokeHoldSec = hold,
            SmokeFadeSec = fade,
            SmokeMinRadius = 0.5f,
            SmokeMaxRadius = 3.5f,
            SmokeOpacity = 0.85f
        };

        /// <summary>烟雾弹总生命周期（秒）：起雾 + 膨胀 + 维持 + 淡出。</summary>
        public float SmokeLifeSec => SmokeGrowSec + SmokeExpandSec + SmokeHoldSec + SmokeFadeSec;
    }
}
