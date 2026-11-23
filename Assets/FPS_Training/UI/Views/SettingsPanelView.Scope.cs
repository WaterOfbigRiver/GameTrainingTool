using FPS_Training.Core;
using FPS_Training.Data.Models;
using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「倍镜（背包镜头）」子面板（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // ================= 倍镜（背包镜头） =================

        // 2026-10-15：子面板改为"草稿"语义——打开时快照已应用的 ScopeConfig，控件改动只写草稿，
        // 「应用」提交、「返回」还原快照。暗角/镜头开关不再绕过「应用」即时提交。
        private ScopeConfig _scopeSnap;

        private void BuildScopePanel()
        {
            _scopePanel = CreatePanel("ScopePanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            var p = _scopePanel;

            CreateText("ScTitle", "倍镜（背包镜头）", 36, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(520, 50), new Vector2(0, 300));
            CreateText("ScTip", "右键在 关闭 → 各倍镜 间循环切换；下方可启用/停用镜头、调整瞄准灵敏度倍率", 16,
                UITheme.TextSecondary, TextAnchor.MiddleCenter, p, new Vector2(740, 28), new Vector2(0, 250));

            const float lx = -240, sx = 40, vx = 300;

            // 2026-10-15：预设扩为 8 档，单行放不下，改两行 × 4 列（行距 45，按钮高 40）。
            // 标签垂直居中于两行按钮之间（(180+135)/2 ≈ 157）。
            float y = 180;
            const int perRow = 4;
            CreateText("ScLblLens", "可用镜头", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, 157));
            for (int i = 0; i < _scopePresetMags.Length; i++)
            {
                var idx = i;
                int row = idx / perRow, col = idx % perRow;
                var b = CreateButton("ScToggle_" + i, "", 18, p, new Vector2(120, 40),
                    new Vector2(sx + 150 * col, y - 45 * row), () => ToggleScope(_scopePresetMags[idx]));
                _scopeToggleButtons.Add(b);
            }

            y = 70;
            CreateText("ScLblSens", "瞄准灵敏度倍率", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _scopeSensLabel = CreateText("ScValSens", "100%", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _scopeSensSlider = CreateSlider("ScSens", p, new Vector2(300, 30), new Vector2(sx, y),
                0.1f, 1f, 1f, v =>
                {
                    if (_current == null || _current.Scopes == null) return;
                    _current.Scopes.AimSensitivityScale = v;
                    if (_scopeSensLabel != null) _scopeSensLabel.text = $"{Mathf.RoundToInt(v * 100)}%";
                });

            y -= 90;
            _scopeVignetteButton = CreateButton("ScVignette", Localization.Tr("暗角") + Localization.Tr(": 开"), 20, p, new Vector2(200, 40),
                new Vector2(sx, y), () =>
                {
                    if (_current == null || _current.Scopes == null) return;
                    _current.Scopes.Vignette = !_current.Scopes.Vignette;
                    SetToggleLabel(_scopeVignetteButton, "暗角", _current.Scopes.Vignette);
                });

            // 2026-10-15：底部三按钮 重置 | 应用 | 返回（草稿语义，同弹药面板）
            CreateButton("ScReset", "重置", 22, p, new Vector2(170, 50),
                new Vector2(-250, -180), ResetScopeDefaults);
            CreateButton("ScApply", "应用", 22, p, new Vector2(170, 50),
                new Vector2(0, -180), () => { ApplySettings(); CloseScopePanel(); });
            CreateButton("ScBack", "返回", 22, p, new Vector2(170, 50),
                new Vector2(250, -180), () => { RevertScopeDraft(); CloseScopePanel(); });

            _scopePanel.gameObject.SetActive(false);
        }

        private void OpenScopePanel()
        {
            if (_scopePanel == null) return;
            if (_current?.Scopes != null) _scopeSnap = CloneScopeConfig(_current.Scopes);
            SyncScopePanel();
            _scopePanel.gameObject.SetActive(true);
        }

        private void CloseScopePanel()
        {
            if (_scopePanel != null) _scopePanel.gameObject.SetActive(false);
        }

        private static ScopeConfig CloneScopeConfig(ScopeConfig s)
        {
            var c = new ScopeConfig { AimSensitivityScale = s.AimSensitivityScale, Vignette = s.Vignette };
            c.Magnifications = s.Magnifications != null
                ? new System.Collections.Generic.List<float>(s.Magnifications)
                : new System.Collections.Generic.List<float> { 1f, 3f, 6f };
            return c;
        }

        /// <summary>「返回」= 放弃草稿：把打开面板时快照的已应用值还原回 _current.Scopes 并重刷控件</summary>
        private void RevertScopeDraft()
        {
            if (_current?.Scopes == null || _scopeSnap == null) return;
            _current.Scopes.Magnifications = new System.Collections.Generic.List<float>(_scopeSnap.Magnifications);
            _current.Scopes.AimSensitivityScale = _scopeSnap.AimSensitivityScale;
            _current.Scopes.Vignette = _scopeSnap.Vignette;
            SyncScopePanel();
        }

        private void SyncScopePanel()
        {
            if (_current == null) return;
            RefreshScopeToggles();
            if (_current.Scopes != null)
            {
                if (_scopeSensSlider != null) _scopeSensSlider.value = Mathf.Clamp(_current.Scopes.AimSensitivityScale, 0.1f, 1f);
                if (_scopeSensLabel != null) _scopeSensLabel.text = $"{Mathf.RoundToInt(_current.Scopes.AimSensitivityScale * 100)}%";
                if (_scopeVignetteButton != null) SetToggleLabel(_scopeVignetteButton, "暗角", _current.Scopes.Vignette);
            }
        }

        private void RefreshScopeToggles()
        {
            // 防御：列表与预设一一对应；异常残留（销毁对象/长度不符）直接跳过该条而非抛异常
            for (int i = 0; i < _scopeToggleButtons.Count && i < _scopePresetMags.Length; i++)
            {
                if (_scopeToggleButtons[i] == null) continue;
                float mag = _scopePresetMags[i];
                bool on = ScopeEnabled(mag);
                SetButtonText(_scopeToggleButtons[i], $"{mag:F0}x");
                // 2026-10-15：选中态改用 Accent 亮蓝（与激活 Tab 同色，ApplyToggleVisual 同步处理
                // hover/pressed 过渡色）——旧 ButtonHighlight 与 ButtonBg 几乎同灰度，玩家看不出选中。
                ApplyToggleVisual(_scopeToggleButtons[i], on, UITheme.Accent, UITheme.ButtonBg);
            }
        }

        private bool ScopeEnabled(float mag) =>
            _current != null && _current.Scopes != null && _current.Scopes.Magnifications.Contains(mag);

        /// <summary>重置本面板为出厂默认（2026-10-15）：镜头列表/精准灵敏度/暗角整体换 new ScopeConfig()
        /// （字段初始化即默认 [1f, 3f, 6f]），草稿语义——只刷新控件不落盘，点「应用」才提交。</summary>
        private void ResetScopeDefaults()
        {
            if (_current == null) return;
            _current.Scopes = new ScopeConfig();
            SyncScopePanel();
            ShowStatus(Localization.Tr("已重置（点应用生效）"));
        }

        private void ToggleScope(float mag)
        {
            if (_current == null || _current.Scopes == null) return;
            var list = _current.Scopes.Magnifications;
            if (list.Contains(mag)) list.Remove(mag);
            else
            {
                list.Add(mag);
                // 2026-10-15：最多同时启用 3 个镜头（右键循环 3 步回腰射的节奏依赖 ≤3 的列表）；
                // 选第 4 个时挤掉"最小倍率"（列表恒升序，RemoveAt(0) 即最小值）。
                // 注：默认 [1,3,6] 已占满 3 席，选新镜头会先挤掉 1x——与"第一个取消掉"的需求一致
                // （1x 只是腰射位，ScopeController 会保证循环里始终有"不放大"的起点）。
                if (list.Count > 3) list.RemoveAt(0);
            }
            // 2026-10-15：恢复升序 —— 列表语义是"右键循环顺序"（从小到大切换），
            // 面板里按点击顺序 Add 会留下乱序（如 [6,1,3]），这里写回前先排好；
            // 1f 作为循环第 0 项（腰射）本就是最小值，升序后仍在首位。
            list.Sort();
            // 兜底改为默认 [1f, 3f, 6f]（3 元素），与 GameSettings 默认/旧默认迁移一致。
            if (list.Count == 0) list.AddRange(new[] { 1f, 3f, 6f });
            RefreshScopeToggles();
            // 2026-10-15：草稿语义——此处不再即时 ApplySettings，由「应用」统一提交
        }
    }
}
