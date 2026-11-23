using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>StatsPanelView 的「自测评估」子面板（雷达 / 维度行 / 诊断 / 处方，从单体文件拆出的 partial，行为不变）。</summary>
    public partial class StatsPanelView
    {
        /// <summary>多维画像（雷达图 + 维度行）。维度顺序即雷达图顶点顺序，可由 SelfAssessmentService.DimensionDef 扩展。</summary>
        public void BindProfile(AssessmentReport report)
        {
            _lastReport = report;
            _hasProfile = true;
            RenderProfile(report);
        }

        private void RenderProfile(AssessmentReport report)
        {
            if (report.Dimensions == null) return;
            var vals = new List<float>(report.Dimensions.Count);
            var names = new List<string>(report.Dimensions.Count);
            // 顶点标签直接带数值（"准确 27"）：雷达与右侧面板数字一一对应，
            // 消除"图形与数字对不上"的读图歧义（2026-10-14 用户反馈）。
            foreach (var kv in report.Dimensions) { vals.Add(kv.Value); names.Add($"{Localization.Tr(kv.Key)} {kv.Value:F0}"); }
            if (_radar != null) { _radar.SetValues(vals); _radar.SetLabels(names); }

            ClearDims();
            // 行几何与 340x340 面板匹配：6 行从 +120 到 -140，均在面板内
            float startY = 120, rowH = 44;
            for (int i = 0; i < report.Dimensions.Count; i++)
            {
                var kv = report.Dimensions[i];
                float y = startY - i * rowH;
                var nameTxt = CreateText("DimName", kv.Key, 18, UITheme.TextPrimary,
                    TextAnchor.MiddleLeft, _dimPanel, new Vector2(140, 30), new Vector2(-90, y));
                var valTxt = CreateText("DimVal", $"{kv.Value:F0}", 20, GetScoreColor(kv.Value),
                    TextAnchor.MiddleRight, _dimPanel, new Vector2(80, 30), new Vector2(115, y));
                _dimObjects.Add(nameTxt.gameObject);
                _dimObjects.Add(valTxt.gameObject);
            }
        }

        /// <summary>
        /// 标准化自测结果（含诊断处方）。current 为 null → 隐藏对比、显示历史诊断 + 推荐；
        /// 有 current → 显示综合分/较上次/最佳/次数 + 诊断 + 推荐。
        /// </summary>
        public void BindSelfTest(SelfTestRecord current, SelfTestRecord previous, SelfTestRecord best, int count, AssessmentAdvice advice)
        {
            _hasSelfTest = true;
            _stCurrent = current; _stPrevious = previous; _stBest = best;
            _stCount = count; _stAdvice = advice;

            if (_selfTestSummary != null)
            {
                if (current == null)
                {
                    _selfTestSummary.text = Localization.Tr("还没做过标准化自测：点「开始自测」跑一遍（约 10~20 分钟）");
                    _selfTestSummary.color = UITheme.TextSecondary;
                }
                else
                {
                    var delta = previous != null ? current.Overall - previous.Overall : 0f;
                    // 2026-10-18 部分成绩：口径为"已完成项目平均"，与完整局不可比——
                    // 不显示"较上次"，以"部分完成 x/18 轮"标注替代，颜色走中性
                    var deltaTxt = current.Partial
                        ? Localization.Tr("部分完成 {0}/{1} 轮", current.CompletedRounds, SelfTestFormat.TotalRounds)
                        : previous != null
                            ? (delta >= 0f ? Localization.Tr("较上次 +{0:F0}", delta) : Localization.Tr("较上次 {0:F0}", delta))
                            : Localization.Tr("首次自测");
                    var bestTxt = best != null ? Localization.Tr("最佳 {0:F0}", best.Overall) : Localization.Tr("最佳 —");
                    _selfTestSummary.text = Localization.Tr("自测综合 {0:F0} · {1} · {2} · 共 {3} 次", current.Overall, deltaTxt, bestTxt, count);
                    _selfTestSummary.color = current.Partial || previous == null
                        ? UITheme.TextSecondary
                        : (delta >= 0f ? UITheme.Success : UITheme.Danger);
                }
            }
            if (_adviceText != null) _adviceText.text = advice.Text ?? string.Empty;
            _recommendModeId = advice.RecommendModeId;
            if (_recommendButton != null)
            {
                bool has = !string.IsNullOrEmpty(_recommendModeId);
                _recommendButton.gameObject.SetActive(has);
                if (has && _recommendLabel != null) _recommendLabel.text = Localization.Tr("去练【{0}】", Localization.Tr(advice.RecommendLabel));
            }
        }

        private Color GetScoreColor(float score)
        {
            if (score >= 80) return UITheme.Success;
            if (score >= 60) return UITheme.Highlight;
            return UITheme.Danger;
        }
    }
}
