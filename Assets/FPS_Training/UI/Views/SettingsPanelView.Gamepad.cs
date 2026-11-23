using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 设置页「手柄」子面板（2026-10-21，方案 A v1，见《手柄输入接入方案设计文档_20261020.md》§6-5）。
    ///
    /// 可调：输入模式（自动 / 键盘鼠标 / 手柄）、手柄预设（Xbox / PlayStation）、
    /// 右摇杆反转 Y、手柄视角灵敏度、左右摇杆死区。
    /// 改动即写入 <c>_current</c> 草稿并 <c>ApplySettings()</c>
    /// （→ OnSettingsChanged → ApplyInputSettings 即时下发到 InputService，不必重开）。
    ///
    /// 文案与既有子面板（皮肤/准星等）同款用中文直写，本地化统一在 F5 i18n 收尾阶段处理。
    /// </summary>
    public partial class SettingsPanelView
    {
        private RectTransform _gamepadPanel;
        private Text _gamepadModeLabel;
        private Text _gamepadProfileLabel;
        private Text _gamepadInvertLabel;
        private Text _gamepadSensLabel;
        private Text _gamepadDeadzoneLabel;

        private void BuildGamepadPanel()
        {
            _gamepadPanel = CreatePanel("GamepadPanel", new Vector2(0.16f, 0.10f), new Vector2(0.84f, 0.90f),
                Vector2.zero, new Vector2(0.5f, 0.5f), UITheme.PanelBg);

            CreateText("GamepadTitle", "手柄", 24, UITheme.TextPrimary, TextAnchor.MiddleCenter,
                _gamepadPanel, new Vector2(420, 40), new Vector2(0, 210));

            float y = 155f;

            // 输入模式：自动 / 键盘鼠标 / 手柄（循环切换）
            CreateText("GamepadModeLbl", "输入模式", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _gamepadPanel, new Vector2(240, 30), new Vector2(-170, y));
            var modeBtn = CreateButton("GamepadModeBtn", "自动", 20, _gamepadPanel, new Vector2(200, 44),
                new Vector2(110, y), CycleGamepadMode);
            _gamepadModeLabel = modeBtn != null ? modeBtn.GetComponentInChildren<Text>() : null;
            y -= 56f;

            // 手柄预设：Xbox / PlayStation
            CreateText("GamepadProfileLbl", "手柄预设", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _gamepadPanel, new Vector2(240, 30), new Vector2(-170, y));
            var profBtn = CreateButton("GamepadProfileBtn", "Xbox", 20, _gamepadPanel, new Vector2(200, 44),
                new Vector2(110, y), CycleGamepadProfile);
            _gamepadProfileLabel = profBtn != null ? profBtn.GetComponentInChildren<Text>() : null;
            y -= 56f;

            // 右摇杆反转 Y
            CreateText("GamepadInvertLbl", "右摇杆反转 Y", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _gamepadPanel, new Vector2(240, 30), new Vector2(-170, y));
            var invBtn = CreateButton("GamepadInvertBtn", "反转", 20, _gamepadPanel, new Vector2(200, 44),
                new Vector2(110, y), ToggleGamepadInvertY);
            _gamepadInvertLabel = invBtn != null ? invBtn.GetComponentInChildren<Text>() : null;
            y -= 60f;

            // 手柄视角灵敏度（独立于鼠标灵敏度；摇杆不是 1:1 设备）
            CreateText("GamepadSensLbl", "手柄视角灵敏度", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _gamepadPanel, new Vector2(300, 30), new Vector2(-140, y));
            _gamepadSensLabel = CreateText("GamepadSensVal", "1.00", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, _gamepadPanel, new Vector2(80, 30), new Vector2(150, y));
            CreateSlider("GamepadSensSlider", _gamepadPanel, new Vector2(240, 30), new Vector2(20, y - 34f),
                0.1f, 5f, 1f, v =>
                {
                    if (_current == null) return;   // Canvas 重建期的延迟回调
                    _current.GamepadLookSensX = v;
                    _current.GamepadLookSensY = v;
                    if (_gamepadSensLabel != null) _gamepadSensLabel.text = $"{v:F2}";
                    ApplySettings();
                });
            y -= 86f;

            // 摇杆死区（左右同调：多数玩家只需要一个"整体松紧"，分列反而难调）
            CreateText("GamepadDzLbl", "摇杆死区", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _gamepadPanel, new Vector2(300, 30), new Vector2(-140, y));
            _gamepadDeadzoneLabel = CreateText("GamepadDzVal", "0.15 / 0.08", 18, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, _gamepadPanel, new Vector2(110, 30), new Vector2(150, y));
            CreateSlider("GamepadDzSlider", _gamepadPanel, new Vector2(240, 30), new Vector2(20, y - 34f),
                0f, 0.4f, 0.15f, v =>
                {
                    if (_current == null) return;
                    // 右摇杆（视角）恒比左摇杆更灵敏：按 1:1.875 的比例联动（0.08 / 0.15 为默认值比）
                    _current.GamepadDeadzoneLeft = v;
                    _current.GamepadDeadzoneRight = Mathf.Min(0.5f, v * (0.08f / 0.15f));
                    if (_gamepadDeadzoneLabel != null)
                        _gamepadDeadzoneLabel.text = $"{_current.GamepadDeadzoneLeft:F2} / {_current.GamepadDeadzoneRight:F2}";
                    ApplySettings();
                });
            y -= 86f;

            CreateText("GamepadHint", "提示：模式设「自动」时插上手柄即生效、拔掉回键鼠；按住 LB 为装备层（方向键改投手雷/烟雾/血包）",
                16, UITheme.TextSecondary, TextAnchor.MiddleLeft, _gamepadPanel, new Vector2(400, 50), new Vector2(0, y));

            CreateButton("GamepadBack", "返回", 22, _gamepadPanel, new Vector2(180, 50),
                new Vector2(0, y - 60f), CloseGamepadPanel);

            _gamepadPanel.gameObject.SetActive(false);
        }

        private void CycleGamepadMode()
        {
            if (_current == null) return;
            switch (_current.InputMode)
            {
                case "KeyboardMouse": _current.InputMode = "Gamepad"; break;
                case "Gamepad": _current.InputMode = "Auto"; break;
                default: _current.InputMode = "KeyboardMouse"; break;   // Auto → KeyboardMouse
            }
            ApplySettings();
            RefreshGamepadLabels();
        }

        private void CycleGamepadProfile()
        {
            if (_current == null) return;
            _current.GamepadProfile = _current.GamepadProfile == "PlayStation" ? "Xbox" : "PlayStation";
            ApplySettings();
            RefreshGamepadLabels();
        }

        private void ToggleGamepadInvertY()
        {
            if (_current == null) return;
            _current.GamepadInvertY = !_current.GamepadInvertY;
            ApplySettings();
            RefreshGamepadLabels();
        }

        private void RefreshGamepadLabels()
        {
            if (_current == null) return;
            if (_gamepadModeLabel != null)
                _gamepadModeLabel.text = _current.InputMode == "Gamepad" ? "手柄"
                    : _current.InputMode == "KeyboardMouse" ? "键盘鼠标" : "自动";
            if (_gamepadProfileLabel != null) _gamepadProfileLabel.text = _current.GamepadProfile;
            if (_gamepadInvertLabel != null) _gamepadInvertLabel.text = _current.GamepadInvertY ? "反转" : "不反转";
            if (_gamepadSensLabel != null) _gamepadSensLabel.text = $"{_current.GamepadLookSensX:F2}";
            if (_gamepadDeadzoneLabel != null)
                _gamepadDeadzoneLabel.text = $"{_current.GamepadDeadzoneLeft:F2} / {_current.GamepadDeadzoneRight:F2}";
        }

        private void OpenGamepadPanel()
        {
            if (_gamepadPanel == null) return;
            RefreshGamepadLabels();   // 每次打开按当前草稿回显（外部改动/导入设置后也不陈旧）
            _gamepadPanel.gameObject.SetActive(true);
        }

        private void CloseGamepadPanel()
        {
            if (_gamepadPanel != null) _gamepadPanel.gameObject.SetActive(false);
        }
    }
}
