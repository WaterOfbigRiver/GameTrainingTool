using FPS_Training.Core;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「训练设置」子面板（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // ================= 训练设置 =================

        // 2026-10-15：子面板改为"草稿"语义——打开时快照上次应用的值，控件改动只写 _current（草稿），
        // 「应用」提交、「返回」还原快照并关闭。未应用前运行时不应感知草稿值。
        private float _trainingSnapDur;

        /// <summary>
        /// 训练设置子面板：综合训练时长（默认 5 分钟，可在设置页自定义）。
        /// 设为覆盖层与准星/战斗面板同一套做法，避免主设置页继续往下溢出屏幕。
        /// </summary>
        private void BuildTrainingPanel()
        {
            _trainingPanel = CreatePanel("TrainingPanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            var p = _trainingPanel;

            CreateText("TrTitle", "训练设置", 36, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(520, 50), new Vector2(0, 300));
            CreateText("TrTip", "综合训练时长：综合战术场景下每局的对练时长，默认 5 分钟", 16,
                UITheme.TextSecondary, TextAnchor.MiddleCenter, p, new Vector2(700, 28), new Vector2(0, 250));

            const float lx = -230, sx = 60, vx = 300;
            float y = 150;

            CreateText("TrLblCompDur", "综合训练时长", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _compDurLabel = CreateText("TrValCompDur", "5分0秒", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(140, 30), new Vector2(vx, y));
            _compDurSlider = CreateSlider("TrCompDur", p, new Vector2(300, 30), new Vector2(sx, y), 30f, 1800f, 300f, v =>
            {
                if (_current == null) return;
                _current.ComprehensiveDurationSec = v;
                if (_compDurLabel != null) _compDurLabel.text = FormatDuration(v);
            });

            CreateButton("TrApply", "应用", 22, p, new Vector2(180, 50),
                new Vector2(-110, -120), () => { ApplySettings(); CloseTrainingPanel(); });
            CreateButton("TrBack", "返回", 22, p, new Vector2(180, 50),
                new Vector2(110, -120), () => { RevertTrainingDraft(); CloseTrainingPanel(); });

            _trainingPanel.gameObject.SetActive(false);
        }

        private void OpenTrainingPanel()
        {
            if (_trainingPanel == null) return;
            if (_current != null) _trainingSnapDur = _current.ComprehensiveDurationSec;
            SyncTrainingPanel();
            _trainingPanel.gameObject.SetActive(true);
        }

        private void CloseTrainingPanel()
        {
            if (_trainingPanel != null) _trainingPanel.gameObject.SetActive(false);
        }

        /// <summary>「返回」= 放弃草稿：把打开面板时快照的已应用值还原回 _current 并重刷控件</summary>
        private void RevertTrainingDraft()
        {
            if (_current == null) return;
            _current.ComprehensiveDurationSec = _trainingSnapDur;
            SyncTrainingPanel();
        }

        /// <summary>打开/重开设置页时把当前设置同步到训练面板控件</summary>
        private void SyncTrainingPanel()
        {
            if (_current == null) return;
            if (_compDurSlider != null) _compDurSlider.value = Mathf.Clamp(_current.ComprehensiveDurationSec, 30f, 1800f);
            if (_compDurLabel != null) _compDurLabel.text = FormatDuration(_current.ComprehensiveDurationSec);
        }
    }
}
