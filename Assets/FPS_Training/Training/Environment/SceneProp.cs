using FPS_Training.Core.Combat;
using FPS_Training.Core.Character;
using FPS_Training.Training.Targets;
using System.Collections.Generic;
using UnityEngine;
// 世界冻结开关（暂停菜单）：用别名引入，避免裸写 Time 的解析歧义（本文件大量使用 UnityEngine.Time）
using GamePause = FPS_Training.Core.Time.GamePause;

namespace FPS_Training.Training.Environment
{
    /// <summary>
    /// 环境物类别
    /// </summary>
    public enum PropKind
    {
        Cover,    // 掩体（矮墙/沙袋）
        Obstacle, // 障碍物（石柱/箱体）
        House,    // 房屋（由墙体构成，可遮挡子弹）
        Vehicle,  // 车辆（移动掩体）
        Horse,    // 马匹（移动目标/坐骑，绕圈巡逻）
        Tree,     // 树木（树干+树冠，静态障碍/掩体）
        Rock,     // 岩石（圆石，静态障碍）
        Slope,    // 斜坡（可行走的坡道，练上下坡身法）
        Pit,      // 地坑（地面凹陷的视觉危险区，不挡子弹）
        Crate,    // 箱子（可攀爬：贴着按跳上顶面，获得制高点）
        Window,   // 窗墙（带窗洞的墙：可穿窗射击，也可借窗台/窗楣藏身）
        Mound,    // 山包（缓坡土丘，可走上去抢占高度）
        Crater,   // 弹坑/洼地（四面围堰的凹陷掩体，可蹲在其中）
        Stairs,   // 楼梯（多级台阶，练高低差移动与楼层射击）
        Crevice   // 夹缝（两墙之间的窄缝，可侧身穿行/透过缝隙射击）
    }

    /// <summary>
    /// 环境物移动方式
    /// </summary>
    public enum PropMotion
    {
        Static,   // 不动
        Patrol,   // 直线往返巡逻
        Circular  // 绕中心圆周运动
    }

