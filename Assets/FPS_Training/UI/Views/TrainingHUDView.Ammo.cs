using System;
using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>TrainingHUDView 的「弹药 / 换弹 / 近战」子面板（弹匣显示 / 换弹进度 / 匕首冷却与连击）。从主文件拆出的 partial，行为不变。</summary>
    public partial class TrainingHUDView
    {
        /// <summary>弹药显示：主数字为"弹匣 / 备弹"，低弹转黄、空仓转红并提示换弹。</summary>
        public void SetAmmo(int inMag, int magSize, int reserve)
        {
            _magSize = Mathf.Max(1, magSize);
            if (_ammoText == null) return;
            if (magSize <= 0)   // 近战（匕首）：无弹药概念
            {
                _ammoText.text = "—";
                _ammoText.color = UITheme.TextSecondary;
                if (_ammoLabel != null) _ammoLabel.text = Localization.Tr("匕首 · 无弹药");
                return;
            }
            _ammoText.text = $"{inMag} / {reserve}";
            float ratio = (float)inMag / _magSize;
            if (inMag <= 0) _ammoText.color = Color.red;
            else if (ratio <= 0.2f) _ammoText.color = Color.yellow;
            else _ammoText.color = UITheme.TextPrimary;
            if (_ammoLabel == null) return;
            // 三态提示：弹匣空+备弹空（只能切枪/匕首）> 弹匣空（按 R）> 正常
            if (inMag <= 0 && reserve <= 0) _ammoLabel.text = Localization.Tr("无弹药：切换武器或按 4 用匕首");
            else if (inMag <= 0) _ammoLabel.text = Localization.Tr("弹匣 / 备弹（按 R 换弹）");
            else if (reserve <= 0) _ammoLabel.text = Localization.Tr("弹匣 / 备弹（备弹已空）");
            else _ammoLabel.text = Localization.Tr("弹匣 / 备弹");
        }

        public void SetReloading(bool reloading, float progress01)
        {
            _reloading = reloading;
            SetReloadVisible(reloading);
            if (!reloading || _reloadBarFill == null) return;
            float w = Mathf.Clamp01(progress01) * AmmoInnerWidth;
            _reloadBarFill.sizeDelta = new Vector2(w, _reloadBarFill.sizeDelta.y);
            if (_ammoLabel != null) _ammoLabel.text = Localization.Tr("换弹中…（开火/切枪会打断）");
            if (_ammoText != null) _ammoText.color = Color.yellow;
        }

        private void SetReloadVisible(bool visible)
        {
            if (_reloadBar != null) _reloadBar.gameObject.SetActive(visible);
        }

        /// <summary>近战（匕首）就绪度：复用换弹进度条显示挥砍冷却就绪度，标签显示连击段数。</summary>
        public void SetMeleeCooldown(bool active, float progress01)
        {
            SetReloadVisible(active);
            if (!active || _reloadBarFill == null) return;
            float w = Mathf.Clamp01(progress01) * AmmoInnerWidth;
            _reloadBarFill.sizeDelta = new Vector2(w, _reloadBarFill.sizeDelta.y);
            if (_ammoLabel != null)
                _ammoLabel.text = _meleeComboCur > 1
                    ? Localization.Tr("匕首 · 连击 x{0}", _meleeComboCur)
                    : Localization.Tr("匕首 · 近战");
        }

        /// <summary>近战连击段数（0 表示无连击），供标签显示。</summary>
        public void SetMeleeCombo(int combo) => _meleeComboCur = combo;
    }
}
