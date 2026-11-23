using System;
using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>TrainingHUDView 的「底部武器栏」子面板（槽位构建 / 高亮切换 / 换枪键位提示）。从主文件拆出的 partial，行为不变。</summary>
    public partial class TrainingHUDView
    {
        public void SetWeapon(string weaponName)
        {
            _lastWeaponName = weaponName;
            if (_weaponText != null) _weaponText.text = $"{Localization.Tr("武器")}: {Localization.Tr(weaponName)}";
        }

        /// <summary>构建/重建底部武器栏：按配装槽位铺出"数字键 + 武器名"方框，并高亮 activeIndex。</summary>
        public void SetWeaponSlots(FPS_Training.Data.Models.WeaponDef[] slots, int activeIndex)
        {
            _weaponSlotDefs = slots;
            _activeSlotIndex = activeIndex;
            RebuildWeaponBar();
        }

        /// <summary>更新武器栏旁的换枪键位提示文案（由 WeaponSwitchController 按当前设置生成）。</summary>
        public void SetWeaponSwitchHint(string text)
        {
            _lastSwitchHint = text;
            if (_weaponHintText != null && !string.IsNullOrEmpty(text)) _weaponHintText.text = text;
        }

        /// <summary>切换高亮：数字键换枪后调用，重画当前武器的方框底色与文字色。</summary>
        public void SetActiveWeapon(int index)
        {
            _activeSlotIndex = index;
            for (int i = 0; i < _weaponSlotBgs.Count; i++)
            {
                bool active = i == index;
                if (_weaponSlotBgs[i] != null)
                    _weaponSlotBgs[i].color = active
                        ? new Color(0.28f, 0.55f, 0.75f, 0.95f)   // 当前武器：蓝青高亮
                        : new Color(0.12f, 0.13f, 0.16f, 0.7f);    // 其余：暗灰
                if (_weaponSlotNames[i] != null)
                    _weaponSlotNames[i].color = active ? UITheme.Highlight : UITheme.TextSecondary;
                if (_weaponSlotKeys[i] != null)
                    _weaponSlotKeys[i].color = active ? UITheme.Highlight : UITheme.TextSecondary;
            }
        }

        private void RebuildWeaponBar()
        {
            if (_weaponBar == null || _weaponSlotDefs == null) return;
            // 清理旧槽位
            for (int i = _weaponBar.childCount - 1; i >= 0; i--)
                Destroy(_weaponBar.GetChild(i).gameObject);
            _weaponSlotRoots.Clear();
            _weaponSlotBgs.Clear();
            _weaponSlotNames.Clear();
            _weaponSlotKeys.Clear();

            int n = _weaponSlotDefs.Length;
            float slotW = 116f, gap = 8f;
            float totalW = n * slotW + (n - 1) * gap;
            _weaponBar.sizeDelta = new Vector2(totalW, 60f);

            for (int i = 0; i < n; i++)
            {
                var w = _weaponSlotDefs[i];
                if (w == null) continue;
                float x = -totalW / 2f + slotW / 2f + i * (slotW + gap);
                var slot = CreatePanel($"WeaponSlot{i}", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(slotW, 56f), new Vector2(0.5f, 0.5f), new Color(0.12f, 0.13f, 0.16f, 0.7f));
                slot.SetParent(_weaponBar, false);
                slot.anchoredPosition = new Vector2(x, 0f);

                // 数字键（顶部）
                var key = CreateText($"WeaponKey{i}", (i + 1).ToString(), 16, UITheme.TextSecondary,
                    TextAnchor.UpperCenter, slot, new Vector2(slotW, 20f), new Vector2(0f, -3f));
                key.text = (i + 1).ToString();
                // 武器名（底部）：CreateText 已按当前语言翻译 DisplayName（缺键回退原文）
                var name = CreateText($"WeaponName{i}", w.DisplayName, 18, UITheme.TextPrimary,
                    TextAnchor.MiddleCenter, slot, new Vector2(slotW - 10f, 28f), new Vector2(0f, -15f));

                _weaponSlotRoots.Add(slot);
                _weaponSlotBgs.Add(slot.GetComponent<UnityEngine.UI.Image>());
                _weaponSlotNames.Add(name);
                _weaponSlotKeys.Add(key);
            }
            SetActiveWeapon(_activeSlotIndex);
        }
    }
}
