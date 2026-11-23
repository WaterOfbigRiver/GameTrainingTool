using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// TrainingHUDView 的「暂停菜单」部分（T7 从 god 文件拆出的 partial，行为不变）：
    /// 右上角"Esc 暂停"提示（非交互）+ 暂停遮罩面板
    /// （继续训练 / 重新开始 / 结束并出结果 / 退出到主菜单 + 灵敏度快捷调节）。
    ///
    /// 2026-10-18：原右上角「暂停」「退出」按钮移除——对局中鼠标被锁定用于控制视野，
    /// 按钮点不到形同虚设；ESC 本就是暂停开关（OnPausePressed → OnEscape），暂停菜单
    /// （鼠标已解锁）内有"继续训练/退出到主菜单"等完整按钮，顶栏只留一条快捷键提示。
    /// 面板构建顺序与拆分前一致（提示先入 topBar、面板后入 Root），保证面板盖在顶栏之上。
    /// </summary>
    public partial class TrainingHUDView
    {
        private RectTransform _pausePanel;
        private Text _pauseHint;   // 右上角快捷键提示（训练中 "Esc 暂停" / 暂停中 "Esc 继续"）
        // 暂停内快捷调节（灵敏度）：训练中途即可微调，无需回主菜单
        private Slider _pauseSensSlider;
        private Text _pauseSensLabel;
        private bool _paused;

        /// <summary>右上角 Esc 提示（进 topBar）+ 暂停菜单面板（进 Root）。topBar 由 BuildUI 传入。</summary>
        private void BuildPauseMenu(RectTransform topBar)
        {
            // 快捷键提示（替代原暂停/退出按钮，占同一顶栏槽位，非交互不挡准星）
            _pauseHint = CreateText("PauseHint", $"Esc {Localization.Tr("暂停")}", 18, UITheme.TextSecondary,
                TextAnchor.MiddleRight, topBar, new Vector2(220, 40), Vector2.zero);
            SetAnchorTopRight(_pauseHint.rectTransform, -20, 0);

            // ===== 暂停菜单（默认隐藏） =====
            _pausePanel = CreatePanel("PausePanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0.6f));
            var pauseBox = CreatePanel("PauseBox", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(400, 440), new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            pauseBox.SetParent(_pausePanel, false);
            pauseBox.anchoredPosition = Vector2.zero;

            CreateText("PauseTitle", "已暂停", 36, UITheme.Accent,
                TextAnchor.MiddleCenter, pauseBox, new Vector2(300, 50), new Vector2(0, 165));

            CreateButton("BtnResume", "继续训练", 22, pauseBox, new Vector2(240, 52),
                new Vector2(0, 110), () => OnResumeRequested?.Invoke());
            CreateButton("BtnRestart", "重新开始", 22, pauseBox, new Vector2(240, 52),
                new Vector2(0, 52), () => OnRestartRequested?.Invoke());
            // C9 主动结束：与"退出到主菜单"（抑制结算直接退出）区分——结束本局并弹出结算面板看成绩
            CreateButton("BtnFinish", "结束并出结果", 22, pauseBox, new Vector2(240, 52),
                new Vector2(0, -6), () => OnFinishRequested?.Invoke());
            CreateButton("BtnPauseQuit", "退出到主菜单", 22, pauseBox, new Vector2(240, 52),
                new Vector2(0, -64), () => OnQuitRequested?.Invoke());

            // 暂停内快捷调节：灵敏度（训练中途即可微调，无需回主菜单进设置页）
            // 2026-10-12：新增"结束并出结果"按钮后整体下移 40px，保持与按钮行、提示行不重叠。
            CreateText("PauseLblSens", "灵敏度", 18, UITheme.TextPrimary, TextAnchor.MiddleRight,
                pauseBox, new Vector2(100, 30), new Vector2(-140, -135));
            _pauseSensLabel = CreateText("PauseValSens", "1.00x", 16, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                pauseBox, new Vector2(80, 28), new Vector2(150, -135));
            _pauseSensSlider = CreateSlider("PauseSens", pauseBox, new Vector2(210, 26),
                new Vector2(20, -135), 0.1f, 5f, 1f, v =>
                {
                    if (_pauseSensLabel != null) _pauseSensLabel.text = $"{v:F2}x";
                    OnQuickSensitivityChanged?.Invoke(v);
                });
            CreateText("PauseTip", "暂停中可直接微调灵敏度，即时生效并保存", 14, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, pauseBox, new Vector2(360, 26), new Vector2(0, -185));

            _pausePanel.gameObject.SetActive(false);
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (_pausePanel != null) _pausePanel.gameObject.SetActive(paused);
            // 提示两态跟随：训练中 "Esc 暂停"，暂停中 "Esc 继续"（ESC 为切换键）
            if (_pauseHint != null) _pauseHint.text = $"Esc {Localization.Tr(paused ? "继续" : "暂停")}";
        }

        public void BindQuickSensitivity(float sensitivity)
        {
            var v = Mathf.Clamp(sensitivity, 0.1f, 5f);
            if (_pauseSensSlider != null) _pauseSensSlider.SetValueWithoutNotify(v);
            if (_pauseSensLabel != null) _pauseSensLabel.text = $"{v:F2}x";
        }
    }
}
