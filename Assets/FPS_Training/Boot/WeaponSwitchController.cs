using System;
using System.Collections.Generic;
using FPS_Training.Core;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.UI;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 武器切换控制器：配装槽位切换（1/2 长枪、3 手枪、4 匕首，Q 回切上一次）、
    /// 换弹策略下发。从 GameBootstrap 拆出，集中管理切换状态与 HUD 联动，缩减 god-object。
    /// </summary>
    public sealed class WeaponSwitchController
    {
        // 配装槽位索引：0=长枪1 1=长枪2 2=手枪 3=匕首；
        // _lastSlotIndex = 当前槽位；_prevSlotIndex = 上一次槽位（Q 键回切用）
        private int _lastSlotIndex;
        private int _prevSlotIndex;

        private readonly IWeaponService _weapon;
        private GameSettings _settings;   // 设置可在运行时被替换，故用 SetSettings 重新指向
        private readonly ITrainingHUD _hud;
        private IInputService _input;     // 换枪键位（槽位方案 / 回切键）由输入服务按设置解析

        public WeaponSwitchController(IWeaponService weapon, GameSettings settings, ITrainingHUD hud, IInputService input)
        {
            _weapon = weapon;
            _settings = settings;
            _hud = hud;
            _input = input;
        }

        /// <summary>运行期输入服务被替换时重新指向。</summary>
        public void SetInput(IInputService input) => _input = input;

        /// <summary>运行期设置对象被替换时重新指向（避免持有过期引用）。</summary>
        public void SetSettings(GameSettings settings)
        {
            _settings = settings;
            PushSwitchKeyHint();
        }

        /// <summary>
        /// 把"换枪键位提示"按当前设置推送给 HUD。槽位直选键方案（数字键/F1-F4/小键盘）
        /// 与回切键（Q/E/Tab…）都可在设置里改，提示必须随之生成，否则玩家照提示按会按错。
        /// </summary>
        public void PushSwitchKeyHint()
        {
            if (_hud == null) return;
            var scheme = _settings?.SlotKeyScheme;
            var prev = string.IsNullOrEmpty(_settings?.PrevWeaponBinding) ? "Q" : _settings.PrevWeaponBinding;
            string SlotLabel(int i)
            {
                switch (scheme)
                {
                    case "Function": return "F" + (i + 1);
                    case "Numpad": return Localization.Tr("小键盘") + (i + 1);
                    default: return (i + 1).ToString();   // Alpha 默认：数字键 1-4
                }
            }
            _hud.SetWeaponSwitchHint(
                Localization.Tr("{0}/{1} 长枪 · {2} 手枪 · {3} 匕首 · {4} 切换上一次",
                    SlotLabel(0), SlotLabel(1), SlotLabel(2), SlotLabel(3), prev));
        }

        /// <summary>开局/重置：槽位回到 0，并把槽位列表推送给 HUD。</summary>
        public void ResetSlotState()
        {
            _lastSlotIndex = 0;
            _hud?.SetWeaponSlots(LoadoutSlots(), _lastSlotIndex);
        }

        /// <summary>2026-10-12：只把当前配装槽位列表推送给 HUD，不动 <c>_lastSlotIndex</c>。
        /// 用途：训练计划步骤切换（OnPlanStepStarted）—— 不重置玩家手动切过的枪，
        /// 但仍需保证底部武器栏铺出（用户报"训练计划第一次进没枪的背包"）。
        /// 若直接用 ResetSlotState 会把 lastSlotIndex 拍回 0、覆盖玩家的手动选择。</summary>
        public void RefreshHudSlots()
        {
            _hud?.SetWeaponSlots(LoadoutSlots(), _lastSlotIndex);
        }

        /// <summary>数字键 1-6 切换武器（对应 WeaponCatalog 预设顺序）</summary>
        public void HandleWeaponSwitch()
        {
            if (_weapon == null) return;
            var slots = LoadoutSlots();
            // 槽位直选键方案与"回切上一次"键均走设置（默认数字键 1-4 + Q），不再硬编码。
            // 无输入服务时回退到原生默认，保证不会因注入缺失而切不了枪。
            if (_input != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (_input.IsSlotPressed(i)) EquipSlot(i, slots);
                }
                if (_input.IsPrevWeaponPressed) EquipSlot(_prevSlotIndex, slots);
            }
            else
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (UnityEngine.Input.GetKeyDown(KeyCode.Alpha1 + i)) EquipSlot(i, slots);
                }
                if (UnityEngine.Input.GetKeyDown(KeyCode.Q)) EquipSlot(_prevSlotIndex, slots);
            }
        }

        private WeaponDef[] LoadoutSlots()
        {
            return (_settings != null && _settings.Loadout != null)
                ? _settings.Loadout.Slots()
                : LoadoutConfig.Default.Slots();
        }

        private void EquipSlot(int index, WeaponDef[] slots)
        {
            if (slots == null || index < 0 || index >= slots.Length) return;
            var w = slots[index];
            if (w == null) return;
            _weapon.CancelReload();   // 切枪打断换弹（不补弹）
            _prevSlotIndex = _lastSlotIndex;   // 记录"上一次"用于 Q 回切
            _lastSlotIndex = index;
            _weapon.Equip(w);
            _hud?.SetWeapon(w.DisplayName);
            _hud?.SetActiveWeapon(index);
            GameDebugger.Event("Boot", $"切换武器: 槽{index} {w.DisplayName}（{w.Mode} rpm={w.FireRateRpm} 弹匣={w.MagSize}）");
        }

        /// <summary>把设置里的换弹时长/备弹下发给武器服务（Core 不反向依赖持久化层）</summary>
        public void ApplyAmmoPolicy()
        {
            PushSwitchKeyHint();   // 设置刚被应用：同步刷新换枪键位提示
            if (_weapon == null || _settings == null) return;
            _weapon.SetAmmoPolicy(_settings.ReloadSecOverride, _settings.ReserveAmmoLongGun, _settings.ReserveAmmoSidearm);
            _weapon.SetAutoReload(_settings.AutoReload);   // 自动换弹开关随设置生效（关闭后打空需手动按换弹键）
            _weapon.SetMeleeDash(_settings.MeleeDashEnabled);
            _weapon.SetRecoilScale(_settings.RecoilStrength);   // 后坐强度随设置生效
            _weapon.SetJitterScale(_settings.RecoilJitterScale);   // 抖动倍率随设置生效（呼吸手抖/随机散布）
            _weapon.SetShotgunConfig(_settings.ShotgunMagSize, _settings.ShotgunPellets);   // 霰弹枪弹匣/碎片数随设置生效
        }
    }
}
