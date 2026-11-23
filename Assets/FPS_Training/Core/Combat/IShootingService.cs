using System;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 射击服务接口
    /// </summary>
    public interface IShootingService
    {
        /// <summary>开火（兼容旧调用：基于射线，触发 OnHit/OnMiss，伤害为 0，部位为 None）</summary>
        bool Fire(Vector3 origin, Vector3 direction, out HitResult hit);

        /// <summary>射线投射（不触发事件），返回 enriched 命中结果（含部位/伤害占位、掩体识别）</summary>
        HitResult Cast(Vector3 origin, Vector3 direction, GameObject ignore = null);

        /// <summary>设置开火者对象，Cast 时忽略其自身碰撞体（避免自射）</summary>
        void SetShooter(GameObject shooter);

        void SetFireRate(float roundsPerMinute);
        void SetDamage(float damage);
        /// <summary>
        /// Z1（2026-10-21）：设置射线最大距离（取当前武器的 <c>effectiveRange</c>）。
        /// 此前 Cast 恒用硬编码 500m，导致匕首（2.5m）/ 霰弹（25m）在数百米外照样命中。
        /// 传 &lt;=0 表示不限制，实现内回落到默认 500m。
        /// </summary>
        void SetEffectiveRange(float meters);
        event Action<HitResult> OnHit;
        event Action OnMiss;
    }
}
