using System;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 被击中的身体部位（由靶体按命中点世界高度分区判定）
    /// </summary>
    public enum BodyPart
    {
        None,    // 未命中 / 未知部位
        Head,    // 脑袋：伤害最高（≈爆头）
        Chest,   // 胸部：标准伤害
        Abdomen, // 腹部：略低于胸部
        Arm,     // 手臂（四肢）：低伤害
        Leg      // 腿/脚（四肢）：最低伤害
    }

    /// <summary>
    /// 命中结果（在 IShootingService.Cast / IWeaponService.Fire 后填充）
    ///
    /// 扩展字段（不破坏既有调用方，旧代码不读取这些字段时默认为零值）：
    /// - <see cref="HitZone"/>  命中部位（仅命中靶体时有意义）
    /// - <see cref="Damage"/>   本次命中造成的实际伤害（已乘部位倍率）
    /// - <see cref="WasBlocked"/> 子弹被掩体/环境物挡下（非靶体命中）
    /// - <see cref="Blocker"/>  挡下子弹的环境物
    /// </summary>
    public struct HitResult
    {
        public bool IsHit;
        public Vector3 HitPoint;
        public Vector3 HitNormal;
        public GameObject Target;
        public float Distance;

        public BodyPart HitZone;     // 命中部位
        public float Damage;         // 实际伤害
        public bool WasBlocked;      // 被掩体挡下
        public GameObject Blocker;   // 挡弹物体
        // 伤害倍率覆盖（默认 0 = 不覆盖，由 TrainingSession 按部位倍率结算）。
        // 近战连击的重击段用它把"部位伤害"再放大，不影响枪械路径（枪械路径保持 0）。
        public float DamageMultiplier;
        // 霰弹枪专属：本次命中包含多少颗有效弹丸（非霰弹枪为 0，按 1 处理）。
        // 多颗弹丸命中同一靶时，TrainingSession 据此把"部位伤害"叠加相应倍数，
        // 实现配方中"单弹丸伤害，多弹丸叠加"的意图——一颗霰弹近距离命中多颗≈秒杀。
        public int PelletHits;
    }
}
