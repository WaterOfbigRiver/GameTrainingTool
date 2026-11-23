using System;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Features.Sensitivity;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 新手引导：首次启动采集目标游戏 / DPI / 灵敏度，写入 GameSettings（与设置页共用数据源）
    /// </summary>
    public class OnboardingView : ViewBase, IOnboardingView
    {
        private readonly string[] _games = { "cs2", "valorant", "deltaforce", "apex" };
        private int _gameIdx;
        private int _dpi = 800;
        private float _sens = 2f;
        private ISensitivityConverter _converter;
        private GameSettings _settings;
        private Slider _dpiSlider;
        private Text _dpiValLabel;
        private Slider _sensSlider;
        private Text _sensValLabel;
        private Text _cmText;
        private readonly System.Collections.Generic.List<Button> _gameButtons = new System.Collections.Generic.List<Button>();

        public event Action<GameSettings> OnOnboardingComplete;
        public event Action OnSkip;

        protected override void BuildUI()
        {
            // 累积 Add 列表先清空：Rebuild（语言切换）销毁子节点重走 BuildUI 后，
            // 残留已销毁按钮引用会让 BuildUI 末尾的 SelectGame(0) 遍历即崩（同 2026-10-14 教训）
            _gameButtons.Clear();
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            CreateText("Title", "欢迎使用 FPS_Training", 48, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(700, 60), new Vector2(0, 380), UITheme.TitleFont);
            CreateText("Sub", "首次启动，请设置你的鼠标参数（之后可在「设置」中修改）", 22, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(700, 36), new Vector2(0, 320));

            CreateText("LblGame", "目标游戏", 22, UITheme.TextPrimary, TextAnchor.MiddleCenter,
                Root, new Vector2(200, 36), new Vector2(0, 250));
            float gx = -330, gw = 200, gspacing = 220;
            for (int i = 0; i < _games.Length; i++)
            {
                var idx = i;
                var btn = CreateButton("Game_" + i, _games[i].ToUpper(), 20, Root, new Vector2(gw, 50),
                    new Vector2(gx + gspacing * idx, 190), () => SelectGame(idx));
                _gameButtons.Add(btn);
            }

            CreateText("LblDpi", "鼠标 DPI", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                Root, new Vector2(160, 36), new Vector2(-260, 100));
            _dpiSlider = CreateSlider("Dpi", Root, new Vector2(320, 30), new Vector2(60, 100),
                400f, 3200f, _dpi, v =>
                {
                    _dpi = Mathf.RoundToInt(v);
                    if (_dpiValLabel != null) _dpiValLabel.text = $"{_dpi}";
                    RefreshCm();
                });
            _dpiValLabel = CreateText("DpiVal", $"{_dpi}", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                Root, new Vector2(80, 30), new Vector2(270, 100));

            CreateText("LblSens", "游戏内灵敏度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                Root, new Vector2(160, 36), new Vector2(-260, 20));
            _sensSlider = CreateSlider("Sens", Root, new Vector2(320, 30), new Vector2(60, 20),
                0.1f, 10f, _sens, v =>
                {
                    _sens = v;
                    if (_sensValLabel != null) _sensValLabel.text = v.ToString("F2");
                    RefreshCm();
                });
            _sensValLabel = CreateText("SensVal", _sens.ToString("F2"), 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                Root, new Vector2(80, 30), new Vector2(270, 20));

            _cmText = CreateText("Cm", "cm/360: —", 22, UITheme.Highlight,
                TextAnchor.MiddleCenter, Root, new Vector2(400, 36), new Vector2(0, -50));

            CreateButton("BtnDone", "完成", 24, Root, new Vector2(200, 56),
                new Vector2(-130, -140), Finish);
            CreateButton("BtnSkip", "跳过", 24, Root, new Vector2(200, 56),
                new Vector2(130, -140), () => OnSkip?.Invoke());

            SelectGame(0);
        }

        public void BindSettings(GameSettings settings) => _settings = settings;

        public void BindConverter(ISensitivityConverter converter) => _converter = converter;

        private void SelectGame(int idx)
        {
            _gameIdx = idx;
            for (int i = 0; i < _gameButtons.Count; i++)
            {
                var img = _gameButtons[i].GetComponent<Image>();
                if (img != null) img.color = i == idx ? UITheme.ButtonHighlight : UITheme.ButtonBg;
            }
            RefreshCm();
        }

        private void RefreshCm()
        {
            if (_converter == null || _cmText == null) return;
            try
            {
                var cm = _converter.GetCmPer360(new SensitivityProfile(_games[_gameIdx], _sens, _dpi));
                _cmText.text = $"{_games[_gameIdx].ToUpper()} {_sens:F2} @ {_dpi} DPI → cm/360: {cm:F1}";
            }
            catch (Exception e)
            {
                _cmText.text = Localization.Tr("换算失败: {0}", e.Message);
            }
        }

        private void Finish()
        {
            if (_settings == null) _settings = new GameSettings();
            _settings.DPI = _dpi;
            _settings.SensitivityGameId = _games[_gameIdx];
            if (_converter != null)
            {
                try { _settings.MouseSensitivity = _converter.Convert(new SensitivityProfile(_games[_gameIdx], _sens, _dpi), "cs2"); }
                catch { /* 保留默认倍率 */ }
            }
            // Y 轴灵敏度默认与 X 一致（真实 FPS 可后续在设置中调低纵向）
            _settings.MouseSensitivityY = _settings.MouseSensitivity;
            OnOnboardingComplete?.Invoke(_settings);
        }
    }
}
