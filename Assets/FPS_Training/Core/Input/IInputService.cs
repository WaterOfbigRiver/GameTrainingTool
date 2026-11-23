using System;
using UnityEngine;

namespace FPS_Training.Core.Input
{
    /// <summary>
    /// 输入模式（2026-10-21 手柄接入 · 方案 A v1，见《手柄输入接入方案设计文档_20261020.md》）。
    /// <b>KeyboardMouse</b>：纯键鼠，手柄零贡献（像素级保持旧行为，零回归红线）；
    /// <b>Gamepad</b>：手柄；<b>Auto</b>：最后活动设备获胜（插上手柄即生效、拔掉回键鼠）。
    /// </summary>
    public enum InputMode
    {
        KeyboardMouse = 0,
        Gamepad,
        Auto
    }

    /// <summary>
    /// 输入服务接口
    /// </summary>
    public interface IInputService
    {
        Vector2 LookDelta { get; }
        Vector2 MoveAxis { get; }
        bool IsFiring { get; }
        bool IsJumping { get; }
        bool IsAimingPressed { get; }   // 右键（开镜）边沿：本帧按下为 true
        bool IsMeleePressed { get; }    // 近战/滑铲触发键边沿：本帧按下为 true（默认右键）
        bool IsCrouchPressed { get; }   // 蹲下键边沿：本帧按下为 true（默认 C）
        bool IsPronePressed { get; }    // 趴下键边沿：本帧按下为 true（默认 Z）
        bool IsSprintHeld { get; }      // 奔跑键按住状态（默认左Shift；蹲/趴时由控制器忽略）
        void SetSensitivity(float x, float y);
        void SetSmoothing(bool enabled, float amount);
        void SetJumpBinding(string binding);   // 跳跃键绑定（避开 W+Space 键盘冲突）
        void SetMeleeTriggerBinding(string binding);   // 近战/滑铲触发键（默认右键）
        void SetCrouchBinding(string binding);   // 蹲下键绑定（默认 Z）
        void SetProneBinding(string binding);    // 趴下键绑定（默认 C）
        void SetSprintBinding(string binding);   // 奔跑键绑定（默认左Shift）
        void SetReloadBinding(string binding);   // 换弹键绑定（默认 R）
        bool IsReloadPressed { get; }            // 换弹键当帧按下（替代原先硬编码的 KeyCode.R）
        void SetPrevWeaponBinding(string binding); // 回切上一次武器键绑定（默认 Q）
        bool IsPrevWeaponPressed { get; }        // 回切上一次武器键当帧按下（替代原先硬编码的 KeyCode.Q）
        void SetSlotKeyScheme(string scheme);    // 槽位直选键方案（Alpha/Function/Numpad）
        bool IsSlotPressed(int index);           // 槽位 index（0 起）直选键当帧按下
        // ---- 2026-10-20 战术对抗：投掷键 ----
        void SetGrenadeBinding(string binding);  // 手雷键绑定（默认 G）
        void SetSmokeBinding(string binding);    // 烟雾弹键绑定（默认 H）
        bool IsGrenadePressed { get; }           // 手雷键当帧按下
        bool IsSmokePressed { get; }             // 烟雾弹键当帧按下
        void SetHealthPackBinding(string binding);   // 血包使用键绑定（默认 V）
        bool IsHealthPackPressed { get; }            // 血包使用键当帧按下（V 或 Ctrl+3）
        void SetAmmoBoxBinding(string binding);      // 子弹盒使用键绑定（默认 T）
        bool IsAmmoBoxPressed { get; }               // 子弹盒使用键当帧按下（T 或 Ctrl+4）
        bool IsBackpackTogglePressed { get; }    // 背包栏折叠/展开键当帧按下（B，单键；Ctrl/Alt 修饰时不触发）
        bool IsPickupPressed { get; }                // 地面拾取键当帧按下（E，走近拾取物时提示按 E）
        void SetLockState(bool locked);
        event System.Action OnFocusLost;   // 应用失去焦点（true→false 边沿）：对局中失焦自动暂停用
        void SetAimScale(float scale);  // 瞄准时灵敏度倍率（叠加在 1/倍率 之上）
        void Tick();
        event Action OnPausePressed;
        // ---- 2026-10-21 手柄输入（方案 A v1）----
        // 上层消费方零改动：手柄贡献在 InputService 内部合并进既有 LookDelta / MoveAxis / 各 IsXxx。
        InputMode Mode { get; }
        void SetInputMode(InputMode mode);
        /// <summary>本帧是否检测到手柄活动（轴或键有输入）；供 Auto 模式与诊断使用。</summary>
        bool IsGamepadActive { get; }
        /// <summary>手柄视角灵敏度（独立于 KBM 的 SetSensitivity；摇杆不是 1:1 设备）。</summary>
        void SetGamepadLookSensitivity(float x, float y);
        void SetGamepadInvertY(bool invert);
        /// <summary>手柄预设："Xbox" | "PlayStation"（仅换 JoystickButton 序号表，不探测硬件）。</summary>
        void SetGamepadProfile(string profile);
        /// <summary>左/右摇杆死区（径向；左默认 0.15、右默认 0.08）。</summary>
        void SetGamepadDeadzone(float left, float right);
    }
}
