using UnityEngine;

namespace FPS_Training.Core.Input
{
    /// <summary>
    /// InputService 的手柄部分（2026-10-21，方案 A v1 · 第一期，
    /// 见《手柄输入接入方案设计文档_20261020.md》§4~§7）。
    ///
    /// <b>零回归红线（§7）</b>：
    /// · 无手柄接入（<c>Input.GetJoystickNames()</c> 为空）→ 所有手柄读取返回零/假，KBM 行为像素级不变；
    /// · <c>Mode == KeyboardMouse</c> 时手柄零贡献（即便插着手柄也不干扰 KBM 手感）；
    /// · 手柄只改变"输入来源"，不碰弹道 / 后坐 / 散布 / 命中判定。
    ///
    /// 上层消费方（FPSController / HUD / 模式控制器）零改动：手柄贡献在本文件算出后，
    /// 于 InputService 内部 OR / 合并进既有的 <c>LookDelta</c> / <c>MoveAxis</c> / 各 <c>IsXxx</c>。
    /// </summary>
    public partial class InputService
    {
        /// <summary>右摇杆基础转视角速率（度/秒）：灵敏度 1.0、杆推满时的角速度。</summary>
        private const float GamepadLookRateDegPerSec = 180f;
        /// <summary>扳机阈值：模拟轴 → 数字按下（LT 瞄准 / RT 开火）。</summary>
        private const float TriggerThreshold = 0.35f;

        private InputMode _mode = InputMode.Auto;   // 默认 Auto：插上手柄即生效、拔掉回键鼠
        private bool _autoPad;                      // Auto 模式"最后活动设备"是否为手柄（进程内 sticky）
        private float _padSensX = 1f, _padSensY = 1f;
        private bool _padInvertY = true;            // 默认反转 Y（推上 = 看上），可设置关掉
        private string _padProfile = "Xbox";
        private float _padDeadzoneLeft = 0.15f;     // 左摇杆死区（径向）
        private float _padDeadzoneRight = 0.08f;    // 右摇杆死区（视角需更灵敏）
        private bool _padAimPrevHeld, _padAimPressed;
        private bool _padActiveThisFrame;

        /// <summary>当前生效模式。Auto 会解析为实际胜出的设备（供 UI / 诊断显示）。</summary>
        public InputMode Mode => _mode == InputMode.Auto
            ? (_autoPad ? InputMode.Gamepad : InputMode.KeyboardMouse)
            : _mode;

        /// <summary>本帧是否检测到手柄活动（摇杆出死区 / 扳机 / 按键）。</summary>
        public bool IsGamepadActive => _padActiveThisFrame;

        public void SetInputMode(InputMode mode)
        {
            _mode = mode;
            if (mode != InputMode.Auto) _autoPad = mode == InputMode.Gamepad;
        }

        /// <summary>手柄视角灵敏度，独立于 KBM 的 SetSensitivity（摇杆不是 1:1 设备，不能复用）。</summary>
        public void SetGamepadLookSensitivity(float x, float y)
        {
            _padSensX = Mathf.Clamp(x, 0.1f, 5f);
            _padSensY = Mathf.Clamp(y, 0.1f, 5f);
        }

        public void SetGamepadInvertY(bool invert) => _padInvertY = invert;

        /// <summary>"Xbox" | "PlayStation"：只换 JoystickButton 序号表，运行时不探测硬件（§4.3）。</summary>
        public void SetGamepadProfile(string profile)
            => _padProfile = string.IsNullOrEmpty(profile) ? "Xbox" : profile;

        public void SetGamepadDeadzone(float left, float right)
        {
            _padDeadzoneLeft = Mathf.Clamp(left, 0f, 0.5f);
            _padDeadzoneRight = Mathf.Clamp(right, 0f, 0.5f);
        }

        // ===== 设备存在性与启用判定 =====

