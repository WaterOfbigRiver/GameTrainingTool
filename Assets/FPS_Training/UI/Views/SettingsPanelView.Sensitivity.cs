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
    /// <summary>SettingsPanelView 的「灵敏度换算」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        private void SelectSetGame(int idx)
        {
            _srcIdx = idx;
            if (_current != null) _current.SensitivityGameId = _games[idx];
            if (_srcGameLabel != null) _srcGameLabel.text = _games[idx].ToUpper();
            // 滑条与按钮组共用 _srcIdx：按钮组改源时同步滑条位置（不触发回调，避免递归）
            if (_convSrcSlider != null) _convSrcSlider.SetValueWithoutNotify(idx);
            for (int i = 0; i < _setGameButtons.Count; i++)
            {
                // 兜底：Rebuild 期间可能残留已销毁按钮（已在 BuildUI 开头 Clear 治本）
                if (_setGameButtons[i] == null) continue;
                var img = _setGameButtons[i].GetComponent<UnityEngine.UI.Image>();
                if (img != null) img.color = i == idx ? UITheme.ButtonHighlight : UITheme.ButtonBg;
            }
        }

        public void BindConverter(ISensitivityConverter converter) => _converter = converter;

        private void ConvertSensitivity()
        {
            if (_converter == null || _convSensSlider == null || _convDpiSlider == null) return;
            var from = new SensitivityProfile(_games[_srcIdx], _convSensSlider.value, Mathf.RoundToInt(_convDpiSlider.value));
            try
            {
                var toSens = _converter.Convert(from, _games[_dstIdx]);
                if (_convResultLabel != null)
                    _convResultLabel.text = $"{_games[_srcIdx].ToUpper()} {from.Sensitivity:F2} → {_games[_dstIdx].ToUpper()} {toSens:F2}";
            }
            catch (Exception e)
            {
                if (_convResultLabel != null) _convResultLabel.text = Localization.Tr("换算失败: {0}", e.Message);
            }
        }
    }
}
