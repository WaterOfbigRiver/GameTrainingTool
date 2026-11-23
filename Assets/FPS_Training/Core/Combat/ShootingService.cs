using System;
using FPS_Training.Core.Audio;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 射击服务实现（底层 Raycast 命中判定 + 掩体识别）。
    /// 仅负责"射线打到什么"：命中靶体(Target 层) / 被掩体挡下(Environment 层) / 落空。
    /// 伤害与部位由上层（TrainingSession 结合武器）填充，故本服务不引用任何 Training 类型。
    /// </summary>
    public class ShootingService : IShootingService
    {
        private float _fireInterval = 0.1f; // 600 RPM
        private float _damage = 1f;
        private float _lastFireTime;
        private readonly IAudioService _audio;

        /// <summary>Z1（2026-10-21）：射线最大距离默认值（未按武器下发时使用，等价于旧硬编码 500f）。</summary>
        private const float DefaultMaxCastDistance = 500f;
        private float _maxCastDistance = DefaultMaxCastDistance;

        private readonly int _targetLayer;
        private readonly int _envLayer;
        private readonly int _groundLayer;
        private readonly int _mask;

        public ShootingService(IAudioService audio = null)
        {
            _audio = audio;
            _targetLayer = LayerMask.NameToLayer("Target");
            _envLayer = LayerMask.NameToLayer("Environment");
            // 2026-10-12：Ground 层加入射击 mask —— 地面原先在 mask 外（设计注释称"不挡子弹"），
            // 实际表现是射线直接穿过地面：弹孔斑点永远画不到地上（用户报"打地面没记号"）。
            // 加入后命中地面 → 走 BLOCKED 分类（WasBlocked=true）→ OnShotImpact → 贴斑点。
            _groundLayer = LayerMask.NameToLayer("Ground");
            var m = 0;
            if (_targetLayer >= 0) m |= 1 << _targetLayer;
            if (_envLayer >= 0) m |= 1 << _envLayer;
            if (_groundLayer >= 0) m |= 1 << _groundLayer;
            // 兜底：若层未定义，检测全部（保持旧行为）
            _mask = m != 0 ? m : ~0;
        }

        public event Action<HitResult> OnHit;
        public event Action OnMiss;

        /// <summary>移动靶本帧是否改过 transform。由 Target 在移动时置位，Cast 命中前按需同步一次即可，
        /// 避免静态靶模式每发都全量 Physics.SyncTransforms()（Unity 2022.3 默认 autoSyncTransforms=0）。</summary>
        public static bool TargetsMovedThisFrame;
        /// <summary>移动靶通知本帧发生过位移（Target.Update 调用）。</summary>
        public static void MarkTargetsMoved() => TargetsMovedThisFrame = true;

        /// <summary>
        /// 射线投射（不触发事件）。按最近命中分类：Target 层→命中；Environment 层→被挡；否则落空。
        /// </summary>
        public HitResult Cast(Vector3 origin, Vector3 direction, GameObject ignore = null)
        {
            // 命中前同步所有 transform 到物理引擎：移动靶(Linear/Wander/Peek)每帧改 transform.position，
            // 若 Physics.autoSyncTransforms 关闭(Unity 2022.3 默认)，碰撞体位置会滞后于视觉，导致移动靶
            // 打不中显示位置 / 打中已经移走的旧位置。开火前统一同步，保证命中基于最新位置。
            // 优化(P2)：仅当本帧确有移动靶时才全量同步，静态靶模式（占多数训练场景）每发不再白做。
            if (TargetsMovedThisFrame)
            {
                Physics.SyncTransforms();
                TargetsMovedThisFrame = false;
            }
            // Z1（2026-10-21）：改用当前武器的 effectiveRange（由 WeaponService 装备时下发），
            // 取代恒定的 500m —— 否则匕首（2.5m）/ 霰弹（25m）能命中数百米外的靶，
            // 与"有效射程"这一既有配置字段完全脱节。未下发/配置非法时回落 500m（旧行为）。
            var maxDist = _maxCastDistance;
            var hits = Physics.RaycastAll(origin, direction, maxDist, _mask);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            HitResult result;
            string classified;
            if (hits.Length == 0)
            {
                result = new HitResult
                {
                    IsHit = false,
                    HitPoint = origin + direction * maxDist,
                    Distance = maxDist
                };
                classified = "MISS(500m 内无任何碰撞体)";
            }
            else
            {
                // 记录被 ignore 跳过的数量，防止"射线打自己"类问题静默
                int skipped = 0;
                RaycastHit chosen = default;
                bool found = false;
                foreach (var h in hits)
                {
                    if (h.collider.gameObject == ignore) { skipped++; continue; }
                    chosen = h; found = true; break;
                }

                if (!found)
                {
                    result = new HitResult
                    {
                        IsHit = false,
                        HitPoint = origin + direction * maxDist,
                        Distance = maxDist
                    };
                    classified = $"MISS(全部 {hits.Length} 个碰撞体都被 ignore 跳过)";
                }
                else
                {
                    var go = chosen.collider.gameObject;
                    string hitList = BuildHitList(hits, ignore);
                    if (_targetLayer >= 0 && go.layer == _targetLayer)
                    {
                        result = new HitResult
                        {
                            IsHit = true,
                            HitPoint = chosen.point,
                            HitNormal = chosen.normal,
                            Target = go,
                            Distance = chosen.distance
                        };
                        classified = $"HIT 靶体 '{go.name}' layer={go.layer} dist={chosen.distance:F2} point={GameDebugger.Fmt(chosen.point)} normal={GameDebugger.Fmt(chosen.normal)}";
                    }
                    else if (_envLayer >= 0 && go.layer == _envLayer)
                    {
                        result = new HitResult
                        {
                            IsHit = false,
                            WasBlocked = true,
                            HitPoint = chosen.point,
                            HitNormal = chosen.normal,
                            Blocker = go,
                            Distance = chosen.distance
                        };
                        classified = $"BLOCKED 掩体 '{go.name}' layer={go.layer} dist={chosen.distance:F2} point={GameDebugger.Fmt(chosen.point)}";
                    }
                    else if (_groundLayer >= 0 && go.layer == _groundLayer)
                    {
                        result = new HitResult
                        {
                            IsHit = false,
                            WasBlocked = true,
                            HitPoint = chosen.point,
                            HitNormal = chosen.normal,
                            Blocker = go,
                            Distance = chosen.distance
                        };
                        classified = $"BLOCKED 地面 '{go.name}' layer={go.layer} dist={chosen.distance:F2} point={GameDebugger.Fmt(chosen.point)}";
                    }
                    else
                    {
                        result = new HitResult
                        {
                            IsHit = false,
                            WasBlocked = true,
                            HitPoint = chosen.point,
                            HitNormal = chosen.normal,
                            Blocker = go,
                            Distance = chosen.distance
                        };
                        classified = $"BLOCKED? 意外层物体 '{go.name}' layer={go.layer}(非Target/非Env/非Ground) dist={chosen.distance:F2}";
                    }
                    GameDebugger.Event("Cast", $"RaycastAll hits={hits.Length} skipped(ignore={ignore?.name})={skipped} mask={_mask} | {classified}");
                    // 射线穿过的所有物体按距离列出：用于排查"为什么先打到掩体而不是靶"的排序/遮挡问题
                    if (hits.Length > 1)
                        GameDebugger.Event("Cast", $"  └ 射线穿透序列(近→远): {hitList}");
                    return result;
                }
            }
            GameDebugger.Event("Cast", $"RaycastAll hits={hits.Length} mask={_mask} | {classified} | origin={GameDebugger.Fmt(origin)} dir={GameDebugger.Fmt(direction)}");
            return result;
        }

        /// <summary>把射线命中的全部物体按近→远压缩成一行（名称/层/距离），供遮挡分析</summary>
        private static string BuildHitList(RaycastHit[] hits, GameObject ignore)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < hits.Length; i++)
            {
                if (i > 0) sb.Append(" | ");
                var g = hits[i].collider.gameObject;
                sb.Append($"[{i}]{g.name}(L{g.layer},d={hits[i].distance:F1})");
                if (g == ignore) sb.Append("*IGNORE*");
            }
            return sb.ToString();
        }

        public bool Fire(Vector3 origin, Vector3 direction, out HitResult hit)
        {
            hit = Cast(origin, direction, _shooter);
            _lastFireTime = UnityEngine.Time.time;
            _audio?.PlayShoot();
            if (hit.IsHit)
            {
                _audio?.PlayHit();
                OnHit?.Invoke(hit);
                return true;
            }
            OnMiss?.Invoke();
            return false;
        }

        public void SetShooter(GameObject shooter) => _shooter = shooter;

        /// <summary>Z1：射线最大距离，默认 500m（旧行为）；由 WeaponService 装备武器时按 effectiveRange 下发。</summary>
        public void SetEffectiveRange(float meters)
        {
            // 非法值（0 / 负 / NaN）一律回落默认，绝不把射线压成 0 米（那等于全打空）
            _maxCastDistance = (meters > 0f && !float.IsNaN(meters) && !float.IsInfinity(meters))
                ? Mathf.Clamp(meters, 1f, 2000f)
                : DefaultMaxCastDistance;
        }
        private GameObject _shooter;

        public void SetFireRate(float roundsPerMinute)
        {
            if (roundsPerMinute <= 0) return;
            _fireInterval = 60f / roundsPerMinute;
        }

        public void SetDamage(float damage)
        {
            _damage = Mathf.Max(0, damage);
        }
    }
}
