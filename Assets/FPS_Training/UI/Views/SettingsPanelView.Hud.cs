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
    /// <summary>SettingsPanelView 的「显示设置」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        private HudComponentConfig FindHud(string id)
        {
            if (_current == null || _current.HudComponents == null) return null;
            foreach (var c in _current.HudComponents) if (c.Id == id) return c;
            return null;
        }

        private void ToggleHud(int idx)
        {
            var c = FindHud(_hudIds[idx]);
            if (c != null) c.Enabled = !c.Enabled;
            RefreshHudToggles();
            ApplySettings();
        }

        private void RefreshHudToggles()
        {
            for (int i = 0; i < _hudToggleButtons.Count; i++)
            {
                if (_hudToggleButtons[i] == null) continue;
                var c = FindHud(_hudIds[i]);
                bool on = c == null || c.Enabled;
                var lbl = _hudToggleButtons[i].GetComponentInChildren<Text>();
                if (lbl != null) lbl.text = Localization.Tr(HudLabel(i)) + (on ? Localization.Tr(": 开") : Localization.Tr(": 关"));
                var img = _hudToggleButtons[i].GetComponent<Image>();
                if (img != null) img.color = on ? UITheme.ButtonHighlight : UITheme.ButtonBg;
            }
        }

        private static string HudLabel(int i)
        {
            switch (i)
            {
                case 0: return "状态栏";
                case 1: return "FPS";
                case 2: return "场景提示";
                case 3: return "准星";
                default: return "弹药";   // 2026-10-14：旧实现 default 返回"准星"，第 5 项（弹药）被显示成第二个"准星"
            }
        }

        private void ResetHud()
        {
            if (_current != null)
            {
                // 生成方向预告属 HUD 组件配置，随"重置 HUD"一并还原默认（默认开）
                _current.ShowSpawnHint = new GameSettings().ShowSpawnHint;
                _current.HudComponents = new System.Collections.Generic.List<HudComponentConfig>
                {
                    new HudComponentConfig("status") { Enabled = true, Opacity = 1f },
                    new HudComponentConfig("fps") { Enabled = false, Opacity = 1f },
                    new HudComponentConfig("prompt") { Enabled = true, Opacity = 1f },
                    new HudComponentConfig("crosshair") { Enabled = true, Opacity = 1f },
                    // 2026-10-14 补齐 ammo：旧实现只重建 4 项，重置后弹药配置丢失，
                    // FindHud("ammo") 恒为 null -> 第 5 个开关按钮点了完全没反应
                    new HudComponentConfig("ammo") { Enabled = true, Opacity = 1f }
                };
            }
            RefreshHudToggles();
            SyncSpawnHintToggle();
            if (_hudOpacitySlider != null) _hudOpacitySlider.value = 1f;
            UpdateHudOpacityLabel(1f);
            ApplySettings();
        }

        /// <summary>切换"生成方向预告"开关（HUD 页即时生效口径：写 _current → 刷按钮 → ApplySettings）</summary>
        private void ToggleSpawnHint()
        {
            if (_current == null) return;
            _current.ShowSpawnHint = !_current.ShowSpawnHint;
            SyncSpawnHintToggle();
            ApplySettings();
        }

        /// <summary>同步"生成方向预告"开关按钮文案与高亮（BuildUI/BindSettings/重置后调用）。
        /// _current 未就绪时保留默认文案（同 HUD 组件开关先写": 开"再由刷新纠正的口径）。</summary>
        private void SyncSpawnHintToggle()
        {
            if (_spawnHintButton == null) return;
            SetToggleLabel(_spawnHintButton, "生成方向预告", _current == null || _current.ShowSpawnHint);
        }

        /// <summary>透明度数值标签（百分比，与"画面与操作"页平滑强度等标签同风格）</summary>
        private void UpdateHudOpacityLabel(float v)
        {
            if (_hudOpacityLabel != null) _hudOpacityLabel.text = $"{Mathf.RoundToInt(v * 100)}%";
        }
    }
}