        private static bool GamepadPresent()
        {
            var names = UnityEngine.Input.GetJoystickNames();
            if (names == null) return false;
            for (int i = 0; i < names.Length; i++)
                if (!string.IsNullOrEmpty(names[i])) return true;
            return false;
        }

        /// <summary>手柄是否被允许贡献：模式允许且设备存在。KBM 模式恒 false（零回归红线）。</summary>
        private bool GamepadEnabled => Mode != InputMode.KeyboardMouse && GamepadPresent();

        // ===== 供设置页回显与门禁断言的只读快照（已钳制后的生效值）=====
        public float GamepadSensX => _padSensX;
        public float GamepadSensY => _padSensY;
        public float GamepadDeadzoneLeft => _padDeadzoneLeft;
        public float GamepadDeadzoneRight => _padDeadzoneRight;
        public bool GamepadInvertY => _padInvertY;
        public string GamepadProfile => _padProfile;

        /// <summary>
        /// 径向死区：出死区后重新归一化到 0..1，避免刚出死区时的跳变（§4.4）。
        /// public 以便门禁直接断言死区行为（无头环境下没有真实摇杆，读不到轴）。
        /// </summary>
        public static Vector2 ApplyRadialDeadzone(Vector2 v, float dz)
        {
            float mag = v.magnitude;
            if (mag <= dz || mag < 1e-6f) return Vector2.zero;
            float scaled = (mag - dz) / Mathf.Max(1e-4f, 1f - dz);
            return (v / mag) * Mathf.Min(1f, scaled);
        }

        // ===== 读数 =====

        /// <summary>左摇杆 → 移动向量（径向死区，未做额外曲线：移动保持线性手感）。</summary>
        public Vector2 GamepadMove()
        {
            if (!GamepadEnabled) return Vector2.zero;
            var raw = new Vector2(UnityEngine.Input.GetAxis("Horizontal"), UnityEngine.Input.GetAxis("Vertical"));
            return ApplyRadialDeadzone(raw, _padDeadzoneLeft);
        }

        /// <summary>
        /// 右摇杆 → 本帧视角增量（度/帧）。乘 dt 是因为摇杆是"位置输入"（持续转动），
        /// 而鼠标是"增量输入"——两者量纲不同，必须换算，否则帧率越高转得越快。
        /// 依次应用：径向死区 → 灵敏度 → 反转 Y → 开镜倍率（复用 KBM 的 _aimScale）。
        /// </summary>
        public Vector2 GamepadLookDelta()
        {
            if (!GamepadEnabled) return Vector2.zero;
            var raw = new Vector2(UnityEngine.Input.GetAxis("Look X"), UnityEngine.Input.GetAxis("Look Y"));
            var v = ApplyRadialDeadzone(raw, _padDeadzoneRight);
            if (v.sqrMagnitude <= 0f) return Vector2.zero;
            float dt = UnityEngine.Time.deltaTime;
            float dx = v.x * _padSensX * GamepadLookRateDegPerSec * dt * _aimScale;
            float dy = (_padInvertY ? -v.y : v.y) * _padSensY * GamepadLookRateDegPerSec * dt * _aimScale;
            return new Vector2(dx, dy);
        }

        /// <summary>RT 按住 = 开火（IsFiring 是按住态，直接用阈值即可）。</summary>
        public bool GamepadFireHeld()
        {
            if (!GamepadEnabled) return false;
            return UnityEngine.Input.GetAxis("Trigger RT") > TriggerThreshold;
        }

        /// <summary>LT 按住 = 瞄准/开镜。</summary>
        public bool GamepadAimHeld()
        {
            if (!GamepadEnabled) return false;
            return UnityEngine.Input.GetAxis("Trigger LT") > TriggerThreshold;
        }

        /// <summary>LT 的"本帧按下"边沿：IsAimingPressed 要的是边沿语义，而扳机是模拟轴只能自算。</summary>
        public bool GamepadAimPressed => _padAimPressed;

