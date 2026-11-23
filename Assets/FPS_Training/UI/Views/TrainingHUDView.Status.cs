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
    /// <summary>TrainingHUDView 的「状态刷新」子面板（计分/剩余/连击/计时 / 姿态 / 目标进度 / 场景提示 / HUD 配置 / FPS）。从主文件拆出的 partial，行为不变。</summary>
    public partial class TrainingHUDView
    {
        // X2（2026-10-21）：状态文本脏检查缓存。以下刷新点由 TrainingLoopController **每帧**调用，
        // 旧实现无条件重写 Text（新字符串 + Localization 字典查表 + Canvas 重建），而绝大多数帧
        // 这些值根本没变。值未变即整段跳过（SetGoalProgress 早有同款脏检查，这里补齐其余各处）。
        private int _lastScore = int.MinValue, _lastHits = -1, _lastShots = -1;
        private float _lastAccuracy = -1f;
        private int _lastRemaining = int.MinValue, _lastQuota = int.MinValue;
        private int _lastCombo = int.MinValue;
        private int _lastTimerMin = -1, _lastTimerSec = -1;

        public void UpdateScore(TrainingScore score)
        {
            // X2：脏检查——每帧调用，值未变则跳过三次 Localization.Tr 与三次 Canvas 重建
            if (score.Score == _lastScore && score.Hits == _lastHits && score.TotalShots == _lastShots
                && Mathf.Abs(score.Accuracy - _lastAccuracy) < 1e-5f) return;
            _lastScore = score.Score;
            _lastHits = score.Hits;
            _lastShots = score.TotalShots;
            _lastAccuracy = score.Accuracy;
            if (_scoreText != null) _scoreText.text = $"{Localization.Tr("得分")}: {score.Score}";
            if (_accuracyText != null) _accuracyText.text = $"{Localization.Tr("命中率")}: {score.Accuracy * 100:F1}%";
            if (_shotsText != null) _shotsText.text = $"{Localization.Tr("命中/射击")}: {score.Hits}/{score.TotalShots}";
        }

        public void UpdateRemaining(int remaining, int totalQuota)
        {
            if (_remainingText == null) return;
            // X2：脏检查（每帧调用，值未变则跳过）
            if (remaining == _lastRemaining && totalQuota == _lastQuota) return;
            _lastRemaining = remaining;
            _lastQuota = totalQuota;
            // 配额制模式（如 flick 总靶额）显示"活靶/总配额"，其余模式维持纯活靶数
            _remainingText.text = totalQuota > 0
                ? $"{Localization.Tr("剩余")}: {remaining}/{totalQuota}"
                : $"{Localization.Tr("剩余")}: {remaining}";
        }

        /// <summary>
        /// 标准化自测局的"剩余"显示（2026-10-18 六项目版）：5/10（30_1）——
        /// 活靶数（杀一个减一）/ 当前项目场上最大同场靶数 /（30_1=该项目第 1 轮、每轮 30 靶）。
        /// 仅自测局由主循环调用；普通训练局维持 <see cref="UpdateRemaining"/> 原显示。
        /// </summary>
        public void UpdateRemainingSelfTest(int alive, int maxActive, string roundTag)
        {
            if (_remainingText == null) return;
            _remainingText.text = $"{Localization.Tr("剩余")}: {alive}/{maxActive}（{roundTag}）";
            // X2：自测口径与常规口径共用同一个文本控件，写完后作废缓存——
            // 否则切回常规局时 UpdateRemaining 可能命中旧缓存而漏写首帧
            _lastRemaining = int.MinValue;
        }

        public void UpdateCombo(int combo)
        {
            if (combo == _lastCombo) return;   // X2：脏检查（每帧调用）
            _lastCombo = combo;
            if (_comboText != null) _comboText.text = $"{Localization.Tr("连击")}: {combo}";
        }

        /// <summary>设置本局总时长（秒）。&gt;0 时 UpdateTimer 显示倒计时；&lt;=0 时保持正计时。</summary>
        public void SetTimerDuration(float totalSec)
        {
            _timerTotal = totalSec;
            _lastTimerMin = -1;   // X2：换新局时长，作废计时缓存以便立即重绘
            if (_timerText != null) _timerText.color = UITheme.Highlight;   // 重开局恢复默认色（上局可能停在红色末段）
        }

        public void UpdateTimer(float elapsedSec)
        {
            if (_timerText == null) return;
            // 2026-10-12：此前 HUD 只正计时已耗时，玩家看不出"还有多久结束"（尤其综合模式 5 分钟）。
            // 有总时长时改为倒计时，最后 10 秒变红提醒即将结束。
            float show = _timerTotal > 0f ? Mathf.Max(0f, _timerTotal - elapsedSec) : elapsedSec;
            var min = Mathf.FloorToInt(show / 60);
            var sec = Mathf.FloorToInt(show % 60);
            // X2：计时每秒才变一次，本方法却每帧被调用——整秒未变则跳过文本与颜色写入
            if (min == _lastTimerMin && sec == _lastTimerSec) return;
            _lastTimerMin = min;
            _lastTimerSec = sec;
            _timerText.text = $"{min:00}:{sec:00}";
            if (_timerTotal > 0f)
                _timerText.color = show <= 10f ? new Color(1f, 0.35f, 0.3f) : UITheme.Highlight;
        }

        /// <summary>刷新姿态标识（站/蹲/趴）。蹲/趴此前没有任何视觉反馈，玩家只能靠猜当前状态。</summary>
        public void SetStance(string label)
        {
            if (_stanceText == null) return;
            _stanceText.text = label ?? "";
            // 蹲/趴用强调色、站立用次要色，除文字外再给一层颜色区分
            bool lowered = label != null && (label.Contains("蹲") || label.Contains("趴"));
            _stanceText.color = lowered ? UITheme.Highlight : UITheme.TextSecondary;
        }

        public void SetScenePrompt(string text)
        {
            _lastScenePrompt = text;
            if (_promptText != null) _promptText.text = text ?? string.Empty;
        }

        /// <summary>目标进度提示：每帧由主循环下发（Goal 类如"目标 击杀 12/30"）。
        /// 空串 = 非目标类 -> 隐藏该行；文本未变化时不重写 Text，避免每帧无谓赋值。</summary>
        public void SetGoalProgress(string text)
        {
            if (_goalText == null) return;
            var t = text ?? string.Empty;
            bool show = t.Length > 0;
            if (_goalText.gameObject.activeSelf != show) _goalText.gameObject.SetActive(show);
            if (show && _goalText.text != t) _goalText.text = t;
        }

        public void ApplyHudConfig(System.Collections.Generic.List<HudComponentConfig> config)
        {
            _hudConfig = config;
            ApplyOne("status", _infoContainer != null ? _infoContainer.transform : null);
            ApplyOne("fps", _fpsText != null ? _fpsText.transform : null);
            ApplyOne("prompt", _promptText != null ? _promptText.transform : null);
            ApplyOne("ammo", _ammoPanel != null ? _ammoPanel.transform : null);
        }

        private void Update()
        {
            if (_fpsText == null) return;
            _fpsAccum += Time.deltaTime;
            _fpsFrames++;
            if (_fpsAccum >= 0.5f)
            {
                var fps = _fpsFrames / _fpsAccum;
                _fpsText.text = $"FPS: {fps:F0}";
                _fpsAccum = 0f;
                _fpsFrames = 0;
            }
        }

        private void ApplyOne(string id, Transform t)
        {
            if (t == null) return;
            bool enabled = true;
            float opacity = 1f;
            if (_hudConfig != null)
            {
                foreach (var c in _hudConfig)
                    if (c.Id == id) { enabled = c.Enabled; opacity = c.Opacity; break; }
            }
            t.gameObject.SetActive(enabled);
            var gs = t.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < gs.Length; i++) { var col = gs[i].color; col.a = opacity; gs[i].color = col; }
        }
    }
}
