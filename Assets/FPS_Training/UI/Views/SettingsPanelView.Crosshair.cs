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
    /// <summary>SettingsPanelView 的「准星定制」子面板（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // ================= 准星定制 =================

        /// <summary>
        /// 构建准星子面板：中心点（开关/大小）+ 四条内臂（长/粗/间隙）+ 描边（开关/厚度）+ 主色/描边色。
        /// 作为设置页内的覆盖层，默认隐藏，由"准星设置"按钮打开。
        /// </summary>
        private void BuildCrosshairPanel()
        {
            _crosshairPanel = CreatePanel("CrosshairPanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            var p = _crosshairPanel;

            // 色板色块为累积 Add 列表，重建前清空（同 _setGameButtons 等，防 Rebuild 残留已销毁引用）
            _chColorSwatches.Clear();
            _chOutlineSwatches.Clear();
            _tgColorSwatches.Clear();

            CreateText("ChTitle", "准星设置", 36, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(420, 50), new Vector2(0, 330));

            const float lx = -270, sx = 40, vx = 235, dy = 62;
            float y = 250;

            // 中心点开关
            CreateText("ChLblDot", "中心点", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chDotButton = CreateButton("ChBtnDot", Localization.Tr("中心点") + Localization.Tr(": 开"), 20, p, new Vector2(150, 38),
                new Vector2(sx, y), () =>
                {
                    var c = _current?.Crosshair; if (c == null) return;
                    c.ShowDot = !c.ShowDot;
                    ApplyCrosshair();
                    SetButtonText(_chDotButton, Localization.Tr("中心点") + (c.ShowDot ? Localization.Tr(": 开") : Localization.Tr(": 关")));
                });

            // 中心点大小
            y -= dy;
            CreateText("ChLblDotSize", "中心点大小", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chDotSizeLabel = CreateText("ChValDotSize", "2.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(vx, y));
            _chDotSizeSlider = CreateSlider("ChDotSize", p, new Vector2(240, 28), new Vector2(sx, y),
                0f, 12f, 2f, v => { var c = _current?.Crosshair; if (c == null) return; c.DotSize = v; ApplyCrosshair(); });

            // 臂长
            y -= dy;
            CreateText("ChLblLen", "内臂长度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chLenLabel = CreateText("ChValLen", "8.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(vx, y));
            _chLenSlider = CreateSlider("ChLen", p, new Vector2(240, 28), new Vector2(sx, y),
                0f, 30f, 8f, v => { var c = _current?.Crosshair; if (c == null) return; c.ArmLength = v; ApplyCrosshair(); });

            // 臂粗
            y -= dy;
            CreateText("ChLblTh", "内臂粗细", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chThLabel = CreateText("ChValTh", "2.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(vx, y));
            _chThSlider = CreateSlider("ChTh", p, new Vector2(240, 28), new Vector2(sx, y),
                0.5f, 10f, 2f, v => { var c = _current?.Crosshair; if (c == null) return; c.ArmThickness = v; ApplyCrosshair(); });

            // 间隙（开火扩散的基准）
            y -= dy;
            CreateText("ChLblGap", "中心间隙", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chGapLabel = CreateText("ChValGap", "4.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(vx, y));
            _chGapSlider = CreateSlider("ChGap", p, new Vector2(240, 28), new Vector2(sx, y),
                0f, 30f, 4f, v => { var c = _current?.Crosshair; if (c == null) return; c.ArmGap = v; ApplyCrosshair(); });

            // 描边开关
            y -= dy;
            CreateText("ChLblOutline", "描边", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chOutlineButton = CreateButton("ChBtnOutline", Localization.Tr("描边") + Localization.Tr(": 开"), 20, p, new Vector2(150, 38),
                new Vector2(sx, y), () =>
                {
                    var c = _current?.Crosshair; if (c == null) return;
                    c.ShowOutline = !c.ShowOutline;
                    ApplyCrosshair();
                    SetButtonText(_chOutlineButton, Localization.Tr("描边") + (c.ShowOutline ? Localization.Tr(": 开") : Localization.Tr(": 关")));
                });

            // 描边厚度
            y -= dy;
            CreateText("ChLblOutlineSize", "描边厚度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            _chOutlineSizeLabel = CreateText("ChValOutlineSize", "1.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(vx, y));
            _chOutlineSizeSlider = CreateSlider("ChOutlineSize", p, new Vector2(240, 28), new Vector2(sx, y),
                0f, 4f, 1f, v => { var c = _current?.Crosshair; if (c == null) return; c.OutlineSize = v; ApplyCrosshair(); });

            // 颜色（色板直选，2026-10-15 取代"点击循环"盲盒式按钮：全部预设色平铺展示，
            // 当前色描边高亮，点击即选，不用反复点按钮碰运气）
            y -= dy;
            CreateText("ChLblColor", "主色", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            BuildColorSwatchRow(p, "ChSwColor", CrosshairColors, 62f, y, _chColorSwatches, PickCrosshairColor);

            y -= dy;
            CreateText("ChLblOutlineColor", "描边色", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(lx, y));
            BuildColorSwatchRow(p, "ChSwOutline", OutlineColors, 62f, y, _chOutlineSwatches, PickOutlineColor);

            // ===== 靶体外观（右列：颜色 / 尺寸倍率）=====
            const float tx = 470;
            CreateText("TgTitle", "靶体", 26, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(300, 40), new Vector2(tx, 250));
            CreateText("TgLblColor", "靶色", 20, UITheme.TextPrimary, TextAnchor.MiddleCenter,
                p, new Vector2(120, 28), new Vector2(tx, 222));
            BuildColorSwatchRow(p, "TgSwColor", TargetColors, 330f, 184f, _tgColorSwatches, PickTargetColor);

            CreateText("TgLblSize", "尺寸倍率", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(150, 34), new Vector2(tx - 200, 130));
            _tgSizeLabel = CreateText("TgValSize", "1.0", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(110, 30), new Vector2(tx + 140, 130));
            _tgSizeSlider = CreateSlider("TgSize", p, new Vector2(240, 28), new Vector2(tx - 40, 130),
                0.5f, 2f, 1f, v =>
                {
                    if (_current == null) return;
                    _current.TargetSizeScale = v;
                    if (_tgSizeLabel != null) _tgSizeLabel.text = v.ToString("F1");
                    ApplySettings();
                });
            CreateText("TgTip", "靶体改动对下一局生成的靶生效", 16, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, p, new Vector2(320, 30), new Vector2(tx, 70));

            CreateText("ChTip", "提示：准星改动即时生效，可在训练中查看实际效果（开火时准星会向外张开）", 16,
                UITheme.TextSecondary, TextAnchor.MiddleCenter, p, new Vector2(760, 32), new Vector2(0, y - dy));

            CreateButton("ChBtnReset", "恢复默认", 22, p, new Vector2(180, 44),
                new Vector2(-110, y - dy * 2), ResetCrosshair);
            CreateButton("ChBtnBack", "返回", 22, p, new Vector2(180, 44),
                new Vector2(110, y - dy * 2), () => { if (_crosshairPanel != null) _crosshairPanel.gameObject.SetActive(false); });

            // 默认隐藏
            _crosshairPanel.gameObject.SetActive(false);
        }

        private void OpenCrosshairPanel()
        {
            if (_crosshairPanel == null) return;
            SyncCrosshairControls();
            _crosshairPanel.gameObject.SetActive(true);
        }

        // ================= 色板（颜色直选） =================

        /// <summary>
        /// 建一排色板色块（2026-10-15）：预设颜色全部平铺展示，点击色块直接选用，
        /// 取代旧的"点击按钮循环换色"盲盒交互。选中态由 RefreshSwatchHighlights 点亮描边。
        /// </summary>
        /// <param name="firstCenterX">首个色块中心 x（后续按步距右移）</param>
        private static void BuildColorSwatchRow(RectTransform parent, string prefix, string[] palette,
            float firstCenterX, float y, System.Collections.Generic.List<Button> swatches, System.Action<string> onPick)
        {
            const float w = 44f, h = 36f, step = 56f;
            for (int i = 0; i < palette.Length; i++)
            {
                string hex = palette[i];
                var go = new GameObject($"{prefix}{i}", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(w, h);
                rt.anchoredPosition = new Vector2(firstCenterX + i * step, y);

                var img = go.AddComponent<Image>();
                img.color = CrosshairConfig.ParseHex(hex, "#FFFFFF");

                var btn = go.AddComponent<Button>();
                var colors = btn.colors;
                colors.normalColor = Color.white;    // tint=白：色块显示本色
                colors.selectedColor = Color.white;
                colors.highlightedColor = new Color(0.82f, 0.82f, 0.82f);   // 悬停压暗提示可点
                colors.pressedColor = new Color(0.65f, 0.65f, 0.65f);
                colors.disabledColor = Color.white;
                colors.fadeDuration = 0.05f;
                btn.colors = colors;

                var outline = go.AddComponent<Outline>();
                outline.effectDistance = new Vector2(4f, -4f);
                outline.useGraphicAlpha = false;
                outline.enabled = false;

                // 选中勾（默认隐藏）：色块上的描边在深色面板上不够醒目，中央 ✓ 是无歧义的选中语义
                var checkGo = new GameObject("Check", typeof(RectTransform));
                checkGo.transform.SetParent(rt, false);
                var checkRt = checkGo.GetComponent<RectTransform>();
                checkRt.anchorMin = Vector2.zero;
                checkRt.anchorMax = Vector2.one;
                checkRt.offsetMin = Vector2.zero;
                checkRt.offsetMax = Vector2.zero;
                var check = checkGo.AddComponent<Text>();
                check.text = "✓";
                check.fontSize = 26;
                check.alignment = TextAnchor.MiddleCenter;
                check.font = UITheme.Font;
                check.raycastTarget = false;
                check.enabled = false;

                // 【开发期埋点】色板按钮不走 ViewBase.CreateButton（无 Text 子节点），手动包一层点击日志
                var pick = UiClickLog.Wrap("SettingsPanelView", $"{prefix}{i}", $"色板 {hex}",
                    () => onPick?.Invoke(hex));
                btn.onClick.AddListener(() => pick());
                swatches.Add(btn);
            }
        }

        /// <summary>刷新一排色块的选中态：选中 = 白描边 + 中央反色 ✓ + 明显放大。</summary>
        private static void RefreshSwatchHighlights(System.Collections.Generic.List<Button> swatches, string[] palette, string currentHex)
        {
            int n = Mathf.Min(swatches.Count, palette.Length);
            for (int i = 0; i < n; i++)
            {
                var btn = swatches[i];
                if (btn == null) continue;
                Color c = CrosshairConfig.ParseHex(palette[i], "#FFFFFF");
                bool sel = string.Equals(palette[i], currentHex, StringComparison.OrdinalIgnoreCase);
                var img = btn.GetComponent<Image>();
                if (img != null) img.color = c;
                var outline = btn.GetComponent<Outline>();
                float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                if (outline != null)
                {
                    // 描边统一白色：面板底色近黑，黑描边对暗色块完全隐身（用户实测看不出选中项），
                    // 白描边在深色背景上对任何色块都可见
                    outline.effectColor = new Color(1f, 1f, 1f, 0.95f);
                    outline.enabled = sel;
                }
                var check = btn.GetComponentInChildren<Text>();
                if (check != null)
                {
                    check.enabled = sel;
                    check.color = lum > 0.5f ? new Color(0f, 0f, 0f, 0.9f) : new Color(1f, 1f, 1f, 0.9f);
                }
                btn.transform.localScale = sel ? new Vector3(1.22f, 1.22f, 1f) : Vector3.one;
            }
        }

        private void PickCrosshairColor(string hex)
        {
            var c = _current != null ? _current.Crosshair : null;
            if (c == null) return;
            c.ColorHex = hex;
            ApplyCrosshair();   // → RefreshCrosshairLabels 刷新色板高亮
        }

        private void PickOutlineColor(string hex)
        {
            var c = _current != null ? _current.Crosshair : null;
            if (c == null) return;
            c.OutlineColorHex = hex;
            ApplyCrosshair();
        }

        private void PickTargetColor(string hex)
        {
            if (_current == null) return;
            _current.TargetColorHex = hex;
            RefreshCrosshairLabels();
            ApplySettings();
        }

        private void SyncCrosshairControls()
        {
            var c = _current != null ? _current.Crosshair : null;
            if (c == null) return;
            if (_chDotSizeSlider != null) _chDotSizeSlider.SetValueWithoutNotify(c.DotSize);
            if (_chLenSlider != null) _chLenSlider.SetValueWithoutNotify(c.ArmLength);
            if (_chThSlider != null) _chThSlider.SetValueWithoutNotify(c.ArmThickness);
            if (_chGapSlider != null) _chGapSlider.SetValueWithoutNotify(c.ArmGap);
            if (_chOutlineSizeSlider != null) _chOutlineSizeSlider.SetValueWithoutNotify(c.OutlineSize);
            if (_tgSizeSlider != null) _tgSizeSlider.SetValueWithoutNotify(Mathf.Clamp(_current.TargetSizeScale, 0.5f, 2f));
            RefreshCrosshairLabels();
        }

        /// <summary>应用准星配置到服务并保存（改动即时生效）</summary>
        private void ApplyCrosshair()
        {
            var cfg = _current != null ? _current.Crosshair : null;
            if (cfg == null) return;
            _crosshairSvc?.ApplyConfig(cfg);
            RefreshCrosshairLabels();
            ApplySettings();
        }

        /// <summary>刷新准星分区的可读文案与开关态（不重设滑块值）</summary>
        private void RefreshCrosshairLabels()
        {
            var c = _current != null ? _current.Crosshair : null;
            if (c == null) return;
            if (_chDotSizeLabel != null) _chDotSizeLabel.text = c.DotSize.ToString("F1");
            if (_chLenLabel != null) _chLenLabel.text = c.ArmLength.ToString("F1");
            if (_chThLabel != null) _chThLabel.text = c.ArmThickness.ToString("F1");
            if (_chGapLabel != null) _chGapLabel.text = c.ArmGap.ToString("F1");
            if (_chOutlineSizeLabel != null) _chOutlineSizeLabel.text = c.OutlineSize.ToString("F1");
            SetToggleLabel(_chDotButton, "中心点", c.ShowDot);
            SetToggleLabel(_chOutlineButton, "描边", c.ShowOutline);
            // 靶体外观
            if (_tgSizeLabel != null) _tgSizeLabel.text = _current.TargetSizeScale.ToString("F1");
            // 色板选中态：当前色描边高亮（2026-10-15 色板直选取代循环按钮）
            RefreshSwatchHighlights(_chColorSwatches, CrosshairColors, c.ColorHex);
            RefreshSwatchHighlights(_chOutlineSwatches, OutlineColors, c.OutlineColorHex);
            RefreshSwatchHighlights(_tgColorSwatches, TargetColors, _current.TargetColorHex);
        }

        private static void SetToggleLabel(Button btn, string nm, bool on)
        {
            if (btn == null) return;
            SetButtonText(btn, Localization.Tr(nm) + (on ? Localization.Tr(": 开") : Localization.Tr(": 关")));
            var img = btn.GetComponent<Image>();
            if (img != null) img.color = on ? UITheme.ButtonHighlight : UITheme.ButtonBg;
        }

        private static void SetButtonText(Button btn, string text)
        {
            if (btn == null) return;
            var t = btn.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        private void ResetCrosshair()
        {
            if (_current == null) return;
            _current.Crosshair = new CrosshairConfig();
            SyncCrosshairControls();
            ApplyCrosshair();
        }

        public void BindCrosshair(ICrosshair crosshair)
        {
            _crosshairSvc = crosshair;
            if (_crosshairSvc != null) ApplyCrosshair();
        }



    }
}
