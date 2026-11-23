using System;
using System.Collections;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 对局倒计时过渡界面：3-2-1-Go + 任务名，可取消返回浏览器
    /// </summary>
    public class CountdownView : ViewBase, ICountdownView
    {
        private Text _nameText;
        private Text _countText;
        private TrainingScenario _scenario;
        private Coroutine _coroutine;

        public event Action<TrainingScenario> OnCountdownFinished;
        public event Action OnCancel;

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                new Color(0f, 0f, 0f, 0.75f));

            _nameText = CreateText("Name", "", 40, UITheme.Highlight,
                TextAnchor.MiddleCenter, Root, new Vector2(800, 60), new Vector2(0, 180));

            _countText = CreateText("Count", "3", 160, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(400, 240), new Vector2(0, 0), UITheme.TitleFont);

            CreateButton("BtnCancel", Localization.Tr("取消返回"), 24, Root, new Vector2(240, 56),
                new Vector2(0, -260), () =>
                {
                    StopCountdown();
                    OnCancel?.Invoke();
                });

            // 默认隐藏，由 Begin 显示
            Hide();
        }

        /// <summary>
        /// 2026-10-20 修复（F4）：语言/字体切换触发 Rebuild 会销毁全部子节点，_nameText 被清空，
        /// 而任务名只在 Begin 一次性推入 → "改语言/字体后倒计时任务名变空"。重建后按持有的 _scenario 重放任务名。
        /// 计时数字由进行中的协程继续驱动（_countText 重建后字段已指向新对象，协程沿用新引用）。
        /// </summary>
        public override void Rebuild()
        {
            base.Rebuild();
            if (_nameText != null)
                _nameText.text = _scenario != null ? Localization.Tr(_scenario.DisplayName) : "";
        }

        public void Begin(TrainingScenario scenario)
        {
            _scenario = scenario;
            if (_nameText != null)
                _nameText.text = scenario != null ? Localization.Tr(scenario.DisplayName) : "";
            // 2026-10-12：开局初始化日志（[Countdown]）—— 与 StartTraining / OnPlanStepStarted / RestartTraining / StartPlan 对齐格式，
            // 方便排查"是倒计时没进、还是 StartTraining 没触发"这类流程断裂。
            GameDebugger.Section(
                $"[Countdown] 初始化: scenario='{scenario?.DisplayName}' mode={scenario?.ModeId} duration={scenario?.DurationSec}s category={scenario?.Category} difficulty={scenario?.Difficulty}");
            Show();
            StopCountdown();
            _coroutine = StartCoroutine(CountdownRoutine());
        }

        private void StopCountdown()
        {
            if (_coroutine != null)
            {
                StopCoroutine(_coroutine);
                _coroutine = null;
            }
        }

        private IEnumerator CountdownRoutine()
        {
            int[] steps = { 3, 2, 1 };
            foreach (var n in steps)
            {
                if (_countText != null) _countText.text = n.ToString();
                yield return new WaitForSeconds(1f);
            }
            if (_countText != null) _countText.text = "GO!";
            yield return new WaitForSeconds(0.6f);
            var sc = _scenario;
            StopCountdown();
            OnCountdownFinished?.Invoke(sc);
        }
    }
}
