using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;
// 世界冻结开关（暂停菜单）：用别名引入，避免裸写 Time 的解析歧义（本文件大量使用 UnityEngine.Time）
using GamePause = FPS_Training.Core.Time.GamePause;
// 会话时钟：与 GamePause 同理走别名，避免与本文件大量使用的 UnityEngine.Time 歧义
using SessionClock = FPS_Training.Core.Time.ITimeService;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 战斗靶体实现（MonoBehaviour，需挂载到带 Collider 的几何体上）。
    ///
    /// 支持：
    /// - 行为：静态 / 直线 / 游走 / 快速 / 探头 / 横向 / 跳跃 / 变向奔跑 / 躲藏 / 攻击（TargetBehavior）
    /// - 血量：被击中按武器伤害扣减，归零即死亡消失（模拟掉血）
    /// - 部位伤害：5 个部位（头/胸/腹/臂/腿），各部位倍率不同（头最高、腿最低）
    /// - 暴露部位：ExposedUpperOnly 时腿部命中视为无效（被掩体挡）
    ///
    /// 拆分说明（2026-10-17）：主文件仅保留字段、嵌套类型、ITarget 属性/事件、Awake、每帧中枢 Update 与
    /// 公开生命周期 API；其余职责拆到同类的 partial（行为不变）：
    ///   Target.Movement.cs  —— 移动行为状态机（带碰撞位移 / 活动半径 / 探头 / 跳跃 / 变向 / 躲藏 / 镜像）
    ///   Target.Vitals.cs    —— 人形构建 + 浮动血条（朝向相机 / 受击变色 / 被掩体遮挡隐藏）
    ///   Target.Combat.cs    —— 攻击型开火（曳光 / 命中判定 / 伤害）与命中处理 / 部位分区 / 反应时
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public partial class Target : MonoBehaviour, ITarget
    {
        private string _targetId;
        private bool _isActive;
        private float _size;
        private float _speed;
        private Vector3 _moveDir;
        // 反应计时（2026-10-18 改会话时钟）：_reactionClock 非空时用会话时钟（暂停冻结，
        // 与模式侧瞬现窗口同源口径）；null = 兜底 Time.time 旧口径（测试/手工构造）。
        private SessionClock _reactionClock;
        private float _spawnStamp;  // 本次生成的时钟读数（反应时 = 当前读数 - 此值）
        // 本次生成序号：对象池复用同一实例时的"每次生成"去重键（见 SpawnSeq）
        private int _spawnSeq;
        private float _wanderTimer;
        private float _peekPhase;
        private float _peekBaseY;       // 探头基准高度（Spawn 时记录），上移归类

        private TargetProfile _profile = TargetProfile.Default;
        private TargetRole _role = TargetRole.Enemy;   // 阵营：默认匪徒（人质救援会显式设无辜者）
        private float _hp;
        private float _maxHp;
        private Material _mat;        // 人形共用材质（上色 / 掉血变色）
        private Color _baseColor = Color.white;
        private CapsuleCollider _capsule;
        private GameObject _bodyRoot; // 身体部件容器：姿态(站/蹲/趴)通过对它缩放/旋转实现，碰撞体/血条挂在自身不受影响
        private Stance _stance;
        private float _fireTimer;     // 攻击型靶开火计时
        private static int _envMask = -1;   // Environment 层掩码缓存（-1=未计算）

        // 攻击型靶的对外接线（由 Boot 在游戏启动时一次性注入）：玩家位置 + 扣血回调 + 曳光回调
        // + 玩家"闪避面"（水平速度 / 姿态，供命中率模型判定玩家有多难被打中）。
        // 用静态注入避免 Target 依赖 DI 容器（对象池创建时 DI 尚未就绪）。
        public static Transform PlayerTransform;

        /// <summary>玩家控制器（M1 镜像靶）：与 PlayerTransform 同处一次性静态注入，
        /// 供镜像/反镜像行为读取玩家本帧水平速度。仅读 HorizontalVelocity，不改玩家状态。
        /// 未注入（编辑器批处理/控制器缺失）时镜像靶静止不动（见 MirrorUpdate）。</summary>
        public static IFPSController PlayerController;

        /// <summary>伤害来源类型：枪击（攻击型靶开火）/ 撞击（可坐骑车辆车撞人）。HUD 据此区分提示文案。</summary>
        public enum PlayerDamageSource { Shot, Collision }

        /// <summary>玩家受击事件载荷：伤害量 + 来源类型 + 来源世界坐标（调试方向用）。</summary>
        public struct PlayerDamageInfo
        {
            public float Amount;
            public PlayerDamageSource Source;
            public Vector3 OriginWorldPos;   // 伤害来源世界坐标（如枪口 / 车体的世界位置），供 HUD 推算来向
        }

        public static Action<PlayerDamageInfo> OnPlayerDamaged;
        public static Action<Vector3, Vector3, Color, float> OnEnemyTracer;   // 第 4 参：曳光寿命（秒）—— 弹道/指示长短可调
        public static Func<float> PlayerSpeedProvider;      // 返回玩家水平速度（m/s）；未注入按 0 处理
        public static Func<Stance> PlayerStanceProvider;    // 返回玩家姿态；未注入按站姿处理
        /// <summary>
        /// 玩家水平速度**向量**（m/s，y=0）。2026-10-20 战术对抗：敌人扔手雷要打提前量，
        /// 只给标量速度算不出该往哪偏——向量才能算出"玩家正在往右跑"。
        /// 与 Target.PlayerController.HorizontalVelocity 同源（含碰撞裁剪，撞墙时自然为 0）。
        /// 未注入按静止处理（敌人直接朝当前位置扔）。
        /// </summary>
        public static Func<Vector3> PlayerVelocityProvider;
        // 活动半径（防"移动靶一路跑没了"）：_roamCenter 为生成点，_roamRadius<=0 表示不限制
        private Vector3 _roamCenter;
        private float _roamRadius;
        private bool _recycleOutOfRange;

        // —— 跳跃靶（2026-10-19 重做节奏：站定→助跑→起跳，不再原地连跳）——
        private int _jumpPhase;       // 0=站定歇息 1=助跑 2=滞空（口径见 TargetActionModel）
        private float _jumpTimer;     // 当前阶段（站定/助跑）剩余倒计时
        private float _jumpVelY;      // 竖直速度（>0 上升中，仅滞空阶段）
        private float _groundY;       // 地面锚点（起跳时的 y；落地钳回，永不钻地）
        // —— 动作混合靶（2026-10-19 趴靶专用：站/走为主，趴/跳小比例）——
        private int _mixPhase;        // TargetActionModel.MixedAction（0站 1走 2趴 3滞空小跳）
        private float _mixTimer;      // 当前动作剩余时长
        // —— 变向奔跑靶 ——
        private float _zigzagTimer;   // 距下次急变向的倒计时
        // —— 躲藏靶（找掩体蹲藏 → 定时探头 → 换掩体）——
        private int _hidePhase;       // 0=奔向掩体 1=蹲藏等待 2=起身探头走位
        private Vector3 _hideSpot;    // 藏身点（掩体背向玩家一侧）
        private bool _hideSpotSet;
        private float _hideTimer;     // 当前阶段剩余时间

        public string TargetId => _targetId;
        public bool IsActive => _isActive;
        /// <summary>攻击型靶标记：供 TargetSpawner 按 SpawnConfig.AggressiveRatio 限流同屏数量。</summary>
        public bool IsAggressive => _profile.Aggressive;
        public Vector3 Position => transform.position;
        public float Health => _hp;
        public float MaxHealth => _maxHp;
        public bool IsDead => _isActive && _hp <= 0f;

        /// <summary>
        /// 按量回血（敌人抢血包，2026-10-20 战术对抗）。
        /// 只给活着且非濒死动画中的靶回血，钳到上限并刷新头顶血条——
        /// 敌人回血后血条必须跟着涨，否则玩家会以为自己打出的伤害被吃掉了。
        /// </summary>
        public void Heal(float amount)
        {
            if (amount <= 0f || !_isActive || _dying) return;
            _hp = Mathf.Min(_maxHp, _hp + amount);
            UpdateHpBar();
        }

        /// <summary>胸口世界坐标（AI 感知射线起点 / 敌人瞄准点 / 爆炸判定点）。</summary>
        public Vector3 ChestPosition =>
            transform.position + Vector3.up * (0.28f * _size * PostureHeightScale());

        /// <summary>
        /// 朝目标点走（战术 AI 位移）：复用既有的碰撞位移 + 活动半径约束。
        /// 必须显式 <c>ShootingService.MarkTargetsMoved()</c>：
        /// 项目 m_AutoSyncTransforms=0，改了 transform 不同步物理的话，
        /// 玩家的子弹会直接穿过"看起来明明在那儿"的敌人。
        /// </summary>
        public void MoveTowards(Vector3 dest, float dt, float speed)
        {
            var to = dest - transform.position;
            to.y = 0f;
            var len = to.magnitude;
            if (len < 1e-4f) return;
            MoveWithCollision(to.normalized * Mathf.Min(speed * dt, len), true);
            ClampToRoam();
            ShootingService.MarkTargetsMoved();
        }

        /// <summary>朝目标点转身（仅 yaw，540°/s —— 与攻击型靶转身同口径，不会瞬移转头）。</summary>
        public void FaceTowards(Vector3 pos, float dt)
        {
            var flat = pos - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.04f) return;
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(flat), 540f * dt);
            ShootingService.MarkTargetsMoved();
        }

        public event Action<ITarget, HitResult> OnTargetHit;
        public event Action<ITarget> OnTargetDespawned;
        /// <summary>攻击型靶每次扣火即触发（含被掩体拦截/打偏的曳光）：人质局据此强制暴露开火者。</summary>
        public event Action<ITarget> OnTargetFired;

        // 浮动血条（朝向相机，绿=充足 / 红=不足）：始终可见，让玩家直观看到掉血/击杀
        private GameObject _hpBarRoot;
        private GameObject _hpBarFill;
        private Material _hpBarFillMat;
        private TextMesh _hpBarText;          // 头顶血条上的 HP 数值（世界空间，随血条广告牌朝向相机）
        private Transform _hpBarBg;           // 血条底槽（黑底），需与填充/文字保持正确前后次序
        // 血条各层沿"指向相机"方向的偏移（米）：底槽 < 填充 < 数值。
        // 正负由广告牌朝向动态决定（见 LayoutHpBarLayers），不依赖"本地 +Z 是否朝向相机"的约定。
        private const float HP_BAR_BG_OFFSET = 0f;
        private const float HP_BAR_FILL_OFFSET = 0.012f;
        private const float HP_BAR_TEXT_OFFSET = 0.030f;
        // 数值的纵向位置：血条上方（不在血条中间）。血条底槽半高 0.05，取 0.085 留约 0.035 间隙。
        private const float HP_BAR_TEXT_Y = 0.085f;
        private float _hpFillZ;               // 填充层的本地 z（由 LayoutHpBarLayers 计算，UpdateHpBar 复用）
        private int _hpBarLayerSign = 1;      // +1=本地 +Z 指向相机；-1=相反
        private bool _hpBarLaidOut;           // 层序是否已摆好（符号未变则不重排）

        // 血条配色（阈值制而非线性渐变）：
        // 旧实现 Color.Lerp(red, green, ratio) 从满血就开始偏黄绿（"满血也不绿"），
        // 且中间段黄绿难以一眼判断是否危险；改为"充足=绿 / 不足=红"，符合"绿安全、红危险"的直觉。
        private static readonly Color HpColorHealthy = new Color(0.20f, 0.82f, 0.36f);   // 绿（血量充足）
        private static readonly Color HpColorLow = new Color(0.92f, 0.20f, 0.16f);       // 红（血量不足）
        private const float HP_LOW_RATIO = 0.35f;   // 低于最大生命的此比例即判"血量不足"→ 变红
        // HP 数值配色：单层亮绿字（沿革：白字不明显 → 蓝字远处看不清 → 现用高亮度黄绿）。
        // 选偏黄的亮绿而非纯绿：亮度更高，远处小字在天空/地形/掩体等背景上更跳；
        // 数值已移到血条上方，不会与绿色填充条同色混淆。
        // 字号由 HpTextCharacterSize 控制（反馈偏大，已缩到 0.016；若远处仍不够可微调此值）。
        private static readonly Color HpTextColor = new Color(0.45f, 1.0f, 0.42f);
        private const float HpTextCharacterSize = 0.016f;   // 沿革：0.05 → 0.03 → 0.022 → 0.016（反馈仍偏大）
        private bool _dying;
        private float _dyingT;
        private Camera _cam;   // 缓存主相机引用，避免每帧 Camera.main 的标签查找
        /// <summary>战术 AI 大脑（2026-10-20；由 TargetPool 在创建对象时挂上，可能为 null）。
        /// 懒缓存：Awake 早于 EnemyBrain 的 AddComponent，只有这里拿得到。</summary>
        private EnemyBrain _brain;

        private void Awake()
        {
            _targetId = Guid.NewGuid().ToString("N").Substring(0, 8);
            // 归入 Target 层（layer 8），供 ShootingService 按层识别为可命中靶体
            var targetLayer = LayerMask.NameToLayer("Target");
            if (targetLayer >= 0) gameObject.layer = targetLayer;
            // 身体部件容器：姿态(站/蹲/趴)通过对它缩放/旋转实现，碰撞体/血条挂在自身不受影响
            _bodyRoot = new GameObject("Body");
            _bodyRoot.transform.SetParent(transform, false);
            BuildHumanoid();
            _baseColor = _mat != null ? _mat.color : Color.white;
        }

        private void Update()
        {
            // 暂停（世界冻结）时整体挂起：不移动、不转身瞄准、不开火。
            // 否则会出现"按 Esc 打开暂停菜单后仍被攻击型靶打死"——玩家鼠标已解锁、无法还击。
            if (GamePause.IsPaused) return;
            if (!_isActive) return;
            // 血条始终朝向相机（广告牌）
            if (_hpBarRoot != null)
            {
                if (_cam == null || !_cam.isActiveAndEnabled) _cam = Camera.main;
                if (_cam != null) _hpBarRoot.transform.rotation = _cam.transform.rotation;
                LayoutHpBarLayers();
                // 2026-10-12 修复"血条穿墙"：相机→血条中心若有 Environment 层（墙/树/掩体/房屋/车辆），
                // 整条血条（含底槽/填充/数值）一并隐藏。Linecast 比 SphereCast 更贴合玩家直觉：
                // 视野里能瞄到血条 = 看见；任何掩体挡一下就消失，与"看到靶才能看到血"语义一致。
                // 性能：每靶每帧 1 次 Linecast（活动靶数 ≤ 22），总开销 < 1500 次/秒，可接受。
                int mask = EnvMask();
                bool blocked = false;
                if (mask != 0 && _cam != null)
                {
                    var camPos = _cam.transform.position;
                    var barPos = _hpBarRoot.transform.position;
                    blocked = Physics.Linecast(camPos, barPos, mask, QueryTriggerInteraction.Ignore);
                }
                bool wantVisible = !blocked;
                if (_hpBarRoot.activeSelf != wantVisible) _hpBarRoot.SetActive(wantVisible);
            }
            // 死亡动画：白闪 + 快速放大，0.09s 后回收（让"击杀"清晰可见）
            if (_dying)
            {
                _dyingT += Time.deltaTime;
                if (_dyingT >= 0.09f) { Despawn(); return; }
                float s = 1f + _dyingT * 3f;
                transform.localScale = Vector3.one * _size * s;
                return;
            }
            var dt = Time.deltaTime;
            switch (_profile.Behavior)
            {
                case TargetBehavior.Static:
                    break;
                case TargetBehavior.Linear:
                case TargetBehavior.Fast:
                    MoveWithCollision(_moveDir * (_speed * dt), false);
                    break;
                case TargetBehavior.Strafe:
                    MoveWithCollision(_moveDir * (_speed * dt), true);
                    break;
                case TargetBehavior.Wander:
                    _wanderTimer -= dt;
                    if (_wanderTimer <= 0f)
                    {
                        _wanderTimer = UnityEngine.Random.Range(0.8f, 2f);
                        RandomizeDir();
                    }
                    MoveWithCollision(_moveDir * (_speed * dt), true);
                    break;
                case TargetBehavior.Peek:
                    PeekUpdate(dt);
                    break;
                case TargetBehavior.Jump:
                    JumpUpdate(dt);
                    break;
                case TargetBehavior.Mixed:
                    MixedUpdate(dt);
                    break;
                case TargetBehavior.Zigzag:
                    ZigzagUpdate(dt);
                    break;
                case TargetBehavior.Hide:
                    HideUpdate(dt);
                    break;
                case TargetBehavior.Tactical:
                    // 位移/朝向/开火/投掷全部交给 EnemyBrain（Training/Targets/AI），
                    // 本 switch 刻意什么都不做：大脑自己会调 MoveTowards/FaceTowards 并同步物理。
                    break;
                case TargetBehavior.Mirror:
                case TargetBehavior.AntiMirror:
                    MirrorUpdate(dt);
                    break;
                case TargetBehavior.Aggressive:
                    // 2026-10-20 人质局：FireOnTheMove 档案（AggressorMover）边游走边开火，
                    // 不再站桩；站桩档案（FireOnTheMove=false 或速度 0）行为不变。
                    if (_profile.FireOnTheMove && _speed > 0.01f)
                    {
                        _wanderTimer -= dt;
                        if (_wanderTimer <= 0f)
                        {
                            _wanderTimer = UnityEngine.Random.Range(0.8f, 2f);
                            RandomizeDir();
                        }
                        MoveWithCollision(_moveDir * (_speed * dt), true);
                    }
                    break;  // 开火逻辑在下方单独处理
                default:
                    break;
            }
            // 直线/游走/横向/变向类：走完本帧位移后统一做活动半径约束
            //（Peek 只上下动、Hide 有自己的掩体目的地，均不受此约束；
            // Jump/Mixed 2026-10-19 起含跑动段，同样纳入约束防止跑出训练场；
            // Aggressive 2026-10-20 起游走档案（FireOnTheMove）也位移，纳入约束）
            if (_profile.Behavior == TargetBehavior.Linear
                || _profile.Behavior == TargetBehavior.Fast
                || _profile.Behavior == TargetBehavior.Wander
                || _profile.Behavior == TargetBehavior.Strafe
                || _profile.Behavior == TargetBehavior.Zigzag
                || _profile.Behavior == TargetBehavior.Jump
                || _profile.Behavior == TargetBehavior.Mixed
                // M1：镜像/反镜像同样受活动半径约束——玩家一路小跑就会把靶"遛"出训练场，
                // 软边界折返 + 硬边界回收让靶始终留在玩家前方可打范围内。
                || _profile.Behavior == TargetBehavior.Mirror
                || _profile.Behavior == TargetBehavior.AntiMirror
                // 游走攻击型：仅在真的会位移时约束（站桩档案/速度 0 不进，劫持贴身者不受影响）
                || (_profile.Behavior == TargetBehavior.Aggressive && _profile.FireOnTheMove && _speed > 0.01f))
            {
                ClampToRoam();
            }

            // 攻击型靶：周期性朝玩家射击（红色曳光 + 对玩家造成伤害），无位置变化
            // Tactical 档的开火由 EnemyBrain 接管（要按档位缩放命中率 + 加反应延迟），
            // 这里必须排除，否则战术敌人会以 1.0 倍率额外开火一轮（双倍伤害）。
            if (_profile.Aggressive && _profile.Behavior != TargetBehavior.Tactical
                && !_dying && _isActive && PlayerTransform != null)
            {
                // 2026-10-12（计划 6.4-2）：攻击型靶持续面向玩家（仅 yaw、不改 pitch 让靶贴地），
                // 让"开火前的瞄准"是肉眼可见的转身过程——而不是瞬间在头顶凭空拉一条不知来路的弹道。
                // 用 RotateTowards 给一个明确上限（540°/s ≈ 1.5 圈/秒），既不会瞬移转头、也不会慢到跟不上。
                var toPlayerFlat = PlayerTransform.position - transform.position;
                toPlayerFlat.y = 0f;
                if (toPlayerFlat.sqrMagnitude > 0.04f)
                {
                    var aimRot = Quaternion.LookRotation(toPlayerFlat);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, aimRot, 540f * dt);
                }
                _fireTimer -= dt;
                if (_fireTimer <= 0f)
                {
                    _fireTimer = UnityEngine.Random.Range(FireIntervalMin, FireIntervalMax);
                    FireAtPlayer();
                }
            }

            // 标记本帧有移动靶（供 ShootingService 按需同步 transform→物理，避免每发全量 SyncTransforms）。
            // Static / 站桩攻击型不动无需同步；其余行为本帧都改了 position
            //（攻击型 2026-10-20 起游走档案 FireOnTheMove 也位移，按实际是否移动判定）。
            bool movedThisFrame = _profile.Behavior != TargetBehavior.Static
                && _profile.Behavior != TargetBehavior.Aggressive;
            if (_profile.Behavior == TargetBehavior.Aggressive)
                movedThisFrame = _profile.FireOnTheMove && _speed > 0.01f;
            if (movedThisFrame)
                ShootingService.MarkTargetsMoved();
        }

        public void SetProfile(TargetProfile profile) => _profile = profile;

        /// <summary>下发会话时钟（Spawner 每次生成前调用）：反应计时暂停期间不计时。null=兜底 Time.time。</summary>
        public void SetReactionClock(SessionClock time) => _reactionClock = time;

        public void Spawn(Vector3 position, float size, float speed, float roamRadius = 0f, SkinDef characterSkin = null)
        {
            transform.position = position;
            _peekBaseY = position.y;
            _roamCenter = position;
            _roamRadius = roamRadius;
            _recycleOutOfRange = roamRadius > 0f;
            _size = Mathf.Max(0.1f, size);
            transform.localScale = Vector3.one * _size;
            // 人物皮肤（Tier A）：服装材质 / tint。null 或 default = 沿用内置程序化外观（零回归）。
            bool skinMaterialApplied = false;
            if (characterSkin != null)
            {
                if (!string.IsNullOrEmpty(characterSkin.ClothingMaterial))
                {
                    var skinMat = Resources.Load<Material>(characterSkin.ClothingMaterial);
                    if (skinMat != null)
                    {
                        _mat = UnityEngine.Object.Instantiate(skinMat);   // 克隆：避免改写共享资源（改色会持久化到资产）
                        ApplyClothingMaterial(_mat);
                        skinMaterialApplied = true;
                    }
                    else
                        GameDebugger.Warn("Skin", $"服装材质缺失: {characterSkin.ClothingMaterial}，回落默认材质");
                }
                // tint 仅在未提供服装材质时覆盖颜色（避免改写贴图本来的 albedo）
                if (!skinMaterialApplied && characterSkin.HasTint)
                    _baseColor = characterSkin.Tint;
                // Tier B（2026-10-21）：部件插槽（头 / 躯干 / 四肢）换网格，判定与部位标记不变。
                // 必须放在 Tier A 之后 —— 替换件要沿用刚应用好的 _mat。
                ApplyCharacterSkinTierB(characterSkin);
            }
            else
            {
                // 无皮肤（默认）：确保切回程序化部件。对象池会复用实例，
                // 上一局若用过皮肤件，这里必须复位，否则默认局会残留上一局的替换件。
                ApplyCharacterSkinTierB(null);
            }
            // 速度封顶（2026-10-19 玩家反馈"后面的训练有的假人移动太快"）：
            // 高强度综合局 7 × FastMoving 2.4 ≈ 16.8 m/s，远超玩家冲刺 7——统一封顶 6.5。
            _speed = TargetActionModel.ClampSpeed(speed, _profile.SpeedScale);
            RandomizeDir();
            // 横向走位靶：初始朝左右随机一侧平移（垂直于视线），模拟侧向移动靶
            if (_profile.Behavior == TargetBehavior.Strafe)
                _moveDir = Vector3.right * (UnityEngine.Random.value < 0.5f ? 1f : -1f);
            // 生成时间戳取会话时钟（暂停冻结）——旧 Time.time 口径会把暂停时长算进反应时
            _spawnStamp = _reactionClock != null ? _reactionClock.ElapsedSeconds : Time.time;
            _spawnSeq++;                // 新的一次生成：反应时去重键随之变化（对象池复用同一实例）
            _wanderTimer = 0f;
            _peekPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            // 新行为状态复位（跳跃/动作混合/变向/躲藏；对象池复用必须归零，否则带上一局的相位与掩体目标）
            _jumpPhase = 0;
            _jumpTimer = UnityEngine.Random.Range(TargetActionModel.RestMin, TargetActionModel.RestMax);
            _jumpVelY = 0f;
            _groundY = position.y;   // 地面锚点：本次生成点即"脚踩地面"高度，落地一律钳回
            _mixPhase = 0;
            _mixTimer = UnityEngine.Random.Range(TargetActionModel.StandMin, TargetActionModel.StandMax);
            if (_profile.Behavior == TargetBehavior.Mixed)
            {
                // 趴靶开局：先趴一小段（保持"趴靶"辨识度，与 Spawn 下方按档案 Stance 落地一致），
                // 随后由混合状态机按权重轮换 站/走/趴/跳（站+走占约七成）。
                _mixPhase = (int)TargetActionModel.MixedAction.Lie;
                _mixTimer = UnityEngine.Random.Range(TargetActionModel.LieMin, TargetActionModel.LieMax);
            }
            _zigzagTimer = UnityEngine.Random.Range(0.3f, 0.8f);
            _hidePhase = 0;
            _hideSpotSet = false;
            _hideTimer = 0f;
            _hp = _profile.Hp;
            _maxHp = _profile.Hp;
            // 姿态（站/蹲/趴）：缩放/旋转 bodyRoot 并同步碰撞胶囊
            _stance = _profile.Stance;
            ApplyPosture(_stance);
            // 攻击型靶错峰开火，避免所有敌人同一帧齐射；首发宽限默认 2.5~4.0s
            // （旧值 0.6~1.8s：靶刚出现玩家就被打，且 5 分钟综合局里等于全程挨枪）。
            _fireTimer = UnityEngine.Random.Range(FirstShotDelayMin, FirstShotDelayMax);
            _isActive = true;
            _dying = false;
            _dyingT = 0f;
            // 战术 AI：对象池复用同一实例且档案可能不同，故每次生成都要重新武装。
            // 非 Tactical 档案的 OnSpawn 会自行把 _armed 置 false（零成本）。
            if (_brain == null) _brain = GetComponent<EnemyBrain>();
            if (_brain != null) _brain.OnSpawn(this, _profile);
            if (!skinMaterialApplied) ApplyColor(_baseColor);   // 服装材质自带 albedo 时不再覆盖颜色
            UpdateHpBar();
            gameObject.SetActive(true);
            // Unity 2022.3 默认 m_AutoSyncTransforms=0：改 transform 后物理碰撞体不会立即同步，
            // 同帧 RaycastAll 会用旧位置 → 射线打不到新位置的靶。
            // 显式同步一次，保证 Spawn 之后立即可被射线命中。
            Physics.SyncTransforms();
        }

        public void Despawn()
        {
            _isActive = false;
            if (_brain != null) _brain.OnDespawn();
            gameObject.SetActive(false);
            OnTargetDespawned?.Invoke(this);
        }

        public void SetColor(Color color)
        {
            _baseColor = color;
            ApplyColor(color);
        }

        public TargetRole Role => _role;

        public void SetRole(TargetRole role)
        {
            _role = role;
        }

        /// <summary>瞬移：改位置的同时同步活动圆心与物理，
        /// 避免被活动半径逻辑立刻拽回、或 transform 改了而碰撞体未同步导致射线打不到。</summary>
        public void SetPosition(Vector3 position)
        {
            transform.position = position;
            _roamCenter = position;
            _peekBaseY = position.y;
            _groundY = position.y;   // 地面锚点随瞬移更新：劫持瞬移后跳跃/混合靶落地仍钳在新地面
            Physics.SyncTransforms();
        }
    }
}
