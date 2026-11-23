using FPS_Training.Debugging;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 单个飞行中的投掷物（手雷 / 烟雾弹）。
    ///
    /// 位移是**自定义运动学积分**而非 Rigidbody（设计文档 §2.3）：
    /// ① 项目的 GamePause 不改 timeScale，Rigidbody 会在暂停菜单后面照样飞、照样炸；
    /// ② 逐帧由 ThrowableSystem.Tick 驱动 —— 不调 Tick 即冻结，与 GamePause 口径天然一致；
    /// ③ 不需要新 Layer / 物理层碰撞矩阵 / PhysicMaterial。
    ///
    /// 本类只管"飞 + 弹 + 到点"，战斗结算（伤害/起雾）由 ThrowableSystem 在 Tick 里接管。
    /// </summary>
    public class ThrowableItem : MonoBehaviour
    {
        /// <summary>弹跳恢复系数（撞墙后保留的速度比例）。</summary>
        private const float Restitution = 0.45f;
        /// <summary>碰撞后的切向摩擦（每次碰撞整体再乘一次）。</summary>
        private const float Friction = 0.8f;
        /// <summary>速度低于此值且踩在地面上 → 判定静止（停止无意义的抖动）。</summary>
        private const float RestSpeed = 0.35f;
        /// <summary>最多弹跳次数：防止在两面墙之间永远弹来弹去。</summary>
        private const int MaxBounces = 6;
        /// <summary>掉出世界的兜底高度（地形边缘缝隙）。</summary>
        private const float KillY = -8f;

        private static int _solidMask = -1;

        private ThrowableDef _def;
        private Vector3 _vel;
        private float _age;
        private int _team;
        private int _bounces;
        private bool _resting;
        private bool _consumed;     // 已引爆 / 已起雾（防止同帧重复触发）
        private Transform _visual;
        private Transform _warnRing;
        private Material _mat;
        private Material _ringMat;

        public ThrowableKind Kind => _def.Kind;
        public ThrowableDef Def => _def;
        /// <summary>阵营：0=玩家，1=敌人。</summary>
        public int Team => _team;
        public float Age => _age;
        public bool IsResting => _resting;
        /// <summary>已引爆 / 已起雾 —— 由系统读取后回收。</summary>
        public bool Consumed => _consumed;
        public bool IsRetired { get; private set; }

        /// <summary>Environment + Ground 层（撞墙撞地）。-1 表示尚未计算。</summary>
        private static int SolidMask
        {
            get
            {
                if (_solidMask == -1)
                {
                    var m = LayerMask.GetMask("Environment", "Ground");
                    _solidMask = m == 0 ? ~0 : m;   // 层缺失时退化成"撞一切"，不至于掉出地图
                }
                return _solidMask;
            }
        }

        private void Awake()
        {
            gameObject.SetActive(false);
        }

        /// <summary>投出。color 为本体配色（玩家/敌人用不同色，一眼分辨敌雷）。</summary>
        public void Launch(ThrowableDef def, Vector3 from, Vector3 velocity, int team, Color color)
        {
            _def = def;
            _vel = velocity;
            _age = 0f;
            _team = team;
            _bounces = 0;
            _resting = false;
            _consumed = false;
            IsRetired = false;
            transform.position = from;
            BuildVisual(color);
            gameObject.SetActive(true);
        }

        private void BuildVisual(Color color)
        {
            if (_visual == null)
            {
                // 手雷=圆球，烟雾弹=易拉罐式圆柱体（2026-10-22 视觉区分，避免两者飞行中长得一样）
                var prim = _def.Kind == ThrowableKind.Smoke
                    ? PrimitiveType.Cylinder
                    : PrimitiveType.Sphere;
                var v = GameObject.CreatePrimitive(prim);
                v.name = "Visual";
                v.transform.SetParent(transform, false);
                var col = v.GetComponent<Collider>();
                if (col != null) Destroy(col);   // 纯视觉，碰撞由 SphereCast 自己做
                _visual = v.transform;
            }
            if (_def.Kind == ThrowableKind.Smoke)
            {
                // 易拉罐：半径/高度取自规格，立放（飞行中随运动翻转）
                var r = ItemModelSpec.Throwable.SmokeRadius;
                _visual.localScale = new Vector3(r * 2f, ItemModelSpec.Throwable.SmokeHeight, r * 2f);
            }
            else
            {
                var d = ItemModelSpec.Throwable.GrenadeRadius * 2f;
                _visual.localScale = new Vector3(d, d, d);
            }
            if (_mat == null) _mat = FxMaterial.Opaque(color);
            else _mat.color = new Color(color.r, color.g, color.b, 1f);
            FxMaterial.Apply(_visual.GetComponent<Renderer>(), _mat);

            // 敌雷警示环：只有敌人才给（玩家看到红环 = 该跑）。
            // 没有它玩家会死于"不知道哪飞来的雷"，属于典型的看不见的死因。
            bool needRing = _team == 1 && _def.Kind == ThrowableKind.Frag;
            if (needRing && _warnRing == null)
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "WarnRing";
                ring.transform.SetParent(transform, false);
                var rc = ring.GetComponent<Collider>();
                if (rc != null) Destroy(rc);
                _warnRing = ring.transform;
                _ringMat = FxMaterial.Transparent(new Color(1f, 0.25f, 0.2f, 0.55f));
                FxMaterial.Apply(ring.GetComponent<Renderer>(), _ringMat);
            }
            if (_warnRing != null) _warnRing.gameObject.SetActive(needRing);
        }

        /// <summary>推进一帧（由 ThrowableSystem.Tick 调用；不调用即冻结）。</summary>
        public void Step(float dt)
        {
            if (IsRetired) return;
            _age += dt;

            if (!_resting)
            {
                _vel += Vector3.down * Ballistics.Gravity * dt;
                var seg = _vel * dt;
                var dist = seg.magnitude;
                if (dist > 1e-5f)
                {
                    var dir = seg / dist;
                    if (Physics.SphereCast(transform.position, _def.Radius, dir, out var hit, dist, SolidMask,
                            QueryTriggerInteraction.Ignore))
                    {
                        // 退一点点再落位，避免"贴面时 hit.distance=0 导致原地卡住"
                        transform.position += dir * Mathf.Max(0f, hit.distance - 0.002f);
                        _vel = Vector3.Reflect(_vel, hit.normal) * Restitution;
                        _vel *= Friction;
                        _bounces++;
                    }
                    else
                    {
                        transform.position += seg;
                    }
                }
                if (_bounces >= MaxBounces || (_vel.magnitude < RestSpeed && IsGrounded()))
                {
                    _resting = true;
                    _vel = Vector3.zero;
                }
            }

            if (transform.position.y < KillY)
            {
                GameDebugger.Warn("Projectile", "投掷物掉出世界，直接回收 pos=" + GameDebugger.Fmt(transform.position));
                Retire();
                return;
            }

            UpdateWarnRing();
        }

        private bool IsGrounded()
            => Physics.Raycast(transform.position, Vector3.down, _def.Radius + 0.06f, SolidMask,
                QueryTriggerInteraction.Ignore);

        /// <summary>警示环随引信临近而加速闪烁（最后 1 秒最急）。</summary>
        private void UpdateWarnRing()
        {
            if (_warnRing == null || !_warnRing.gameObject.activeSelf) return;
            var remain = Mathf.Max(0f, _def.FuseSec - _age);
            var urgency = 1f - Mathf.Clamp01(remain / _def.FuseSec);
            var pulse = 0.85f + 0.15f * Mathf.Sin(_age * (8f + 22f * urgency));
            var d = 1.5f * pulse;
            _warnRing.localScale = new Vector3(d, 0.02f, d);
            _warnRing.localPosition = new Vector3(0f, -0.12f, 0f);
            if (_ringMat != null)
            {
                var a = Mathf.Clamp01(0.35f + 0.5f * urgency) * pulse;
                _ringMat.color = new Color(1f, 0.25f, 0.2f, a);
            }
        }

        /// <summary>标记为已触发（引爆 / 起雾），由系统调用。</summary>
        public void MarkConsumed() => _consumed = true;

        /// <summary>回收进对象池（停用，等待复用）。</summary>
        public void Retire()
        {
            IsRetired = true;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
            if (_ringMat != null) Destroy(_ringMat);
        }
    }
}
