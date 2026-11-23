using FPS_Training.Core.Input;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 手柄输入门禁（2026-10-21，方案 A v1，见《手柄输入接入方案设计文档_20261020.md》§8）。
    ///
    /// 说明：无头环境没有真实摇杆，凡是"读轴"的路径（GamepadMove / GamepadLookDelta）
    /// 在测试中天然为零，故本 Fixture 锁的是**不依赖硬件的契约**：
    /// 死区算法、按钮映射表、模式语义、参数钳制、以及最要紧的
    /// 「KBM 模式下手柄零贡献」这条零回归红线。
    /// </summary>
    [TestFixture]
    public class GamepadInputTests
    {
        private const float Eps = 1e-4f;

        // ===== 1. 死区（§4.4）=====

        [Test]
        public void Deadzone_BelowThreshold_ReturnsZero()
        {
            var v = InputService.ApplyRadialDeadzone(new Vector2(0.1f, 0f), 0.15f);
            Assert.IsTrue(v.sqrMagnitude < Eps, "摇杆量小于死区时应返回零向量（防漂移）");
        }

        [Test]
        public void Deadzone_AboveThreshold_RescalesFromZero()
        {
            var v = InputService.ApplyRadialDeadzone(new Vector2(0.5f, 0f), 0.15f);
            // 出死区后重新归一化：(0.5-0.15)/(1-0.15) ≈ 0.4118，避免刚出死区的跳变
            Assert.IsTrue(v.x > 0f && v.x < 0.5f, "出死区后应按 (mag-dz)/(1-dz) 重新标定，而不是直接透传原值");
            Assert.IsTrue(Mathf.Abs(v.x - 0.4118f) < 0.01f, $"归一化值不符预期，实际 {v.x:F4}");
        }

        [Test]
        public void Deadzone_FullDeflection_ReachesOne()
        {
            var v = InputService.ApplyRadialDeadzone(new Vector2(1f, 0f), 0.15f);
            Assert.IsTrue(Mathf.Abs(v.x - 1f) < Eps, "推满时应达到 1（否则手柄永远推不满量程）");
        }

        [Test]
        public void Deadzone_IsRadial_NotPerAxis()
        {
            // 径向：单轴 0.1 未过死区，但合成模长 0.141 > 0.1 时应有输出
            var v = InputService.ApplyRadialDeadzone(new Vector2(0.1f, 0.1f), 0.1f);
            Assert.IsTrue(v.sqrMagnitude > Eps, "死区应按模长（径向）判定，而非逐轴判定");
        }

        // ===== 2. 默认映射契约（§4.1，防日后改序号混乱）=====

        [Test]
        public void XboxProfile_DefaultButtonMap()
        {
            var input = new InputService();
            input.SetGamepadProfile("Xbox");
            Assert.AreEqual(0, input.PadButtonForBinding("Pad_Jump"), "Xbox: A = 跳跃");
            Assert.AreEqual(1, input.PadButtonForBinding("Pad_Crouch"), "Xbox: B = 蹲");
            Assert.AreEqual(2, input.PadButtonForBinding("Pad_Melee"), "Xbox: X = 近战/滑铲");
            Assert.AreEqual(3, input.PadButtonForBinding("Pad_Prone"), "Xbox: Y = 趴");
            Assert.AreEqual(4, input.PadButtonForBinding("Pad_PrevWeapon"), "Xbox: LB = 回切武器 / 装备层");
            Assert.AreEqual(5, input.PadButtonForBinding("Pad_Reload"), "Xbox: RB = 换弹");
            Assert.AreEqual(7, input.PadButtonForBinding("Pad_Pause"), "Xbox: Start = 暂停");
            Assert.AreEqual(8, input.PadButtonForBinding("Pad_Sprint"), "Xbox: L3 = 冲刺");
            Assert.AreEqual(12, input.PadButtonForBinding("Pad_SlotUp"), "方向键上 = 槽位 1");
        }

        [Test]
        public void PlayStationProfile_DiffersFromXbox()
        {
            var input = new InputService();
            input.SetGamepadProfile("PlayStation");
            // PS 上 L3/R3/Share/Options 的序号与 XInput 不同（面键序号恰好一致）
            Assert.AreEqual(9, input.PadButtonForBinding("Pad_Pause"), "PS: Options = 暂停（序号 9）");
            Assert.AreEqual(8, input.PadButtonForBinding("Pad_Menu"), "PS: Share = 菜单（序号 8）");
            Assert.AreEqual(10, input.PadButtonForBinding("Pad_Sprint"), "PS: L3 = 冲刺（序号 10）");
            Assert.AreEqual(-1, input.PadButtonForBinding("Pad_Nonexistent"), "未知绑定应返回 -1（不误判成按钮 0）");
        }

        // ===== 3. 模式语义（§2-2 / §7）=====

        [Test]
        public void DefaultMode_IsAuto_AndResolvesToKeyboardMouseWithoutPad()
        {
            var input = new InputService();
            // 无头环境无手柄：Auto 应解析为 KeyboardMouse（手柄零贡献）
            Assert.IsTrue(input.Mode == InputMode.KeyboardMouse,
                "默认 Auto 且未检测到手柄时应解析为 KeyboardMouse");
        }

        [Test]
        public void SetInputMode_IsRespected()
        {
            var input = new InputService();
            input.SetInputMode(InputMode.Gamepad);
            Assert.IsTrue(input.Mode == InputMode.Gamepad, "显式设为 Gamepad 后 Mode 应为 Gamepad");
            input.SetInputMode(InputMode.KeyboardMouse);
            Assert.IsTrue(input.Mode == InputMode.KeyboardMouse, "显式设为 KeyboardMouse 后应切回键鼠");
        }

        // ===== 4. 零回归红线：KBM 模式下手柄零贡献 =====

        [Test]
        public void KeyboardMouseMode_GamepadContributesNothing()
        {
            var input = new InputService();
            input.SetInputMode(InputMode.KeyboardMouse);
            Assert.IsTrue(input.GamepadMove().sqrMagnitude < Eps, "KBM 模式下左摇杆不得贡献移动");
            Assert.IsTrue(input.GamepadLookDelta().sqrMagnitude < Eps, "KBM 模式下右摇杆不得贡献视角");
            Assert.IsTrue(!input.GamepadFireHeld(), "KBM 模式下 RT 不得触发开火");
            Assert.IsTrue(!input.GamepadAimHeld(), "KBM 模式下 LT 不得触发开镜");
            Assert.IsTrue(!input.GamepadButtonDown("Pad_Jump"), "KBM 模式下手柄按键不得触发跳跃");
            Assert.IsTrue(!input.GamepadEquipLayerHeld, "KBM 模式下不得进入装备层");
        }

        // ===== 5. 参数钳制（§4.4）=====

        [Test]
        public void GamepadSettings_AreClamped()
        {
            var input = new InputService();
            input.SetGamepadLookSensitivity(99f, -5f);
            Assert.IsTrue(Mathf.Abs(input.GamepadSensX - 5f) < Eps, "手柄灵敏度上限 5");
            Assert.IsTrue(Mathf.Abs(input.GamepadSensY - 0.1f) < Eps, "手柄灵敏度下限 0.1");
            input.SetGamepadDeadzone(9f, -1f);
            Assert.IsTrue(Mathf.Abs(input.GamepadDeadzoneLeft - 0.5f) < Eps, "死区上限 0.5");
            Assert.IsTrue(Mathf.Abs(input.GamepadDeadzoneRight - 0f) < Eps, "死区下限 0");
        }

        [Test]
        public void GamepadDefaults_MatchContract()
        {
            var input = new InputService();
            Assert.IsTrue(input.GamepadInvertY, "右摇杆 Y 默认反转（推上 = 看上）");
            Assert.AreEqual("Xbox", input.GamepadProfile, "默认预设为 Xbox");
            Assert.IsTrue(Mathf.Abs(input.GamepadDeadzoneLeft - 0.15f) < Eps, "左摇杆死区默认 0.15");
            Assert.IsTrue(Mathf.Abs(input.GamepadDeadzoneRight - 0.08f) < Eps, "右摇杆死区默认 0.08");
        }

        // ===== 6. GameSettings 持久化字段与 Sanitize =====

        [Test]
        public void GameSettings_Defaults_AndSanitize()
        {
            var s = new GameSettings();
            Assert.AreEqual("Auto", s.InputMode, "默认输入模式为 Auto（插上手柄即生效）");
            Assert.AreEqual("Xbox", s.GamepadProfile, "默认手柄预设 Xbox");
            Assert.IsTrue(s.GamepadInvertY, "默认反转 Y");

            // 坏存档：非法值应在 Sanitize 后回落，而不是让手柄"完全没反应"
            s.InputMode = "Gamepadd";
            s.GamepadProfile = "";
            s.GamepadLookSensX = 999f;
            s.GamepadDeadzoneLeft = -3f;
            s.Sanitize();
            Assert.AreEqual("Auto", s.InputMode, "非法输入模式应回落 Auto");
            Assert.AreEqual("Xbox", s.GamepadProfile, "空预设应回落 Xbox");
            Assert.IsTrue(Mathf.Abs(s.GamepadLookSensX - 5f) < Eps, "超范围灵敏度应钳到 5");
            Assert.IsTrue(Mathf.Abs(s.GamepadDeadzoneLeft - 0f) < Eps, "负死区应钳到 0");
        }
    }
}
