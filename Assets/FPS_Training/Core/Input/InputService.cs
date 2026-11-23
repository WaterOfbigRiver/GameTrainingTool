using System;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FPS_Training.Core.Input
{
    /// <summary>
    /// 输入服务实现（基于 UnityEngine.Input）
    /// </summary>
    public partial class InputService : IInputService
    {
        private float _sensX = 1f;
        private float _sensY = 1f;
        private bool _smoothing;
        private float _smoothAmount = 0.5f;
        private Vector2 _smoothedPrev;
        private bool _locked;
        private bool _aimPressed;      // 右键（开镜）边沿，Tick 每帧刷新
        private string _jumpBinding = "Space";   // 跳跃键绑定（避开 W+Space 键盘冲突）
        private string _meleeTriggerBinding = "RightMouse";   // 近战/滑铲触发键（默认右键；可设为 PUBG 风格键盘键 V/F/C）
        // 2026-10-14：蹲/趴默认对调为 Z=蹲下、C=趴下
        private string _crouchBinding = "Z";   // 蹲下键（默认 Z；可设 C/LeftControl/LeftShift/X/V/B）
        private string _proneBinding = "C";    // 趴下键（默认 C；可设 Z/LeftControl/X/V/B）
        private string _sprintBinding = "LeftShift";   // 奔跑键（默认左Shift；可设左Ctrl/左Alt，对齐 PUBG 风格）
        private string _reloadBinding = "R";   // 换弹键（默认 R；可设 F/E/G/X，兼容不同游戏）
        private string _prevWeaponBinding = "Q";  // 回切上一次武器键（默认 Q；可设 E/Tab/X/V/F）
        private string _slotKeyScheme = "Alpha";  // 槽位直选键方案：Alpha=数字键1-4 / Function=F1-F4 / Numpad=小键盘1-4
        private string _grenadeBinding = "G";   // 手雷键（默认 G；可设 H/T/Y/F/Mouse3/Mouse4）；Ctrl+1 恒可用
        private string _smokeBinding = "H";     // 烟雾弹键（默认 H；可与手雷互换或改到鼠标侧键）；Ctrl+2 恒可用
        private string _healthPackBinding = "V";   // 血包使用键（默认 V；B 已让位给背包折叠键）；Ctrl+3 恒可用
        private string _ammoBoxBinding = "T";     // 子弹盒使用键（默认 T）；Ctrl+4 恒可用
        private float _aimScale = 1f;  // 瞄准灵敏度倍率（0.05~1，开镜时降低灵敏度）

        // GetAxisRaw("Mouse X/Y") -> 视角旋转量 的换算系数（度/原始轴单位）。
        // 用 Locked 模式 + GetAxisRaw 是 FPS 标准方案：光标锁定中心，
        // 鼠标移动上报为相对位移，可无限旋转，不会卡在窗口边缘。
        // InputManager 的 Mouse X/Y 轴 sensitivity=0.1，故 raw≈像素位移×0.1。
        // 取 1.0 使主路径手感 = 0.1°/px（转 180° 约需 1800px，符合常规 FPS）；
        // 曾取 0.1（0.01°/px，转 180° 需 18000px≈9 个满屏宽度），表现为"鼠标移出屏幕都转不过来"；
        // 更早的 3.0（0.3°/px）又"转一下就晕"。1.0 介于两者之间，设置滑块（0.1~5）可再调。
        private const float LOOK_AXIS_SCALE = 1.0f;

        // fallback：Locked 指针抓取失败时改用 Confined 模式 + mousePosition 像素位移差值。
        // GTK 窗口边框偏移为常量，在差值中抵消，"Gtk wrong mouse position"不影响输入；
        // Confined 防止光标飞出窗口，比纯 None 模式更不容易卡边缘。
        // 0.1°/px 与主路径一致（曾取 0.02，两条路径手感差 5 倍，是"转向严重不一致"的来源之一）。
        private const float LOOK_PIXEL_SCALE = 0.1f;
        private Vector2 _lastMousePos;
        private bool _hasLastMouse;
        private int _zeroAxisFrames;
        private bool _axisDead;        // 已确认轴路径失效（指针在动但 GetAxisRaw 恒为 0）
        private bool _useConfined;     // 光标模式用 Confined（Linux 编辑器默认，避免 Locked 拽光标报 GTK 错）
        private bool _axisDeadLogged;  // 「轴路径失效」提示只打一次，避免刷警告
        private int _lastSpikeWarnFrame = -10000;
        private int _spikeWindowStartFrame = -10000;
        private int _spikeCountInWindow;
        private bool _pixelUnreliableLogged;
        private bool _lastFocused = true;  // 上一帧 Application.isFocused（焦点变化提示用）

        // ===== Locked 零轴「隐形解锁探测」与 None 常驻兜底（2026-10-17 加）=====
        // 现象（当日 66 份调试日志取证）：LinuxPlayer 下 Locked 抓取会整条吞掉部分输入源的鼠标事件——
        // GetAxisRaw 恒 0 且 mousePosition 冻结（全天唯一非零轴样本来自 xdotool XTest 合成移动；
        // 真实鼠标 1700+ 帧零轴探测零命中），用户表现为"对局中鼠标不能控制转向"，
        // 而键盘与解锁态（菜单点击/悬停）全部正常。
        // 死结：Locked 下 mousePosition 冻结 -> 现有零轴探测（比对指针位移）永远拿不到"指针在动"的
        // 证据，像素兜底在结构上不可能触发。
        // 方案：零轴持续 LOCKED_ZERO_STUCK_FRAMES 后做一次隐形解锁探测——短暂 None（光标保持隐藏，
        // 无视觉变化）：窗口内轴复现或捕获到位移 = 实锤抓取吞事件，常驻切 None+像素差值兜底
        // （解锁态是实测唯一仍活着的输入通道）；未见位移 = 鼠标确实没动，回 Locked 并冷却，
        // 避免空闲时反复探测。None 兜底自带"隐形回中"，大角度甩枪不被屏幕边界卡住。
        private const int LOCKED_ZERO_STUCK_FRAMES = 90;    // ≈1.5s（60fps）：正常瞄准停顿不应触发
        private const int UNLOCK_PROBE_FRAMES = 15;         // 解锁探测窗 ≈0.25s
        private const float UNLOCK_PROBE_COOLDOWN = 10f;    // 探测未见位移后的重试冷却（秒）
        private const float UNLOCK_RECENTER_RATIO = 0.35f;  // None 兜底回中阈值（偏离屏幕中心的比例）
        private int _unlockProbeRemain;      // >0 = 正处于解锁探测窗（剩余帧数）
        private float _nextUnlockProbeTime;  // 下次允许发起探测的最早时刻（Time.time）
        private bool _unlockFallback;        // 已常驻 None+像素差值兜底（本会话保持，轴复活也不再切回 Locked）
        /// <summary>排障用：进对局直接以 None+像素差值兜底运行（跳过 Locked，验证兜底管线），默认 false。</summary>
        public bool ForceUnlockFallback { get; set; }

        // ===== 跨对局 sticky（2026-10-17 加）=====
        // 原实现每次 SetLockState(true) 都把 _axisDead / _unlockFallback 复位，
        // 于是在"Locked 吞事件"已被实锤的机器上，玩家每开一局都要再熬过
        // LOCKED_ZERO_STUCK_FRAMES(90 帧≈1.5s) + UNLOCK_PROBE_FRAMES(15 帧) 才能转视角，
        // 表现为"每局开头一两秒转不动"。实锤结论应是本进程的性质（输入源/WM 不会中途变），
        // 故一旦证实就在进程内保持：下一局开局即直接走可用通道。
        private bool _axisDeadProven;   // 已实锤轴路径失效（GetAxisRaw 恒 0 而指针在动）
        private bool _unlockProven;     // 已实锤 Locked 抓取吞掉本输入源事件

        // ===== 视角路径统计（2026-10-17 加：一眼看出"这一局视角到底走的哪条路"）=====
        // 排查"鼠标转不动 / 转向忽快忽慢"时，最有用的不是某一帧的增量，而是整局各路径占比：
        // RAW 居多 = 抓取正常；PIXEL 居多 = 已降级到像素兜底；PROBE 反复出现 = 一直在探测却没实锤。
        private int _framesRaw, _framesPixel, _framesProbe, _framesZero, _framesSwitch;
        private int _spikeDropped;      // 被尖刺过滤丢弃的分量数
        private int _probeLaunched;     // 隐形解锁探测发起次数
        private int _probeConfirmed;    // 探测实锤（切常驻兜底）次数
        private int _recenterCount;     // None 兜底"隐形回中"次数
        private float _nextInputSummaryTime;
        private const float INPUT_SUMMARY_SECONDS = 30f;   // 周期摘要间隔（秒）

        // ===== 移动键"逻辑按住"输入源（2026-10-12 加固：三源合并 + 确认式释放）=====
        // 旧实现有两条已被实测证伪的假设：
        //  ① 假设 InputManager 的 Horizontal/Vertical 轴可靠 —— 实际 Linux + m_UsePhysicalKeys 下轴恒为 0；
        //  ② 假设 GetKeyUp 一定代表"真松手" —— 实际在窗口焦点切换 / 键盘自动重复 / 部分 Linux WM 下
        //     会出现"伪 keyup"（键仍按着却上报一次 keyup）。旧实现见 keyup 立即清按住，
        //     表现为"按住 W 只走一帧就停 / 走走停停"，与"WASD 不能正常移动"的反馈一致。
        // 现方案：
        //  · 主源：Input.GetKey（虚拟键码，跨平台稳定）；
        //  · 冗余源：InputManager 按键轴（覆盖"轴可用而 GetKey 失效"的环境；键有输入时以键为准）；
        //  · 释放：连续 MOVE_RELEASE_CONFIRM_FRAMES 帧无 GetKey 才真松开（不信任单次 keyup）；
        //         期间任一帧 GetKey 为真即视为伪 keyup 并撤销（日志留痕）；
        //  · 跳跃保持：起跳后 JUMP_MOVE_HOLD_SECONDS 内不释放移动键（根除"落地后需重按"）。
        private const int MOVE_RELEASE_CONFIRM_FRAMES = 3;       // 释放判据：连续 N 帧无 GetKey 才真松开（3 帧≈50ms）
        private const float JUMP_MOVE_HOLD_SECONDS = 0.8f;       // 起跳后的移动键保持窗口（覆盖一次跳跃滞空≈0.67s + 落地余量）
        private const float MOVE_AXIS_KEY_EPS = 0.5f;            // 冗余轴源的判定阈值
        private const int MOVE_KEY_COUNT = 8;
        // 索引约定：0=W 1=S 2=A 3=D 4=↑ 5=↓ 6=← 7=→
        private static readonly KeyCode[] MoveKeyCodes =
        {
            KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D,
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow
        };
        private static readonly string[] MoveKeyNames = { "W", "S", "A", "D", "↑", "↓", "←", "→" };
        private readonly bool[] _held = new bool[MOVE_KEY_COUNT];           // 逻辑按住态
        private readonly bool[] _raw = new bool[MOVE_KEY_COUNT];            // 本帧 GetKey 原始值（诊断：区分"Unity 没上报"与"逻辑态机吞了"）
        private readonly int[] _releaseFrames = new int[MOVE_KEY_COUNT];   // 连续"无 GetKey"帧数（释放判据）
        private bool _axisFallbackUsed;                                     // 本帧是否走了"轴冗余源"（诊断）
        private bool _moveSelfCheckDone;                                    // 移动链路自检是否已输出过（只在首次按下时打一次）
        private float _jumpHoldUntil;                                    // 起跳后的移动键保持窗口截止时刻（Time.time）

        // 判定轴路径是否真的失效的口径（旧实现「连续 2 帧 0 即失败」是错的）：
        // 鼠标静止时 GetAxisRaw 本来就恒为 0，是正常现象；据此判失败会
        //  ① 反复 Locked↔Confined 切换（每次切换都把光标拽回中心 -> 刷新 GTK 错误）；
        //  ② 每轮切换刷一条 Warn，日志里就是"一堆黄色警告"。
        // 正确口径：每 PROBE 帧抽样一次指针位置，只有【指针确实移动了、轴却一直为 0】才判失效。
        private const float AXIS_EPS = 0.0001f;
        private const int ZERO_AXIS_PROBE_FRAMES = 6;   // 每 6 个零轴帧抽样一次指针位置
        private const float POINTER_MOVE_EPS_SQ = 1f;   // 抽样间位移 > 1px² 才算"指针确实在动"
        private const float SPIKE_AXIS_LIMIT = 40f;     // 轴尖刺阈值（raw≈px×0.1，40≈400px/帧）
        private const float SPIKE_PIXEL_LIMIT = 400f;   // 像素尖刺阈值（兜底路径单位为 px）
        private const int SPIKE_WARN_INTERVAL = 60;     // 尖刺告警节流（帧）
        // 短窗口内反复尖刺 = 本环境的 Input.mousePosition 本身不可靠（Linux 编辑器 GTK 错报坐标，
        // 实测单帧可跳 400~500px 且来回震荡）：此时只提示一次，不再逐条刷警告。
        private const int SPIKE_WINDOW_FRAMES = 60;
        private const int SPIKE_UNRELIABLE_COUNT = 3;

        private Vector2 _frameLookDelta;

        public Vector2 LookDelta => _frameLookDelta;

        public Vector2 MoveAxis
        {
            get
            {
                // 读"逻辑按住"态（由 UpdateMoveKeys 每帧维护：首次按下即锁存、跳跃/落地全程保持、
                // 伪 keyup 撤销、真松手确认后清除），不依赖 InputManager 按键轴。
                float x = 0f, y = 0f;
                if (_held[0] || _held[4]) y += 1f;   // W / ↑
                if (_held[1] || _held[5]) y -= 1f;   // S / ↓
                if (_held[3] || _held[7]) x += 1f;   // D / →
                if (_held[2] || _held[6]) x -= 1f;   // A / ←

                // 冗余源：键完全无输入时再看 InputManager 按键轴，覆盖"GetKey 失效而轴可用"的环境
                // （反之 Linux 编辑器轴恒为 0 的情况已由键主源兜住）。键有输入时以键为准，避免两源打架。
                _axisFallbackUsed = false;
                if (Mathf.Abs(x) < 0.5f && Mathf.Abs(y) < 0.5f)
                {
                    float axh = UnityEngine.Input.GetAxisRaw("Horizontal");
                    float axv = UnityEngine.Input.GetAxisRaw("Vertical");
                    if (Mathf.Abs(axh) > MOVE_AXIS_KEY_EPS) { x += axh > 0f ? 1f : -1f; _axisFallbackUsed = true; }
                    if (Mathf.Abs(axv) > MOVE_AXIS_KEY_EPS) { y += axv > 0f ? 1f : -1f; _axisFallbackUsed = true; }
                }
                // 手柄左摇杆：模拟量优先——有输入即以手柄为准（键盘是 ±1 离散量，摇杆更细腻）。
                // 未接手柄或 KBM 模式时 GamepadMove() 恒为零向量，此分支不生效（零回归）。
                var padMove = GamepadMove();
                if (padMove.sqrMagnitude > 0f) { x = padMove.x; y = padMove.y; }
                return new Vector2(Mathf.Clamp(x, -1f, 1f), Mathf.Clamp(y, -1f, 1f));
            }
        }

        public bool IsFiring => UnityEngine.Input.GetMouseButton(0) || GamepadFireHeld();   // + 手柄 RT
        public bool IsJumping
        {
            get
            {
                if (GamepadButtonDown("Pad_Jump")) return true;   // 手柄 A / ×
                switch (_jumpBinding)
                {
                    case "LeftShift": return UnityEngine.Input.GetKeyDown(KeyCode.LeftShift);
                    case "LeftControl": return UnityEngine.Input.GetKeyDown(KeyCode.LeftControl);
                    case "C": return UnityEngine.Input.GetKeyDown(KeyCode.C);
                    case "MiddleMouse": return UnityEngine.Input.GetMouseButtonDown(2);
                    default: return UnityEngine.Input.GetKeyDown(KeyCode.Space);
                }
            }
        }
        public bool IsAimingPressed => _aimPressed || GamepadAimPressed;   // + 手柄 LT（边沿）
        public bool IsMeleePressed
        {
            get
            {
                if (GamepadButtonDown("Pad_Melee")) return true;   // 手柄 X / □
                switch (_meleeTriggerBinding)
                {
                    case "MiddleMouse": return UnityEngine.Input.GetMouseButtonDown(2);
                    case "V": return UnityEngine.Input.GetKeyDown(KeyCode.V);
                    case "F": return UnityEngine.Input.GetKeyDown(KeyCode.F);
                    case "C": return UnityEngine.Input.GetKeyDown(KeyCode.C);
                    default: return UnityEngine.Input.GetMouseButtonDown(1);   // RightMouse 默认（右键）
                }
            }
        }
        public bool IsCrouchPressed => KeyDownForBinding(_crouchBinding) || GamepadButtonDown("Pad_Crouch");   // + B / ○
        public bool IsPronePressed => KeyDownForBinding(_proneBinding) || GamepadButtonDown("Pad_Prone");      // + Y / △
        /// <summary>换弹键（默认 R；可在设置里改为 F/E/G/X 等，兼容不同游戏）。</summary>
        public bool IsReloadPressed => KeyDownForBinding(_reloadBinding) || GamepadButtonDown("Pad_Reload");   // + RB / R1

        /// <summary>
        /// 手雷键（默认 G）或 Ctrl+1（2026-10-22 背包栏组合键，恒可用）。
        /// 鼠标侧键（Mouse3/Mouse4）走鼠标分支，键盘键走 KeyCodeForBinding。
        /// 刻意与换弹键 R 分开：R 在最主流 FPS 里都是换弹，同时当手雷键会误触。
        /// </summary>
        // 装备层（按住 LB）：上=手雷、下=烟雾、左=血包、右=预留（§4.2）
        public bool IsGrenadePressed => IsThrowableKeyDown(_grenadeBinding)
            || CtrlDigitPressed(1)
            || (GamepadEquipLayerHeld && GamepadButtonDown("Pad_SlotUp"));

        /// <summary>烟雾弹键（默认 H）或 Ctrl+2。与手雷分列，避免"一键投两种"需要额外切换逻辑。</summary>
        public bool IsSmokePressed => IsThrowableKeyDown(_smokeBinding)
            || CtrlDigitPressed(2)
            || (GamepadEquipLayerHeld && GamepadButtonDown("Pad_SlotDown"));

        /// <summary>
        /// 血包使用键（默认 V，2026-10-22 由 B 迁出——B 让位给背包折叠键）或 Ctrl+3。
        /// 旧存档里的 B 绑定在 GameSettings 消毒时自动迁到 V；此处再兜底忽略 B，防迁移漏网导致 B 双重语义。
        /// </summary>
        public bool IsHealthPackPressed => (_healthPackBinding != "B" && IsThrowableKeyDown(_healthPackBinding))
            || CtrlDigitPressed(3)
            || (GamepadEquipLayerHeld && GamepadButtonDown("Pad_SlotLeft"));

        /// <summary>子弹盒使用键（默认 T）或 Ctrl+4。与手雷/烟雾/血包共用背包栏第四格（Ctrl+4）。</summary>
        public bool IsAmmoBoxPressed => IsThrowableKeyDown(_ammoBoxBinding)
            || CtrlDigitPressed(4)
            || (GamepadEquipLayerHeld && GamepadButtonDown("Pad_SlotRight"));

        /// <summary>
        /// 背包栏折叠/展开键（B，单键边沿）。按住 Ctrl/Alt 时不触发——避免与 Ctrl+1/2/3 组合键使用道具互相误触。
        /// </summary>
        public bool IsBackpackTogglePressed =>
            UnityEngine.Input.GetKeyDown(KeyCode.B)
            && !UnityEngine.Input.GetKey(KeyCode.LeftControl) && !UnityEngine.Input.GetKey(KeyCode.RightControl)
            && !UnityEngine.Input.GetKey(KeyCode.LeftAlt) && !UnityEngine.Input.GetKey(KeyCode.RightAlt);

        /// <summary>Ctrl+数字 组合边沿（1~3 → 使用背包第一/二/三格；裸数字键留给武器切换互不冲突）。</summary>
        private static bool CtrlDigitPressed(int digit)
        {
            if (!UnityEngine.Input.GetKey(KeyCode.LeftControl) && !UnityEngine.Input.GetKey(KeyCode.RightControl)) return false;
            return UnityEngine.Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + digit - 1));
        }

        /// <summary>
        /// 地面拾取键（E，边沿，2026-10-22 由静默自动拾取改为按键交互）。
        /// 默认键位里 E 空闲；若玩家把换弹/近战自定义为 E 会同帧触发——拾取提示固定显示 E，改绑玩家自行规避。
        /// </summary>
        public bool IsPickupPressed => UnityEngine.Input.GetKeyDown(KeyCode.E);

        private static bool IsThrowableKeyDown(string binding)
        {
            switch (binding)
            {
                case "Mouse3": return UnityEngine.Input.GetMouseButtonDown(2);
                case "Mouse4": return UnityEngine.Input.GetMouseButtonDown(3);
                default: return KeyDownForBinding(binding);
            }
        }

        /// <summary>设置手雷键（默认 G）。</summary>
        public void SetGrenadeBinding(string binding) => _grenadeBinding = string.IsNullOrEmpty(binding) ? "G" : binding;

        /// <summary>设置烟雾弹键（默认 H）。</summary>
        public void SetSmokeBinding(string binding) => _smokeBinding = string.IsNullOrEmpty(binding) ? "H" : binding;

        /// <summary>设置血包使用键（默认 V；B 已让位给背包折叠键）。</summary>
        public void SetHealthPackBinding(string binding) => _healthPackBinding = string.IsNullOrEmpty(binding) ? "V" : binding;

        /// <summary>设置子弹盒使用键（默认 T）。</summary>
        public void SetAmmoBoxBinding(string binding) => _ammoBoxBinding = string.IsNullOrEmpty(binding) ? "T" : binding;

        /// <summary>设置蹲下键（默认 Z；可选 C/LeftControl/LeftShift/X/V/B）</summary>
        public void SetCrouchBinding(string binding) => _crouchBinding = string.IsNullOrEmpty(binding) ? "Z" : binding;

        /// <summary>设置趴下键（默认 C；可选 Z/LeftControl/X/V/B）</summary>
        public void SetProneBinding(string binding) => _proneBinding = string.IsNullOrEmpty(binding) ? "C" : binding;

        /// <summary>设置换弹键（默认 R；可选 F/E/G/X）。</summary>
        public void SetReloadBinding(string binding) => _reloadBinding = string.IsNullOrEmpty(binding) ? "R" : binding;

        /// <summary>设置"回切上一次武器"键（默认 Q；可选 E/Tab/X/V/F）。</summary>
        public void SetPrevWeaponBinding(string binding) => _prevWeaponBinding = string.IsNullOrEmpty(binding) ? "Q" : binding;

        /// <summary>"回切上一次武器"键当帧按下。</summary>
        // LB：短按 = 回切上一次武器；按住 = 装备层（方向键改投掷物语义，见 §4.2）
        public bool IsPrevWeaponPressed => KeyDownForBinding(_prevWeaponBinding) || GamepadButtonDown("Pad_PrevWeapon");

        /// <summary>设置槽位直选键方案：Alpha=数字键1-4 / Function=F1-F4 / Numpad=小键盘1-4。</summary>
        public void SetSlotKeyScheme(string scheme) => _slotKeyScheme = string.IsNullOrEmpty(scheme) ? "Alpha" : scheme;

        /// <summary>槽位 index（0 起）的直选键当帧是否按下（按当前方案解析）。</summary>
        public bool IsSlotPressed(int index)
        {
            KeyCode baseCode;
            switch (_slotKeyScheme)
            {
                case "Function": baseCode = KeyCode.F1; break;
                case "Numpad": baseCode = KeyCode.Keypad1; break;
                default: baseCode = KeyCode.Alpha1; break;   // Alpha 默认（数字键 1-4）
            }
            // 手柄方向键：直接层 = 槽位直选（上/下/左/右 → 槽 1/2/3/4）；
            // 按住 LB 进入装备层时方向键归投掷物，故此处排除装备层（§4.2）
            if (!GamepadEquipLayerHeld && index >= 0 && index < 4)
            {
                var padBind = index == 0 ? "Pad_SlotUp" : index == 1 ? "Pad_SlotDown"
                            : index == 2 ? "Pad_SlotLeft" : "Pad_SlotRight";
                if (GamepadButtonDown(padBind)) return true;
            }
            return UnityEngine.Input.GetKeyDown(baseCode + index);
        }

        public bool IsSprintHeld
        {
            get
            {
                if (GamepadButtonHeld("Pad_Sprint")) return true;   // 手柄 L3
                switch (_sprintBinding)
                {
                    case "LeftControl": return UnityEngine.Input.GetKey(KeyCode.LeftControl);
                    case "LeftAlt": return UnityEngine.Input.GetKey(KeyCode.LeftAlt);
                    default: return UnityEngine.Input.GetKey(KeyCode.LeftShift);   // LeftShift 默认（按住冲刺）
                }
            }
        }

        /// <summary>设置奔跑键（默认左Shift；可选左Ctrl）。</summary>
        public void SetSprintBinding(string binding) => _sprintBinding = string.IsNullOrEmpty(binding) ? "LeftShift" : binding;

        /// <summary>把键位绑定解析为 GetKeyDown 查询（蹲/趴/换弹等键盘绑定共用）。</summary>
        private static bool KeyDownForBinding(string binding)
        {
            var code = KeyCodeForBinding(binding);
            return code.HasValue && UnityEngine.Input.GetKeyDown(code.Value);
        }

        /// <summary>
        /// 绑定名 → KeyCode。集中一处维护，蹲/趴/换弹等所有键盘绑定共用；
        /// 想再兼容某游戏的键位，只需在这里加一条 case（并在设置面板数组里加对应项）。
        /// </summary>
        private static KeyCode? KeyCodeForBinding(string binding)
        {
            switch (binding)
            {
                case "C": return KeyCode.C;
                case "Z": return KeyCode.Z;
                case "X": return KeyCode.X;
                case "V": return KeyCode.V;
                case "B": return KeyCode.B;
                case "F": return KeyCode.F;
                case "E": return KeyCode.E;
                case "G": return KeyCode.G;
                case "H": return KeyCode.H;   // 2026-10-20 烟雾弹键默认
                case "T": return KeyCode.T;
                case "Y": return KeyCode.Y;
                case "Q": return KeyCode.Q;
                case "R": return KeyCode.R;
                case "Tab": return KeyCode.Tab;
                case "LeftControl": return KeyCode.LeftControl;
                case "LeftShift": return KeyCode.LeftShift;
                case "LeftAlt": return KeyCode.LeftAlt;
                default: return null;
            }
        }

        public void SetAimScale(float scale) => _aimScale = Mathf.Clamp(scale, 0.05f, 1f);

        public event Action OnPausePressed;
        public event Action OnFocusLost;   // 失焦边沿（true→false）：对局中自动暂停（见 Tick 焦点监视块）

        // ===== 诊断（屏幕状态条 + F11 快照用）=====
        /// <summary>输入锁定标志（诊断条/快照：区分"标志为 true 但实际锁已漂移"的状态）。</summary>
        public bool IsLocked => _locked;
        /// <summary>轴路径是否已判定失效（true=正在走像素差值兜底）。</summary>
        public bool AxisDead => _axisDead;
        /// <summary>最近一帧视角增量的实际来源路径（RAW/ZERO/像素差值/未锁定）。</summary>
        public string LastLookPath { get; private set; } = "-";
        /// <summary>每帧更新的输入诊断行：屏幕状态条与 F11 快照直接引用，一行看全链路。</summary>
        public string DiagLine { get; private set; } = "input:init";

        /// <summary>
        /// 视角路径统计摘要（F11 快照 / 每 30s 一条周期日志 / 排查"转不动"时首选）。
        /// 一眼看出本局视角主要走 RAW 还是 PIXEL、探测发了几次、有没有实锤、尖刺丢了多少。
        /// </summary>
        public string LookStatsLine()
        {
            int total = _framesRaw + _framesPixel + _framesProbe + _framesZero + _framesSwitch;
            if (total == 0)
                return $"视角路径统计: 本会话尚无锁定帧 | axisDead={_axisDead}(已证实:{_axisDeadProven})"
                       + $" unlockFallback={_unlockFallback}(已证实:{_unlockProven})";
            return $"视角路径统计: 锁定帧 {total} → RAW={_framesRaw} PIXEL={_framesPixel} PROBE={_framesProbe}"
                   + $" ZERO={_framesZero} SWITCH={_framesSwitch}"
                   + $" | 尖刺丢弃={_spikeDropped} 探测={_probeLaunched}次/实锤{_probeConfirmed}次 回中={_recenterCount}"
                   + $" | axisDead={_axisDead}(已证实:{_axisDeadProven}) unlockFallback={_unlockFallback}(已证实:{_unlockProven})";
        }

        // 状态指纹（聚焦/锁标志/光标模式/可见性 四元组）：任一变化打一条 EVENT，其余帧静默
        private string _lastFingerprint = "init";
        // 重抓生效验证：ReapplyCursorLock 设置的值在下一帧复核（GTK 下设 Locked 可能静默失败）
        private CursorLockMode _pendingVerifyMode;
        private int _pendingVerifyFrame = -1;
        private string _pendingVerifyReason = "-";

        public void SetSensitivity(float x, float y)
        {
            _sensX = Mathf.Clamp(x, 0.1f, 10f);
            _sensY = Mathf.Clamp(y, 0.1f, 10f);
        }

        public void SetSmoothing(bool enabled, float amount)
        {
            _smoothing = enabled;
            _smoothAmount = Mathf.Clamp(amount, 0f, 1f);
        }

        /// <summary>设置跳跃键绑定（避开 W+Space 键盘冲突）：Space/LeftShift/LeftControl/C/MiddleMouse</summary>
        public void SetJumpBinding(string binding) => _jumpBinding = string.IsNullOrEmpty(binding) ? "Space" : binding;

        /// <summary>设置近战/滑铲触发键（默认右键；可选鼠标中键 / PUBG 风格键盘键 V/F/C）</summary>
        public void SetMeleeTriggerBinding(string binding) => _meleeTriggerBinding = string.IsNullOrEmpty(binding) ? "RightMouse" : binding;

        /// <summary>
        /// Linux 编辑器下 <see cref="CursorLockMode.Locked"/> 的已知问题（红色错误的根因）：
        /// Unity 每帧把光标拽回窗口中心，GTK 层与 Unity 记录的位置不一致，
        /// 于是反复报 "Gtk is reporting wrong mouse position x/y inside a widget"；
        /// 同时抓取经常失败，GetAxisRaw("Mouse X/Y") 恒为 0（日志里 cursor=Locked 却 mpos≠屏幕中心）。
        /// 官方讨论区确认：换新版 Input System、无边框全屏均无效。
        /// 故编辑器内**光标模式**直接用 Confined（不再把光标拽回中心，GTK 不再报错）；
        /// 打包运行时仍用 Locked，抓取失败（指针在动但轴为 0）时自动切 Confined。
        /// 注意：这只是光标模式的选择，**视角输入仍以 GetAxisRaw 为主**，像素差值仅在轴失效时兜底
        /// ——实测 Linux 编辑器的 Input.mousePosition 本身也不可靠（单帧跳 400~500px 且来回震荡）。
        /// </summary>
        private static bool PlatformPrefersConfined => Application.platform == RuntimePlatform.LinuxEditor;

        /// <summary>
        /// W1（2026-10-21）：当前是否 WebGL 平台。
        /// 浏览器把 ESC 保留为"退出指针锁"的系统手势：指针锁定期间按 ESC，浏览器直接解锁，
        /// Unity **收不到这次 keydown**，桌面端"ESC 是对局内唯一暂停入口"的规则在 WebGL 上失效。
        /// 且浏览器要求重新进入指针锁必须发生在用户手势内，Chrome 在 ESC 解锁后还有约 1.25s 的
        /// 拒绝冷却 —— 自动重抓必然失败并与冷却机制互相拉扯。
        /// 故 WebGL 上"锁丢失"不能按桌面端自动重抓处理，而要转成暂停：由玩家点击暂停菜单的
        /// 「继续」按钮（天然是用户手势）在手势内重锁并恢复（见 <c>InputService.Tick</c> 漂移守卫分支）。
        /// 与 <see cref="PlatformPrefersConfined"/> 同风格：平台差异收敛在输入服务的既有平台分支处。
        /// 设为 public 以便 W4（设置面板在 WebGL 隐藏分辨率项）复用同一判定。
        /// </summary>
        public static bool PlatformIsWebGL => Application.platform == RuntimePlatform.WebGLPlayer;

        /// <summary>W1：WebGL 下"指针锁丢失"是否已派发过暂停（边沿去抖，避免每帧重复触发）。</summary>
        private bool _webglLockLostNotified;

        /// <summary>强制使用 Confined 光标模式（不尝试 Locked），排障用，默认 false。</summary>
        public bool ForceConfined { get; set; }
    }
}
