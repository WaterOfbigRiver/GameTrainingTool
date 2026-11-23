using FPS_Training.Core;
using FPS_Training.Data.Models;
using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「后坐力与抖动」子面板：开火后坐强度 + 呼吸抖动/散布倍率。</summary>
    public partial class SettingsPanelView
    {
        // ================= 后坐力与抖动 =================

        // 2026-10-15：与训练/倍镜/弹药面板同一套"草稿"语义——打开时快照已应用值，
        // 控件改动只写 _current（草稿），「应用」提交、「返回」还原快照并关闭。
        private RectTransform _recoilPanel;
        private Slider _recoilStrengthSlider;
        private Text _recoilStrengthLabel;
        private Slider _recoilJitterSlider;
        private Text _recoilJitterLabel;
        private float _recoilSnapStrength, _recoilSnapJitter;

        private void BuildRecoilPanel()
        {
            _recoilPanel = CreatePanel("RecoilPanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            var p = _recoilPanel;

            CreateText("RcTitle", "后坐力与抖动", 36, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(520, 50), new Vector2(0, 300));
            CreateText("RcTip", "后坐强度：开火后坐倍率（0=无后坐）；抖动值：呼吸抖动与弹道散布倍率（0=无抖动）", 16,
                UITheme.TextSecondary, TextAnchor.MiddleCenter, p, new Vector2(780, 56), new Vector2(0, 248));

            const float lx = -230, sx = 60, vx = 300;
            float y = 150;

            CreateText("RcLblStrength", "后坐强度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _recoilStrengthLabel = CreateText("RcValStrength", "1.0x", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _recoilStrengthSlider = CreateSlider("RcStrength", p, new Vector2(300, 30), new Vector2(sx, y), 0f, 2f, 1f, v =>
            {
                if (_current == null) return;
                _current.RecoilStrength = v;
                if (_recoilStrengthLabel != null) _recoilStrengthLabel.text = $"{v:F1}x";
            });

            y -= 90;
            CreateText("RcLblJitter", "抖动值", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _recoilJitterLabel = CreateText("RcValJitter", "1.0x", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _recoilJitterSlider = CreateSlider("RcJitter", p, new Vector2(300, 30), new Vector2(sx, y), 0f, 3f, 1f, v =>
            {
                if (_current == null) return;
                _current.RecoilJitterScale = v;
                if (_recoilJitterLabel != null) _recoilJitterLabel.text = $"{v:F1}x";
            });

            CreateButton("RcApply", "应用", 22, p, new Vector2(180, 50),
                new Vector2(-110, -180), () => { ApplySettings(); CloseRecoilPanel(); });
            CreateButton("RcBack", "返回", 22, p, new Vector2(180, 50),
                new Vector2(110, -180), () => { RevertRecoilDraft(); CloseRecoilPanel(); });

            _recoilPanel.gameObject.SetActive(false);
        }

        private void OpenRecoilPanel()
        {
            if (_recoilPanel == null) return;
            if (_current != null)
            {
                _recoilSnapStrength = _current.RecoilStrength;
                _recoilSnapJitter = _current.RecoilJitterScale;
            }
            SyncRecoilPanel();
            _recoilPanel.gameObject.SetActive(true);
        }

        private void CloseRecoilPanel()
        {
            if (_recoilPanel != null) _recoilPanel.gameObject.SetActive(false);
        }

        private void SyncRecoilPanel()
        {
            if (_current == null) return;
            if (_recoilStrengthSlider != null) _recoilStrengthSlider.value = Mathf.Clamp(_current.RecoilStrength, 0f, 2f);
            if (_recoilStrengthLabel != null) _recoilStrengthLabel.text = $"{_current.RecoilStrength:F1}x";
            if (_recoilJitterSlider != null) _recoilJitterSlider.value = Mathf.Clamp(_current.RecoilJitterScale, 0f, 3f);
            if (_recoilJitterLabel != null) _recoilJitterLabel.text = $"{_current.RecoilJitterScale:F1}x";
        }

        /// <summary>「返回」= 放弃草稿：把打开面板时快照的已应用值还原回 _current 并重刷控件</summary>
        private void RevertRecoilDraft()
        {
            if (_current == null) return;
            _current.RecoilStrength = _recoilSnapStrength;
            _current.RecoilJitterScale = _recoilSnapJitter;
            SyncRecoilPanel();
        }
    }
}
