using System;
using FPS_Training.Data;
using FPS_Training.Training.Scoring;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// TrainingHUDView 的「结算面板」部分（T7 从 god 文件拆出的 partial，行为不变）：
    /// 面板构建 + 成绩展示（模式/得分/命中率/击杀效率/反应/连击/时长/评级/个人最佳）+ 上一局结果的缓存。
    ///
    /// 与暂停菜单互不依赖，二者可各自独立演进；语言重建时本面板与主文件一同由 BuildUI 重建，
    /// 缓存的 _lastResult 由 ClearResult（新一局开始）显式清空、由 ReopenResult（统计页"返回"）重新弹出。
    /// </summary>
    public partial class TrainingHUDView
    {
        private RectTransform _resultPanel;
        private Text _resultText;
        private Button _nextStepButton;               // 计划串场"下一步"（默认隐藏，仅计划局显示）
        private TrainingSessionResult? _lastResult;   // 缓存最近一次结算，供统计页"返回"后重新弹出
        private int? _lastBest;

        /// <summary>计划串场：玩家在结算面板点"下一步"（由 TrainingFlowController 推进到计划下一步）</summary>
        public event Action OnNextStepRequested;

        /// <summary>计划串场结算：显示/隐藏"下一步"按钮（非计划局保持隐藏，ShowResult 也每次重置隐藏）</summary>
        public void SetPlanAdvanceVisible(bool visible)
        {
            if (_nextStepButton != null) _nextStepButton.gameObject.SetActive(visible);
        }

        /// <summary>结算面板（默认隐藏）。构建顺序仍在主文件 BuildUI 的末尾（武器栏之后），保证盖在 HUD 之上。</summary>
        private void BuildResultPanel()
        {
            // 结算面板（默认隐藏）。M3 加瞄准行后文本最多 13 行：面板 500→580、内容区 260→320（字号 18）、
            // 标题/按钮同步下移留白——否则 MiddleCenter 溢出会把首行顶进标题（走查 F2 叠印实锤）。
            // 2026-10-18 计划串场加"下一步"按钮：面板 580→650，底部第三行居中放置（仅计划局显示）。
            _resultPanel = CreatePanel("ResultPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(540, 650), new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            _resultPanel.gameObject.SetActive(false);

            CreateText("ResultTitle", "训练结算", 36, UITheme.Accent,
                TextAnchor.MiddleCenter, _resultPanel, new Vector2(400, 50), new Vector2(0, 245));
            _resultText = CreateText("ResultContent", "", 18, UITheme.TextPrimary,
                TextAnchor.MiddleCenter, _resultPanel, new Vector2(480, 320), new Vector2(0, 38));

            CreateButton("BtnRestart", "重新开始", 22, _resultPanel, new Vector2(240, 50),
                new Vector2(-135, -160), () =>
                {
                    _resultPanel.gameObject.SetActive(false);
                    OnRestartRequested?.Invoke();
                });
            CreateButton("BtnStats", "查看统计", 22, _resultPanel, new Vector2(240, 50),
                new Vector2(135, -160), () =>
                {
                    _resultPanel.gameObject.SetActive(false);
                    OnOpenStatsRequested?.Invoke();
                });
            CreateButton("BtnBrowser", "返回训练库", 22, _resultPanel, new Vector2(240, 50),
                new Vector2(-135, -225), () =>
                {
                    _resultPanel.gameObject.SetActive(false);
                    OnOpenBrowserRequested?.Invoke();
                });
            CreateButton("BtnBackToMenu", "返回主菜单", 22, _resultPanel, new Vector2(240, 50),
                new Vector2(135, -225), () =>
                {
                    _resultPanel.gameObject.SetActive(false);
                    OnQuitRequested?.Invoke();
                });
            // 计划串场专用"下一步"（2026-10-18）：非计划局保持隐藏，ShowResult 每次也会重置隐藏；
            // 计划步结束时由 SetPlanAdvanceVisible(true) 显示，点击后由 TrainingFlowController 推进下一步
            _nextStepButton = CreateButton("BtnNextStep", "下一步", 22, _resultPanel, new Vector2(360, 50),
                new Vector2(0, -290), () =>
                {
                    _resultPanel.gameObject.SetActive(false);
                    OnNextStepRequested?.Invoke();
                });
            _nextStepButton.gameObject.SetActive(false);
        }

        public void ShowResult(TrainingSessionResult result, int? bestScore = null)
        {
            if (_resultPanel != null) _resultPanel.gameObject.SetActive(true);
            if (_nextStepButton != null) _nextStepButton.gameObject.SetActive(false);   // 默认隐藏，计划结算再单独显示
            _lastResult = result;
            _lastBest = bestScore;
            if (_resultText != null)
            {
                var rating = RatingOf(result.Score);
                var pbLine = bestScore.HasValue
                    ? (result.Score.Score > bestScore.Value
                        ? Localization.Tr("★ {0}！(原 {1})", Localization.Tr("新纪录"), bestScore.Value)
                        : Localization.Tr("{0}: {1}（差 {2}）", Localization.Tr("个人最佳"), bestScore.Value, bestScore.Value - result.Score.Score))
                    : Localization.Tr("个人最佳: —");
                // 细粒度瞄准指标行（M3）：-1 = 无数据（旧代码路径/纯观察局无采样）不占行；0 是合法值
                var aimLine = result.AvgAimSpeedDegPerSec >= 0f
                    ? Localization.Tr("瞄准: 平滑度 {0:F1}% · 平均 {1:F0}°/s · 峰值 {2:F0}°/s",
                            result.AimSmoothness01 * 100f, result.AvgAimSpeedDegPerSec, result.PeakAimSpeedDegPerSec) + "\n"
                    : "";
                var outcomeLine = "";
                if (result.OutcomeState != OutcomeState.Completed)
                {
                    var ol = result.OutcomeState == OutcomeState.Victory ? Localization.Tr("胜利")
                           : result.OutcomeState == OutcomeState.Defeat ? Localization.Tr("失败")
                           : result.OutcomeState == OutcomeState.Killed ? Localization.Tr("阵亡")
                           : result.OutcomeState == OutcomeState.Timeout ? Localization.Tr("超时")
                           : result.OutcomeState == OutcomeState.Abandoned ? Localization.Tr("已放弃") : "";
                    if (!string.IsNullOrEmpty(ol))
                    {
                        // 2026-10-20 用户反馈：结果行混在统计行里不显眼——加粗 + 按胜负着色。
                        // UGUI Text 富文本默认开启，<b> 对动态字体为描边模拟加粗；
                        // Tr 串末尾自带 \n，包标签前去掉、包完补回，避免换行符进标签。
                        var outcomeColor = ColorUtility.ToHtmlStringRGB(
                            result.OutcomeState == OutcomeState.Victory ? UITheme.Success : UITheme.Danger);
                        outcomeLine = $"<b><color=#{outcomeColor}>{Localization.Tr("结果: {0}\n", ol).TrimEnd('\n')}</color></b>\n";
                    }
                }
                _resultText.text =
                    outcomeLine +
                    Localization.Tr("模式: {0}\n", result.ModeId) +
                    Localization.Tr("得分: {0}\n", result.Score.Score) +
                    Localization.Tr("命中率: {0:F1}%\n", result.Score.Accuracy * 100) +
                    Localization.Tr("命中: {0}/{1}\n", result.Score.Hits, result.Score.TotalShots) +
                    Localization.Tr("击杀: {0}\n", result.Score.Kills) +
                    Localization.Tr("击杀效率: {0:F2}/s\n", result.Score.Kps) +
                    Localization.Tr("平均反应: {0:F0} ms\n", result.Score.AvgReactionMs) +
                    Localization.Tr("最高连击: {0}\n", result.Score.MaxCombo) +
                    Localization.Tr("时长: {0:F1}s\n", result.DurationSec) +
                    aimLine +
                    Localization.Tr("评级: {0}\n", rating) +
                    pbLine;
            }
        }

        /// <summary>重新弹出上一次的结算面板（统计页"返回"时调用，回到可"重新开始"的玩法状态）</summary>
        public void ReopenResult()
        {
            if (_lastResult.HasValue) ShowResult(_lastResult.Value, _lastBest);
        }

        private static string RatingOf(TrainingScore s)
        {
            var a = s.Accuracy;
            if (a >= 0.95 && s.Score >= 80) return "S";
            if (a >= 0.9) return "A";
            if (a >= 0.8) return "B";
            if (a >= 0.6) return "C";
            return "D";
        }

        public void HideResult()
        {
            if (_resultPanel != null) _resultPanel.gameObject.SetActive(false);
        }

        /// <summary>隐藏结算面板并清空缓存的上局结果：新一局开始时由 StartTraining 调用。
        /// 只 HideResult 不够——统计页"返回"的 ReopenResult() 会用 _lastResult 把上局面板
        /// 重新弹进新一局（截图问题："一进来就结算"）。清掉缓存后 ReopenResult 自然失效。</summary>
        public void ClearResult()
        {
            HideResult();
            _lastResult = null;
            _lastBest = null;
        }
    }
}