    /// <summary>
    /// 场景环境物（掩体/障碍/房屋/车辆/马匹）。
    /// 子弹遮挡由自身 Collider 经 ShootingService.Cast 射线判定（不依赖接口），
    /// 移动类型（车辆/马匹）会沿路径运动，既是动态掩体也是动态目标练习。
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public partial class SceneProp : MonoBehaviour, IClimbable, IRideable
    {
        [SerializeField] private PropKind _kind = PropKind.Cover;
        [SerializeField] private PropMotion _motion = PropMotion.Static;
        [SerializeField] private float _speed = 4f;
        [SerializeField] private float _range = 12f; // 巡逻半程 / 圆周半径

        private Vector3 _home;
        private Vector3 _moveDir = Vector3.right;
        private float _phase;
        private float _spinDir = 1f;      // 圆周运动方向（撞到障碍后反向）
        private bool _blockedLastFrame;    // 上一帧是否被挡（防止双向都堵时每帧翻向→抖动/闪烁）
        private Collider _col;
        private Quaternion _spawnRot = Quaternion.identity;   // 摆放朝向（斜坡/窗墙等需要"面朝玩家"）
        private static int _envMask = -1;  // Environment 层掩码缓存（-1=未计算）
        // 2026-10-12 车撞人扣血：仅作用于可坐骑车辆。冷却外碰到即扣，冷却内每帧累加。
        private float _damageCooldown;
        private const float _damageInterval = 0.5f;   // 扣血间隔（秒）—— 比攻击型靶首发宽限短，"被车贴上"持续扣
        // 2026-10-12 调整：单次 8HP → 35HP，撞击 3 次必死（35×3=105 ≥ 100HP）。
        // 旧值与攻击型靶同档（4~8），但车撞人属于"高烈度、瞬时"事件，掉血应远高于单发射击；
        // 否则玩家会以为"只是被擦了一下"——HUD 闪得不够明显、血条变化不直观、循环也长（13 次才致死）。
        private const float _damagePerHit = 35f;      // 单次扣血（HP），3 击必死 100HP 玩家

        /// <summary>
        /// 复合形态：父节点只作锚点（无渲染、无碰撞），真实形状由带 Environment 层碰撞体的子件拼出，
        /// 父 localScale 在构建时读作 (宽, 高, 深) 后归一到 1 —— 这样窗洞/夹缝/台阶才能用真实米数拼装，
        /// 而不是被父节点缩放拉扁（缩放会把窗洞一起缩小，玩家根本穿不过去）。
        /// 且这类形态以"父节点原点 = 地面"为锚（Configure 会把 y 归零）。
        /// </summary>
        public static bool IsComposite(PropKind kind)
            => kind == PropKind.Stairs || kind == PropKind.Window
            || kind == PropKind.Crevice || kind == PropKind.Crater;

        /// <summary>是否需要"原点贴地"摆放（复合形态自己按地面为 0 拼装子件）。</summary>
        public static bool IsGroundAnchored(PropKind kind) => IsComposite(kind);

        // 可攀爬物（箱子）静态登记：FPSController 攀爬时就近查询。BuildArena 重建前由 EnvironmentField 调用 ResetClimbables 清空。
        public static readonly List<SceneProp> Climbables = new List<SceneProp>();
        public bool IsClimbable { get; private set; }
        /// <summary>顶面世界 Y（供攀爬落点判定）。</summary>
        public float TopY => transform.position.y + (_col != null ? _col.bounds.size.y * 0.5f : 1f);

        public static void ResetClimbables() => Climbables.Clear();

        // 可坐骑车辆登记（2026-10-12）：FPSController 每帧就近查询"脚是否踩在某辆车顶"，命中后由车带位。
        // 与 Climbables 同样的 BuildArena 重建时序问题：Configure 注册、OnDestroy 注销。
        // Training 层另维护一份 SceneProp 类型列表（本类私有），Core 层则通过 IRideable 接口访问，
        // ——因为 Core 不能引用 Training，反向会循环依赖。两份列表同步增删。
        public static readonly List<SceneProp> Rideables = new List<SceneProp>();
        /// <summary>是否为"可坐骑"——仅移动的车辆（非静态车，静态车只是掩体；且非复合/坑/坡等无载具功能的形态）。</summary>
        public bool IsRideable => _kind == PropKind.Vehicle && _motion != PropMotion.Static;
        /// <summary>车顶世界 Y（供玩家上车后的站位高度与下车站立判定）。</summary>
        public float RideTopY => transform.position.y + (_col != null ? _col.bounds.size.y * 0.5f : 1f);
        /// <summary>本车当前世界坐标（IRideable.CurrentWorldPosition 实现：FPSController 算本帧位移用）。</summary>
        Vector3 IRideable.CurrentWorldPosition => transform.position;

        /// <summary>玩家世界坐标是否"站在本车顶"（XZ 在脚印内、Y 在车顶 ± 范围内）。</summary>
        public bool IsPlayerOnTop(Vector3 playerWorldPos)
        {
            if (!IsRideable || _col == null) return false;
            // 2026-10-12 修复：旧写法用 transform.InverseTransformPoint 算 local、再用 _col.bounds.size（世界 AABB）
            // 比阈值——InverseTransformPoint 会把坐标除以 lossyScale，而 bounds.size 是未除的世界尺寸，二者单位不一致。
            // 车辆缩放 (4,1.1,2.2) 时，X 方向阈值被放大 ~4 倍，玩家离车 8~9m 仍被判"在车顶"，上车判定严重误触。
            // 改为：把玩家相对车心的偏移投影到车体本地坐标轴（right/up/forward），再与"世界半尺寸"比较，单位一致。
            var box = _col as BoxCollider;
            if (box == null) return false;
            Vector3 half = Vector3.Scale(box.size * 0.5f, transform.lossyScale);   // 世界半尺寸（含非均匀缩放）
            Vector3 d = playerWorldPos - transform.position;
            float dx = Vector3.Dot(d, transform.right);
            float dy = Vector3.Dot(d, transform.up);
            float dz = Vector3.Dot(d, transform.forward);
            // Y：玩家中心应略高于车顶（站上去 = -0.3~+1.7m 范围；-0.3 允许刚落地、+1.7 允许角色高度 1.65 + 余量）
            bool yOnTop = dy >= half.y - 0.3f && dy <= half.y + 1.7f;
            // X/Z：脚印稍宽容纳站姿偏移
            bool xIn = Mathf.Abs(dx) < half.x + 0.15f;
            bool zIn = Mathf.Abs(dz) < half.z + 0.15f;
            return yOnTop && xIn && zIn;
        }

        /// <summary>玩家世界坐标是否与本车"车身侧面/前后"接触（在脚印内、未站到车顶上）—— 用于车撞人扣血。
        /// 严格区别于 IsPlayerOnTop：上车的玩家不被自己坐的车扣血。</summary>
        public bool IsPlayerTouchingBody(Vector3 playerWorldPos)
        {
            if (!IsRideable || _col == null) return false;
            // 同 IsPlayerOnTop 的修复：用世界半尺寸 + 本地轴投影，避免 InverseTransformPoint 除缩放导致的"远距误判撞击"。
            var box = _col as BoxCollider;
            if (box == null) return false;
            Vector3 half = Vector3.Scale(box.size * 0.5f, transform.lossyScale);
            Vector3 d = playerWorldPos - transform.position;
            float dx = Vector3.Dot(d, transform.right);
            float dy = Vector3.Dot(d, transform.up);
            float dz = Vector3.Dot(d, transform.forward);
            bool xIn = Mathf.Abs(dx) < half.x + 0.4f;
            bool zIn = Mathf.Abs(dz) < half.z + 0.4f;
            // Y：玩家中心低于"车顶 + 0.5"才算"贴着车身/被撞"，高于此值视为已上车，不扣血
            bool yNotAbove = dy < half.y + 0.5f;
            return xIn && zIn && yNotAbove;
        }

        public PropKind Kind => _kind;

        private void Awake()
        {
            _home = transform.position;
            _phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _col = GetComponent<Collider>();
            // 归入 Environment 层：ShootingService.Cast 据此识别为"挡子弹"
            var env = LayerMask.NameToLayer("Environment");
            if (env >= 0) gameObject.layer = env;
        }

        private void Update()
        {
            // 暂停（世界冻结）时挂起：车辆/马匹不再行驶，也不再触发撞人扣血。
            // 与 Target.Update 同口径——否则暂停菜单里玩家会被行驶中的车持续碾掉血。
            if (GamePause.IsPaused) return;
            if (_motion == PropMotion.Static) return;
            var dt = Time.deltaTime;
            // 2026-10-12 车撞人扣血：仅对可坐骑车辆（车体在地面、XZ 在脚印内、Y 未上车顶）按周期扣血。
            // 走 OnPlayerDamaged→IPlayerHealth 既有链路，致死由 OnDeath 事件处理。冷却内每帧累加。
            if (IsRideable)
            {
                _damageCooldown -= dt;
                if (_damageCooldown <= 0f && Target.PlayerTransform != null
                    && IsPlayerTouchingBody(Target.PlayerTransform.position))
                {
                    Target.OnPlayerDamaged?.Invoke(new Target.PlayerDamageInfo
                    {
                        Amount = _damagePerHit,
                        Source = Target.PlayerDamageSource.Collision,
                        OriginWorldPos = transform.position
                    });
                    _damageCooldown = _damageInterval;
                }
                else if (_damageCooldown < 0f)
                {
                    // 玩家离开车身范围：复位冷却，下次撞上立即生效（不需等 0.7s）
                    _damageCooldown = 0f;
                }
            }
            if (_motion == PropMotion.Patrol)
            {
                MoveWithCollision(_moveDir * (_speed * dt), true);
                var offset = transform.position - _home;
                if (offset.magnitude > _range)
                {
                    // 走到巡逻端点：夹回端点并折返（比原式更直观，且不会越走越远）
                    transform.position = _home + offset.normalized * _range;
                    _moveDir = -_moveDir.normalized;
                }
            }
            else if (_motion == PropMotion.Circular)
            {
                _phase += dt * (_speed / Mathf.Max(0.1f, _range)) * _spinDir;
                var target = _home + new Vector3(Mathf.Cos(_phase) * _range, 0f, Mathf.Sin(_phase) * _range);
                bool blocked = !MoveWithCollision(target - transform.position, false);
                // 撞上障碍就反向绕行；若双向都堵则保持静止（避免每帧翻向造成抖动/闪烁）
                if (blocked && !_blockedLastFrame) _spinDir *= -1f;
                _blockedLastFrame = blocked;
                transform.LookAt(_home);
            }
        }

        /// <summary>Environment 层（掩体/障碍/房屋）掩码；层未定义时返回 0，表示不做拦挡。</summary>
        private static int EnvMask()
        {
            if (_envMask < 0)
            {
                int layer = LayerMask.NameToLayer("Environment");
                _envMask = layer >= 0 ? (1 << layer) : 0;
            }
            return _envMask;
        }

        /// <summary>
        /// 带碰撞的位移：先朝移动方向做形状投射（Box 用 BoxCast、Capsule 用 CapsuleCast），
        /// 撞到 Environment 层就只走到接触点前，不再穿过去。
        /// 旧写法是直接 transform.position += —— 移动掩体（车辆/马）会径直穿过墙与石柱，
        /// 半身在墙里随移动时隐时现，玩家看到的就是"穿模 + 一闪一闪"。
        /// </summary>
        /// <returns>false 表示本帧被挡住（调用方据此折返/反向）</returns>
        private bool MoveWithCollision(Vector3 delta, bool reflectDir)
        {
            if (delta.sqrMagnitude < 1e-12f) return true;
            int mask = EnvMask();
            if (mask == 0 || _col == null) { transform.position += delta; return true; }

            var dir = delta.normalized;
            float dist = delta.magnitude;
            RaycastHit hit;
            bool blocked;

            var box = _col as BoxCollider;
            if (box != null)
            {
                var center = transform.TransformPoint(box.center);
                var half = Vector3.Scale(box.size * 0.5f, transform.lossyScale);
                blocked = Physics.BoxCast(center, half, dir, out hit, transform.rotation,
                    dist + 0.05f, mask, QueryTriggerInteraction.Ignore);
            }
            else
            {
                var cap = _col as CapsuleCollider;
                if (cap == null) { transform.position += delta; return true; }
                var c = transform.TransformPoint(cap.center);
                float lateral = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
                float radius = cap.radius * Mathf.Max(0.0001f, lateral);
                float height = cap.height * Mathf.Abs(transform.lossyScale.y);
                float halfSeg = Mathf.Max(0f, height * 0.5f - radius);
                blocked = Physics.CapsuleCast(c + Vector3.up * halfSeg, c - Vector3.up * halfSeg, radius,
                    dir, out hit, dist + 0.05f, mask, QueryTriggerInteraction.Ignore);
            }

            if (!blocked) { transform.position += delta; return true; }

            transform.position += dir * Mathf.Max(0f, hit.distance - 0.02f);
            if (reflectDir)
            {
                var n = hit.normal;
                n.y = 0f;
                _moveDir = n.sqrMagnitude > 1e-6f ? Vector3.Reflect(_moveDir, n.normalized) : -_moveDir;
                _moveDir.y = 0f;
                if (_moveDir.sqrMagnitude < 1e-6f) _moveDir = -dir;
                _moveDir.Normalize();
            }
            return false;
        }

        /// <summary>运行时配置（避免依赖序列化字段，Boot/环境场在生成后调用）</summary>
        public void Configure(PropKind kind, PropMotion motion, float speed, float range, Vector3 home)
            => Configure(kind, motion, speed, range, home, Quaternion.identity);

        /// <summary>运行时配置（带摆放朝向：墙/窗/夹缝/楼梯需要面朝玩家或背向玩家）</summary>
        public void Configure(PropKind kind, PropMotion motion, float speed, float range, Vector3 home, Quaternion rotation)
        {
            _kind = kind;
            _motion = motion;
            _speed = speed;
            _range = range;
            _spawnRot = rotation;
            // 复合形态以"原点=地面"为锚，其余形态由调用方给的中心高度定位
            _home = IsGroundAnchored(kind) ? new Vector3(home.x, 0f, home.z) : home;
            transform.position = _home;
            transform.rotation = rotation;
            // 巡逻方向跟随摆放朝向（否则旋转过的车辆会"横着走"）
            _moveDir = transform.right;

            EnsureCollider(kind);
            _col = GetComponent<Collider>();
            if (IsComposite(kind))
            {
                _col = null;   // 父碰撞体已禁用（EnsureCollider 里 enabled=false，因 RequireComponent 不能 Destroy），复合形态碰撞全部由子件承担
                var r = GetComponent<Renderer>();
                if (r != null) r.enabled = false;   // 父节点不再渲染，改由子件拼装
                BuildComposite(kind);
                ApplyShape(kind);
            }
            else
            {
                ApplyLook(kind);
                BuildVisuals(kind);   // 树冠/窗框/地坑凹陷等附加外观
                ApplyShape(kind);     // 斜坡旋转等形状调整
            }

            // 可攀爬登记（箱子）：供 FPSController 就近查询做"跳上顶面"
            IsClimbable = (kind == PropKind.Crate);
            if (IsClimbable && !Climbables.Contains(this)) Climbables.Add(this);
            // 可坐骑登记（移动车辆）：双轨登记 ——
            //  ① 本类的 SceneProp 类型列表（Training 内部用，如 IsPlayerTouchingBody 扣血判定）；
            //  ② Core 的 IRideable.All（FPSController 跨程序集访问用）。
            // 同 Climbables 的"Configure 注册、OnDestroy 注销"模式，避免重建时残留过期对象。
            if (IsRideable && !Rideables.Contains(this)) Rideables.Add(this);
            if (IsRideable && !FPS_Training.Core.Character.Rideables.All.Contains(this))
                FPS_Training.Core.Character.Rideables.All.Add(this);
        }

        private void OnDestroy()
        {
            if (IsClimbable) Climbables.Remove(this);
            if (IsRideable)
            {
                Rideables.Remove(this);
                FPS_Training.Core.Character.Rideables.All.Remove(this);
            }
        }
    }
}
