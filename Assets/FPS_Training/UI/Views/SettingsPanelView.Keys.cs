using System;
using System.IO;
using FPS_Training.Core;
using FPS_Training.Core.Character;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.Sensitivity;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「键位」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        /// <summary>
        /// 键位冲突提示：同一物理键被两个动作占用时会互相抢事件——
        /// 典型是"近战触发键设成 C，而趴下键默认也是 C"（一次按下两个动作同时响应），
        /// 以及默认的右键同时是"开镜"与"近战触发"（持枪时按右键会吞掉一帧扳机）。
        /// 在按钮文字后追加"（与X冲突）"，让玩家一眼看出自己配出了冲突，而不是靠猜为什么键不灵。
        /// 每次键位循环 / 面板刷新后统一调用：它按当前设置重画全部键位按钮的文字。
        /// </summary>
        private void RefreshKeyConflictMarks()
        {
            if (_current == null) return;
            var items = new[]
            {
                (_current.JumpBinding,         "跳跃",       _jumpKeyButton,         Localization.Tr("跳跃键: {0}", Localization.Tr(JumpKeyLabels[_jumpKeyIdx]))),
                (_current.MeleeTriggerBinding, "近战触发",   _meleeTriggerButton,    Localization.Tr("近战触发: {0}", Localization.Tr(MeleeTriggerLabels[_meleeTriggerIdx]))),
                (_current.CrouchBinding,       "蹲下",       _crouchKeyButton,       Localization.Tr("蹲下键: {0}", Localization.Tr(CrouchKeyLabels[_crouchKeyIdx]))),
                (_current.ProneBinding,        "趴下",       _proneKeyButton,        Localization.Tr("趴下键: {0}", Localization.Tr(ProneKeyLabels[_proneKeyIdx]))),
                (_current.SprintBinding,       "奔跑",       _sprintKeyButton,       Localization.Tr("奔跑键: {0}", Localization.Tr(SprintKeyLabels[_sprintKeyIdx]))),
                (_current.ReloadBinding,       "换弹",       _reloadKeyButton,       Localization.Tr("换弹键: {0}", Localization.Tr(ReloadKeyLabels[_reloadKeyIdx]))),
                (_current.PrevWeaponBinding,   "回切上一把", _prevWeaponKeyButton,   Localization.Tr("回切上一把: {0}", Localization.Tr(PrevWeaponKeyLabels[_prevWeaponKeyIdx]))),
                (_current.GrenadeBinding,       "手雷",       _grenadeKeyButton,       Localization.Tr("手雷键: {0}", Localization.Tr(GrenadeKeyLabels[_grenadeKeyIdx]))),
                (_current.SmokeBinding,         "烟雾",       _smokeKeyButton,         Localization.Tr("烟雾键: {0}", Localization.Tr(SmokeKeyLabels[_smokeKeyIdx]))),
                (_current.HealthPackBinding,     "血包",       _healthPackKeyButton,     Localization.Tr("血包键: {0}", Localization.Tr(HealthPackKeyLabels[_healthPackKeyIdx]))),
                (_current.AmmoBoxBinding,         "子弹盒",     _ammoBoxKeyButton,         Localization.Tr("子弹盒键: {0}", Localization.Tr(AmmoBoxKeyLabels[_ammoBoxKeyIdx])))
            };
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].Item3 == null) continue;
                string conflict = null;
                for (int j = 0; j < items.Length; j++)
                {
                    if (i == j) continue;
                    var otherBinding = items[j].Item1;
                    if (!string.IsNullOrEmpty(otherBinding) && otherBinding == items[i].Item1)
                    {
                        conflict = items[j].Item2;
                        break;
                    }
                }
                SetButtonText(items[i].Item3,
                    conflict == null ? items[i].Item4
                                     : items[i].Item4 + Localization.Tr("（与{0}冲突）", Localization.Tr(conflict)));
            }
        }

        private void CycleJumpKey()
        {
            if (_current == null) return;
            _jumpKeyIdx = (_jumpKeyIdx + 1) % JumpKeys.Length;
            _current.JumpBinding = JumpKeys[_jumpKeyIdx];
            RefreshKeyConflictMarks();   // 统一重画全部键位按钮文字（含冲突后缀）
            // 2026-10-15：草稿语义——不再即时 ApplySettings，由「应用」统一提交
        }

        private void CycleMeleeTrigger()
        {
            if (_current == null) return;
            _meleeTriggerIdx = (_meleeTriggerIdx + 1) % MeleeTriggerKeys.Length;
            _current.MeleeTriggerBinding = MeleeTriggerKeys[_meleeTriggerIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleCrouchKey()
        {
            if (_current == null) return;
            _crouchKeyIdx = (_crouchKeyIdx + 1) % CrouchKeys.Length;
            _current.CrouchBinding = CrouchKeys[_crouchKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleProneKey()
        {
            if (_current == null) return;
            _proneKeyIdx = (_proneKeyIdx + 1) % ProneKeys.Length;
            _current.ProneBinding = ProneKeys[_proneKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleSprintKey()
        {
            if (_current == null) return;
            _sprintKeyIdx = (_sprintKeyIdx + 1) % SprintKeys.Length;
            _current.SprintBinding = SprintKeys[_sprintKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleReloadKey()
        {
            if (_current == null) return;
            _reloadKeyIdx = (_reloadKeyIdx + 1) % ReloadKeys.Length;
            _current.ReloadBinding = ReloadKeys[_reloadKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CyclePrevWeaponKey()
        {
            if (_current == null) return;
            _prevWeaponKeyIdx = (_prevWeaponKeyIdx + 1) % PrevWeaponKeys.Length;
            _current.PrevWeaponBinding = PrevWeaponKeys[_prevWeaponKeyIdx];
            RefreshKeyConflictMarks();
        }

        // 战术道具键位循环（2026-10-20）：手雷 / 烟雾，草稿语义由「应用」统一提交
        private void CycleGrenadeKey()
        {
            if (_current == null) return;
            _grenadeKeyIdx = (_grenadeKeyIdx + 1) % GrenadeKeys.Length;
            _current.GrenadeBinding = GrenadeKeys[_grenadeKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleSmokeKey()
        {
            if (_current == null) return;
            _smokeKeyIdx = (_smokeKeyIdx + 1) % SmokeKeys.Length;
            _current.SmokeBinding = SmokeKeys[_smokeKeyIdx];
            RefreshKeyConflictMarks();
        }

        // 血包使用键循环（2026-10-20）：默认 B，可切 V/X/鼠标侧键，与手雷/烟雾共享冲突检测
        private void CycleHealthPackKey()
        {
            if (_current == null) return;
            _healthPackKeyIdx = (_healthPackKeyIdx + 1) % HealthPackKeys.Length;
            _current.HealthPackBinding = HealthPackKeys[_healthPackKeyIdx];
            RefreshKeyConflictMarks();
        }

        // 子弹盒使用键循环（2026-10-22）：默认 T，可切 G/H/Y/F/鼠标侧键，与手雷/烟雾/血包共享冲突检测
        private void CycleAmmoBoxKey()
        {
            if (_current == null) return;
            _ammoBoxKeyIdx = (_ammoBoxKeyIdx + 1) % AmmoBoxKeys.Length;
            _current.AmmoBoxBinding = AmmoBoxKeys[_ammoBoxKeyIdx];
            RefreshKeyConflictMarks();
        }

        private void CycleSlotKeyScheme()
        {
            if (_current == null) return;
            _slotKeyIdx = (_slotKeyIdx + 1) % SlotKeySchemes.Length;
            _current.SlotKeyScheme = SlotKeySchemes[_slotKeyIdx];
            SetButtonText(_slotKeyButton, Localization.Tr("槽位直选键: {0}", Localization.Tr(SlotKeySchemeLabels[_slotKeyIdx])));
        }
    }
}
