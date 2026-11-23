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
    /// <summary>SettingsPanelView 的「画面与操作」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // 分辨率预设（点击循环切换）
        private static readonly int[,] ResPresets =
        {
            { 1280, 720 }, { 1600, 900 }, { 1920, 1080 }, { 2560, 1440 }
        };
        private RectTransform _resDropdown;    // 分辨率下拉列表容器（点按钮展开，2026-10-15 取代循环切换）
        private GameObject _resBlocker;        // 全屏透明遮罩：点空白关闭下拉
        private readonly System.Collections.Generic.List<Button> _resOptionButtons =
            new System.Collections.Generic.List<Button>();   // 下拉选项按钮（高亮当前分辨率）

        // BuildResDropdown 锚定用的页0行坐标常量（与 BuildUI 中 sliderX/startY/rowH 保持一致）
        private const float sliderXConst = 80f, startYConst = 180f, rowHConst = 70f;

        /// <summary>
        /// 应用灵敏度预设：由"目标 cm/360"与当前 DPI 反推 cs2 等效灵敏度。
        /// cs2 换算：cm/360 = 360 × 2.54 / (sens × 0.022 × DPI)
        /// ⇒ sens = 914.4 / (cm × 0.022 × DPI)
        /// X/Y 同步设为同一值（真实 FPS 常后续在设置中单独调低纵向）。
        /// </summary>
        private void ApplySensPreset(int idx)
        {
            if (_current == null) return;
            var dpi = Mathf.Max(100, _current.DPI);
            var sens = Mathf.Clamp(914.4f / (SensPresetCm[idx] * 0.022f * dpi), 0.1f, 5f);
            _current.MouseSensitivity = sens;
            _current.MouseSensitivityY = sens;
            if (_sensitivitySlider != null) _sensitivitySlider.SetValueWithoutNotify(sens);
            if (_ySensitivitySlider != null) _ySensitivitySlider.SetValueWithoutNotify(sens);
            if (_sensitivityLabel != null) _sensitivityLabel.text = $"{sens:F2}x";
            if (_ySensitivityLabel != null) _ySensitivityLabel.text = $"{sens:F2}x";
            ApplySettings();
        }

        private void SyncResolutionIndex(GameSettings settings)
        {
            _resIdx = 2;
            for (int i = 0; i < ResPresets.GetLength(0); i++)
            {
                if (ResPresets[i, 0] == settings.ResolutionX && ResPresets[i, 1] == settings.ResolutionY)
                {
                    _resIdx = i;
                    break;
                }
            }
        }

        /// <summary>构建分辨率下拉列表（默认隐藏）：全屏遮罩 + 纵向排布的全部分辨率预设，当前项高亮。
        /// 与语言下拉同一套做法（遮罩 + 顶部锚点向下展开 + SetAsLastSibling）。</summary>
        private void BuildResDropdown(RectTransform parent)
        {
            // 透明遮罩：覆盖整页，点击任意空白处关闭下拉（置于下拉之下）
            _resBlocker = new GameObject("ResBlocker", typeof(RectTransform));
            _resBlocker.transform.SetParent(parent, false);
            var brt = _resBlocker.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var bImg = _resBlocker.AddComponent<Image>();
            bImg.color = new Color(0, 0, 0, 0);   // 全透明但可接收射线
            bImg.raycastTarget = true;
            var bBtn = _resBlocker.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            var resClose = UiClickLog.Wrap("SettingsPanelView", "ResBlocker", "点击空白关闭分辨率下拉", CloseResDropdown);
            bBtn.onClick.AddListener(() => resClose());

            // 下拉容器：紧贴分辨率按钮下方，纵向布局 + 内容自适应高度
            _resDropdown = new GameObject("ResDropdown", typeof(RectTransform)).GetComponent<RectTransform>();
            _resDropdown.SetParent(parent, false);
            _resDropdown.anchorMin = new Vector2(0.5f, 0.5f);
            _resDropdown.anchorMax = new Vector2(0.5f, 0.5f);
            _resDropdown.pivot = new Vector2(0.5f, 1f);                        // 顶部居中，向下展开
            _resDropdown.anchoredPosition = new Vector2(sliderXConst + 20, startYConst - rowHConst * 4 - 22);
            _resDropdown.sizeDelta = new Vector2(220, 0);
            var dImg = _resDropdown.gameObject.AddComponent<Image>();
            dImg.color = UITheme.PanelBg;
            dImg.raycastTarget = true;
            var vlg = _resDropdown.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = _resDropdown.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int i = 0; i < ResPresets.GetLength(0); i++)
            {
                var idx = i;
                var label = $"{ResPresets[i, 0]}x{ResPresets[i, 1]}";   // "1280x720" 数字无需翻译
                var btn = CreateButton("ResOpt_" + i, label, 16,
                    _resDropdown, new Vector2(200, 30), Vector2.zero, () => SelectResolution(idx));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 30;
                le.flexibleWidth = 1;
                _resOptionButtons.Add(btn);
            }
            RefreshResHighlight();

            _resDropdown.gameObject.SetActive(false);
            _resBlocker.gameObject.SetActive(false);
        }

        /// <summary>点击分辨率按钮：展开/收起下拉列表（展开前刷新高亮，_resIdx 可能已被 BindSettings 同步）</summary>
        private void ToggleResDropdown()
        {
            if (_resDropdown == null || _resBlocker == null) return;
            bool open = !_resDropdown.gameObject.activeSelf;
            RefreshResHighlight();
            _resDropdown.gameObject.SetActive(open);
            _resBlocker.gameObject.SetActive(open);
            if (open)
            {
                _resBlocker.transform.SetAsLastSibling();
                _resDropdown.transform.SetAsLastSibling();   // 下拉置于遮罩之上
            }
        }

        /// <summary>关闭分辨率下拉（点空白或选中后调用）</summary>
        private void CloseResDropdown()
        {
            if (_resDropdown != null) _resDropdown.gameObject.SetActive(false);
            if (_resBlocker != null) _resBlocker.gameObject.SetActive(false);
        }

        /// <summary>从下拉列表选中某分辨率：立即生效（触发保存 + Screen.SetResolution）并关闭下拉</summary>
        private void SelectResolution(int idx)
        {
            if (_current == null) return;
            _resIdx = idx;
            _current.ResolutionX = ResPresets[idx, 0];
            _current.ResolutionY = ResPresets[idx, 1];
            if (_resolutionLabel != null)
                _resolutionLabel.text = $"{_current.ResolutionX}x{_current.ResolutionY}";
            // 立即生效（与全屏按钮一致），触发保存 + Screen.SetResolution
            ApplySettings();
            CloseResDropdown();
        }

        /// <summary>按 _resIdx 高亮当前分辨率选项（构建后与每次展开时调用）</summary>
        private void RefreshResHighlight()
        {
            for (int i = 0; i < _resOptionButtons.Count; i++)
            {
                if (_resOptionButtons[i] == null) continue;   // Rebuild 兜底：残留已销毁引用跳过
                var img = _resOptionButtons[i].GetComponent<Image>();
                if (img != null) img.color = i == _resIdx ? UITheme.Accent : UITheme.ButtonBg;
            }
        }
    }
}
