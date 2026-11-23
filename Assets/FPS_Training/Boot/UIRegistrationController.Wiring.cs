using FPS_Training.Core.Input;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// UIRegistrationController 的「装配辅助」部分（T4 大文件拆分，2026-10-21）。
    ///
    /// 从主文件移出的是两组内聚内容：
    ///  · 视图创建与输入设置下发的通用漏斗（<c>CreateView</c> / <c>ApplyInputSettings</c> / <c>ParseInputMode</c>）；
    ///  · 开发期点击埋点的初始化与"设计期望"登记（<c>SetupUiClickLog</c>）。
    ///
    /// 纯搬家、行为不变：主文件的 <c>Register()</c> 仍是 430 行级的巨型方法，
    /// 本次只把文件降到 500 行以内（纪律要求）；<c>Register()</c> 自身的按视图分段
    /// 属更大改动，留待后续专项。
    /// </summary>
    public sealed partial class UIRegistrationController
    {
        private T CreateView<T>(string name) where T : ViewBase
        {
            var go = new GameObject(name);
            go.transform.SetParent(_owner);
            return go.AddComponent<T>();
        }

        /// <summary>
        /// 输入设置下发统一漏斗（T5②，2026-10-16）：新手引导完成 / 设置页应用 / HUD 快捷灵敏度
        /// 三处原本各写一份 11 项 SetXxx 下发，口径漂移时要同步改三处——现收敛到本方法。
        /// HUD 快捷灵敏度只改了灵敏度字段，其余项重发的是当前设置值，重复下发幂等无害。
        /// </summary>
        private static void ApplyInputSettings(IInputService inputSvc, GameSettings s)
        {
            inputSvc.SetSensitivity(s.MouseSensitivity, s.MouseSensitivityY);
            inputSvc.SetSmoothing(s.MouseSmoothing, s.MouseSmoothingAmount);
            inputSvc.SetJumpBinding(s.JumpBinding);
            inputSvc.SetMeleeTriggerBinding(s.MeleeTriggerBinding);
            inputSvc.SetCrouchBinding(s.CrouchBinding);
            inputSvc.SetProneBinding(s.ProneBinding);
            inputSvc.SetSprintBinding(s.SprintBinding);
            inputSvc.SetReloadBinding(s.ReloadBinding);
            // 2026-10-20 战术对抗：投掷键（设置页改动即时生效，不必等下一局）
            inputSvc.SetGrenadeBinding(s.GrenadeBinding);
            inputSvc.SetSmokeBinding(s.SmokeBinding);
            // 血包使用键（设置页改动即时生效）
            inputSvc.SetHealthPackBinding(s.HealthPackBinding);
            // 子弹盒使用键（设置页改动即时生效）
            inputSvc.SetAmmoBoxBinding(s.AmmoBoxBinding);
            inputSvc.SetPrevWeaponBinding(s.PrevWeaponBinding);
            inputSvc.SetSlotKeyScheme(s.SlotKeyScheme);
            // 2026-10-21 手柄（方案 A v1）：模式 / 预设 / 灵敏度 / 反转 / 死区随设置即时下发。
            // 默认 InputMode="Auto" 且未接手柄时手柄侧恒零贡献 —— KBM 行为不受影响（零回归红线）。
            inputSvc.SetInputMode(ParseInputMode(s.InputMode));
            inputSvc.SetGamepadProfile(s.GamepadProfile);
            inputSvc.SetGamepadLookSensitivity(s.GamepadLookSensX, s.GamepadLookSensY);
            inputSvc.SetGamepadInvertY(s.GamepadInvertY);
            inputSvc.SetGamepadDeadzone(s.GamepadDeadzoneLeft, s.GamepadDeadzoneRight);
        }

        /// <summary>设置里的输入模式字符串 → 枚举（非法值回落 Auto，与 GameSettings.Sanitize 同口径）。</summary>
        private static InputMode ParseInputMode(string mode)
        {
            switch (mode)
            {
                case "KeyboardMouse": return InputMode.KeyboardMouse;
                case "Gamepad": return InputMode.Gamepad;
                default: return InputMode.Auto;
            }
        }

        /// <summary>
        /// 开发期埋点：给「按钮点击测试日志」补上运行现场 + 登记关键按钮的"设计期望"文案。
        /// 每次点击都会额外记一段现场（当前页 / 是否暂停 / 是否有会话 / 语言版本），
        /// 事后判断"某按钮在这个状态下反应是否符合设计期望"就靠它。
        /// 验收通过后与 UiClickLog 一并删除。
        /// </summary>
        private void SetupUiClickLog(ViewNavigator navigator)
        {
            UiClickLog.Init();
            UiClickLog.ContextProvider = () =>
                $"view={navigator.CurrentViewId ?? "null"}"
                + $" 暂停={(_trainingFlow != null && _trainingFlow.IsPaused ? 1 : 0)}"
                + $" 会话={(_trainingFlow != null && _trainingFlow.HasRunningSession ? 1 : 0)}"
                + $" 语言版本={Localization.Version}";

            // 关键按钮的"设计期望"文案：事后逐条核对反应是否符合预期就对照这一列。
            // 只需登记高频/高风险按钮，其余显示为 "-"；按钮名取自各视图的 CreateButton 第一参。
            UiClickLog.SetExpect("MainMenuView", "BtnStart", "进入训练库(ScenarioBrowser)");
            UiClickLog.SetExpect("MainMenuView", "BtnSettings", "打开设置页，底部「返回」回主菜单");
            UiClickLog.SetExpect("ScenarioBrowserView", "BtnBack", "返回主菜单（不经配装/倒计时）");
            UiClickLog.SetExpect("SettingsPanelView", "BtnResetHud", "HUD 组件开关/透明度复位 + 生成方向预告恢复为开");
            UiClickLog.SetExpect("SettingsPanelView", "HudSpawnHint", "即时切换生成方向预告，下一局靶生成时生效");
        }
    }
}
