using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Character
{
    /// <summary>可攀爬物接口：FPSController 攀爬（mantle）查询用。放在 Core 内，
    /// 避免 Core 程序集为引用 SceneProp 而反向依赖 Training（原 FPS_Training.Training.Environment 在 Training 程序集，
    /// 而 Training 已依赖 Core，反向引用会形成循环依赖无法编译）。</summary>
    public interface IClimbable
    {
        bool IsClimbable { get; }
        float TopY { get; }
    }

    /// <summary>可坐骑物接口：FPSController 每帧查"玩家是否站到载具顶上"上车坐车用。
    /// 同 IClimbable 放 Core 解决循环依赖；Training 层的 SceneProp 实现本接口并注册到 <see cref="Rideables"/>。</summary>
    public interface IRideable
    {
        /// <summary>本载具是否可坐（区别于静态装饰/掩体——只允许移动的载具上车）。</summary>
        bool IsRideable { get; }
        /// <summary>车顶世界 Y（供站位高度与下车站立判定）。</summary>
        float RideTopY { get; }
        /// <summary>载具本帧世界位置（FPSController 用"当前 - 上一帧"得本帧位移，再 Move 给玩家带上车）。</summary>
        Vector3 CurrentWorldPosition { get; }
        /// <summary>玩家世界坐标是否"站在本载具顶"——上车/继续乘坐的判定。供 FPSController 逐帧查询。</summary>
        bool IsPlayerOnTop(Vector3 playerWorldPos);
    }

    /// <summary>可坐骑物注册表（Core 侧共享）。Training 层的 SceneProp 在 Configure 注册、OnDestroy 注销；
    /// FPSController 每帧就近遍历以判断"脚是否在某载具顶上"——上车后由载具带位。</summary>
    public static class Rideables
    {
        public static readonly System.Collections.Generic.List<IRideable> All = new System.Collections.Generic.List<IRideable>();
        public static void Reset() => All.Clear();
    }
    /// <summary>
    /// 第一人称控制器实现（MonoBehaviour）。
    /// 注意：Camera 现位于子物体 CameraRig（见 GameBootstrap.CreateFPSController，不翻转、与玩家 GO 同向）。
    /// 因此**不能**用 [RequireComponent(typeof(Camera))] —— 否则运行时 AddComponent&lt;FPSController&gt; 会自动在
    /// 自身 GO 上补一个默认 Camera，与 CameraRig 的相机冲突（双相机渲染错乱），且会让
    /// GetComponentInChildren&lt;Camera&gt;() 优先抓到这个错误的相机，导致视角/出弹基准全部错位。
    /// </summary>
    public partial class FPSController : MonoBehaviour, IFPSController
    {
        private Camera _cam;
        // D1（2026-10-21）：相机缺失只报错一次。CameraTransform 被 TrainingLoopController
        // 每帧解引用做逐帧快照，每帧 LogError 会刷爆日志并拖慢帧时间。
        private bool _camMissingLogged;
        private float _moveSpeed = 5f;
        private CharacterController _cc;

        // 视角累加量：yaw(偏航) 绕世界Y，pitch(俯仰) 绕本地X。
        // 与原始「两次 Rotate」完全等价（Ry(yaw)·Rx(pitch)），无 roll；
        // 仅额外对 pitch 限位，避免抬头过顶翻面，贴合真实 FPS。
        //
        // 限位口径（2026-10-10 改）：抬头看天 45°、低头看地 75°。
        // 符号约定："上移鼠标 -> 抬头" 且 Euler X 取负使 forward 上抬，
        // 故 _pitch 为负 = 抬头（上限 -45°），为正 = 低头（下限 +75°）。
        // 抬头收得比低头紧：瞄准训练主要看水平面上的靶，抬头过顶既无靶也容易失去方位感；
        // 低头放宽到 75° 是为了能打到贴近脚下/低位的靶。
        public const float PITCH_LIMIT_UP = 45f;
        public const float PITCH_LIMIT_DOWN = 75f;
        private float _yaw;
        private float _pitch;
        private bool _pitchAtLimit;   // 上一帧是否已顶在限位（用于"到达限位只提示一次"，避免逐帧刷警告）

        // 垂直运动：标准重力 + 跳跃。CharacterController 不做重力，自管 _velocityY；
        // 场景已有地面碰撞体，靠 _cc.isGrounded 判定是否落地（见 TickMovement）。
        private float _velocityY;
        private const float GRAVITY = 18f;
        private const float JUMP_SPEED = 6f;   // 起跳初速：h = v²/2g ≈ 1m

        // 实际水平速度（m/s，指数平滑）：由 TickMovement 从"本帧真实位移 / dt"反推（含碰撞/滑铲/突进
        // 的实际结果，而非输入意图），供攻击型靶命中率模型判定玩家有多难被打中。
        private float _horizontalSpeed;
        // M1 镜像靶取数：本帧真实水平位移的方向与大小（不平滑——靶要忠实跟随玩家的即时移动，
        // 平滑会让"急停/起步"变成靶的缓动，玩家感知为行为失真）
        private Vector3 _horizontalVel;

        // "有移动输入却无位移"的连续帧数（诊断用：走到第 N 帧才提示一次，避免刷屏）
        private int _stallFrames;
        private const int STALL_WARN_FRAMES = 8;

        // 近战突进（Lunge）：朝水平方向快速逼近一段距离，由 TickMovement 在位移中叠加
        private Vector3 _lungeDir;
        private float _lungeRemaining;   // 剩余突进距离（米）
        private float _lungeSpeed;       // 当前突进速度（米/秒）

        // 姿态状态机（站/蹲/趴）：2026-10-10 新增，对齐 PUBG/和平精英身法。
        // CharacterController 高度与相机视点高度做平滑插值，避免瞬间形变穿模；移动速度随姿态衰减。
        private Stance _stance = Stance.Stand;
        private float _standHeight;      // 站立时 CC 高度（Awake 捕获，作为蹲/趴比例的基准）
        private float _standEyeY;        // 站立时相机 localY（Awake 捕获）
        private float _standCenterY;     // 站立时 CharacterController center.y（Awake 捕获；切换姿态时保持该值）
        private float _eyeCurrentY;      // 当前插值后的视点高度
        private float _stanceSpeedMul = 1f;   // 当前姿态的移动速度倍率
        private const float CROUCH_HEIGHT_RATIO = 0.55f;   // 蹲下高度占站立比例
        private const float PRONE_HEIGHT_RATIO = 0.28f;    // 趴下高度占站立比例
        private const float CROUCH_SPEED = 0.5f;
        private const float PRONE_SPEED = 0.25f;
        // 姿态高度过渡的线性速度（m/s）：站↔蹲 1.8→0.99 约 0.23s 完成。
        // 用于给下方的指数趋近兜底——纯指数有长尾，剩余量要几十帧才降到阈值以下。
        private const float STANCE_HEIGHT_SPEED = 3.5f;
        // 奔跑（Sprint）：按住加速，仅限站立 + 前进方向（对齐 PUBG：Shift 冲刺、蹲趴时不可奔、只能朝前）
        private float _sprintSpeedMul = 1f;   // 当前奔跑速度倍率
        private const float SPRINT_SPEED = 1.4f;   // 奔跑速度倍率（站姿前进时）
        // 滑铲（Slide）：站姿移动中按蹲触发，获得一段水平突进并在限时内指数衰减（依赖 P1 姿态机落蹲、P2 速度倍率）
        private Vector3 _slideVel = Vector3.zero;   // 当前滑铲水平速度（世界空间，y=0）
        private float _slideTime = 0f;             // 滑铲剩余时间（>0 即处于滑铲中）
        private const float SLIDE_DURATION = 0.6f; // 滑铲持续时长（秒）
        private const float SLIDE_SPEED_MUL = 2.2f; // 突进初速 = 触发时移动速度 × 此值
        private const float SLIDE_DRAG = 4f;        // 突进速度指数衰减系数（每秒）
        private const float SLIDE_STEER = 0.35f;    // 滑铲期间玩家转向输入权重（其余吃突进动量）

        // 乘车状态（2026-10-12 上车坐车）：玩家站到某辆移动车辆顶 → 由该车本帧位移接管水平移动；
        // WASD 输入被屏蔽（载具自己开）、视角旋转/射击/重力照常。按跳跃下车（_velocityY>0.5 触发脱离）。
        private IRideable _rideVehicle;
        private Vector3 _rideLastVehiclePos;

        public Transform CameraTransform
        {
            get
            {
                if (_cam == null) _cam = GetComponentInChildren<Camera>();
                // D1（2026-10-21）：取不到相机时回退自身 transform 并只报错一次，绝不抛 NRE——
                // 本属性被 TrainingLoopController 每帧解引用（逐帧快照），一次 null 即整条主循环崩。
                if (_cam == null)
                {
                    if (!_camMissingLogged)
                    {
                        _camMissingLogged = true;
                        Debug.LogError("[FPS_Training] FPSController.CameraTransform：子节点下找不到 Camera，"
                            + "已回退为自身 transform（视角/瞄准表现会失准，请检查玩家预制体装配）");
                    }
                    return transform;
                }
                return _cam.transform;
            }
        }

        /// <summary>当前姿态（站/蹲/趴），供武器扩散/后坐等读取（P2 接入）。</summary>
        public Stance CurrentStance => _stance;

        /// <summary>当前实际水平速度（m/s，已平滑）。供攻击型靶命中率模型读取（移动中更难被命中）。</summary>
        public float HorizontalSpeed => _horizontalSpeed;

        /// <summary>当前实际水平速度向量（m/s，y 恒为 0，未平滑）。供 M1 镜像靶映射靶体位移。</summary>
        public Vector3 HorizontalVelocity => _horizontalVel;

        private void Awake()
        {
            _cam = GetComponentInChildren<Camera>();
            _cc = GetComponent<CharacterController>();
            _standHeight = _cc != null ? _cc.height : 1.8f;
            _standEyeY = _cam != null ? _cam.transform.localPosition.y : _standHeight * 0.9f;
            _standCenterY = _cc != null ? _cc.center.y : 0f;
            _eyeCurrentY = _standEyeY;
        }

        public void SetMoveSpeed(float speed)
        {
            _moveSpeed = Mathf.Max(0, speed);
        }

        public void SetFOV(float fov)
        {
            if (_cam == null) _cam = GetComponentInChildren<Camera>();
            // D1（2026-10-21）：取不到相机直接早退，否则下方 _cam.aspect / _cam.fieldOfView 抛 NRE
            if (_cam == null) return;
            // 2026-10-15：FOV 语义改为「水平视野」（主流 FPS 惯例：CS2/PUBG 设置里的 90 = 水平 90°）。
            // 旧版把 90 直接塞给 Unity 相机（Unity 是垂直视野），16:9 下水平实际≈121°，
            // 开镜 3x = 水平 40°，比游戏的 30° 宽一截，表现为"倍镜不够窄、和游戏不同"。
            // 现按水平换算垂直：vFov = 2·atan(tan(hFov/2) / aspect)。
            // 开镜链路（ScopeController 的 base/mag 除法）无需改动——除法发生在水平语义上，
            // 3x 即水平 30°，与游戏一致；腰射基础 FOV 仍由设置限制在 60~120（水平）。
            float h = Mathf.Clamp(fov, 5f, 120f);
            // aspect 取相机当前值；尚未渲染过（aspect 未初始化）时回退屏幕宽高比，再退 16:9。
            // ApplyScopeVisuals 每帧重设 FOV，分辨率/画面比例变化下一帧即自动校正。
            float aspect = _cam.aspect > 0.01f ? _cam.aspect
                : (Screen.width > 0 && Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f);
            _cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(h * Mathf.Deg2Rad * 0.5f) / aspect) * Mathf.Rad2Deg;
        }

        /// <summary>发起一次近战突进：dir 压平到水平面，duration 秒内逼近 distance 米。</summary>
        public void Lunge(Vector3 dir, float distance, float duration)
        {
            if (distance <= 0f || duration <= 0f) return;
            var d = dir; d.y = 0f;
            if (d.sqrMagnitude < 1e-6f) d = Vector3.forward;
            _lungeDir = d.normalized;
            _lungeRemaining = distance;
            _lungeSpeed = distance / duration;
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            GameDebugger.Event("Move", $"Teleport 调用 | pos={GameDebugger.Fmt(position)} rot.euler={rotation.eulerAngles:F2} | 调用前 pos={GameDebugger.Fmt(transform.position)} yaw={_yaw:F2} pitch={_pitch:F2}");
            transform.SetPositionAndRotation(position, rotation);
            if (_cc != null) _cc.enabled = false;
            transform.position = position;
            if (_cc != null) _cc.enabled = true;
            _velocityY = 0f; // 重置竖直速度

            // 同步视角累加量：TickMovement 每帧用 Quaternion.Euler(_pitch, _yaw, 0) 重设朝向，若此处不同步，
            // 传送后的朝向会在下一帧被掰回旧值（表现为"传送无效 / 视角跳回"）。
            // 因此这里直接以 e.x 作为抬头角 _pitch，与 TickMovement 的 Euler(_pitch) 一致。
            var e = rotation.eulerAngles;
            _pitch = Mathf.Clamp(NormalizeDeg(e.x), -PITCH_LIMIT_UP, PITCH_LIMIT_DOWN);
            _yaw = e.y;
            _pitchAtLimit = false;
            GameDebugger.Event("Move", $"Teleport 完成 | pos={GameDebugger.Fmt(transform.position)} -> yaw={_yaw:F2} pitch={_pitch:F2}（NormalizeDeg(e.x)={NormalizeDeg(e.x):F2} 已钳到 [{-PITCH_LIMIT_UP},{PITCH_LIMIT_DOWN}]）");
        }

        /// <summary>把角度归一化到 (-180, 180]，用于从 eulerAngles 反推 pitch/yaw 累加量</summary>
        private static float NormalizeDeg(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }
    }
}