        private static KeyCode PadKey(int buttonIndex) => KeyCode.JoystickButton0 + buttonIndex;

        /// <summary>
        /// 手柄绑定名 → JoystickButton 序号（Xbox / PlayStation 两套表，§4.1 / §4.3）。
        /// 面键与肩键序号随手柄型号而变，故由预设表吸收，不在运行时区分硬件。
        /// </summary>
        public int PadButtonForBinding(string binding)
        {
            bool ps = _padProfile == "PlayStation";
            switch (binding)
            {
                case "Pad_Jump": return 0;                 // A / ×
                case "Pad_Crouch": return 1;               // B / ○
                case "Pad_Melee": return 2;                // X / □
                case "Pad_Prone": return 3;                // Y / △
                case "Pad_PrevWeapon": return 4;           // LB / L1
                case "Pad_Reload": return 5;               // RB / R1
                case "Pad_Menu": return ps ? 8 : 6;        // Select(View) / Share
                case "Pad_Pause": return ps ? 9 : 7;       // Start / Options
                case "Pad_Sprint": return ps ? 10 : 8;     // L3
                case "Pad_Grenade": return ps ? 11 : 9;    // R3
                case "Pad_SlotUp": return 12;              // 方向键 上
                case "Pad_SlotDown": return 13;            // 方向键 下
                case "Pad_SlotLeft": return 14;            // 方向键 左
                case "Pad_SlotRight": return 15;           // 方向键 右
                default: return -1;
            }
        }

        public bool GamepadButtonDown(string binding)
        {
            if (!GamepadEnabled) return false;
            int idx = PadButtonForBinding(binding);
            return idx >= 0 && UnityEngine.Input.GetKeyDown(PadKey(idx));
        }

        public bool GamepadButtonHeld(string binding)
        {
            if (!GamepadEnabled) return false;
            int idx = PadButtonForBinding(binding);
            return idx >= 0 && UnityEngine.Input.GetKey(PadKey(idx));
        }

        /// <summary>装备层：按住 LB 时方向键语义由"槽位直选"切换为"投掷物 / 血包"（§4.2）。</summary>
        public bool GamepadEquipLayerHeld => GamepadButtonHeld("Pad_PrevWeapon");

        // ===== 每帧推进（由 Tick 调用）=====

        private void TickGamepad()
        {
            // 扳机边沿（LT）
            bool aimHeld = GamepadAimHeld();
            _padAimPressed = aimHeld && !_padAimPrevHeld;
            _padAimPrevHeld = aimHeld;

            // 本帧手柄活动性：供 Auto 模式与诊断行使用
            bool padBusy = false;
            if (GamepadPresent())
            {
                padBusy = GamepadMove().sqrMagnitude > 0f
                          || GamepadLookDelta().sqrMagnitude > 0f
                          || GamepadFireHeld() || aimHeld
                          || GamepadButtonHeld("Pad_Jump") || GamepadButtonHeld("Pad_Crouch")
                          || GamepadButtonHeld("Pad_Reload") || GamepadButtonHeld("Pad_Sprint")
                          || GamepadButtonHeld("Pad_Pause");
            }
            _padActiveThisFrame = padBusy;

            // Auto：最后活动设备获胜，进程内 sticky（§7 模式记忆——不来回抖动）
            if (_mode == InputMode.Auto)
            {
                if (padBusy) _autoPad = true;
                else if (_autoPad && (UnityEngine.Input.anyKeyDown
                                      || Mathf.Abs(UnityEngine.Input.GetAxis("Mouse X")) > 0.01f
                                      || Mathf.Abs(UnityEngine.Input.GetAxis("Mouse Y")) > 0.01f))
                    _autoPad = false;
            }

            // Start（暂停）：与 Esc 同一入口，走 OnPausePressed
            if (GamepadButtonDown("Pad_Pause")) OnPausePressed?.Invoke();
        }
    }
}
