using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>LeaderboardView 的「行渲染」子面板（周期行构建 + 列表重建 + 顶部总结渲染）。从单体文件拆出的 partial，行为不变。</summary>
    public partial class LeaderboardView
    {
        private void _Render()
        {
            for (int i = _listContent.childCount - 1; i >= 0; i--)
            {
                var c = _listContent.GetChild(i);
                if (c.gameObject.name == "Empty") continue;
                c.SetParent(null);
                Destroy(c.gameObject);
            }

            if (_records == null || _records.Count == 0)
            {
                if (_emptyText != null) _emptyText.gameObject.SetActive(true);
                if (_summaryText != null) _summaryText.text = "";
                _listContent.sizeDelta = new Vector2(0, 100);
                return;
            }
            if (_emptyText != null) _emptyText.gameObject.SetActive(false);

            var rows = BuildRows();
            float spacing = 56f;
            float startTop = -spacing * 0.5f;
            for (int i = 0; i < rows.Count; i++)
            {
                // 2026-10-14 修复：行必须锚到 content **顶边**（anchor y=1）而不是中心。
                // _listContent 是 pivot=(0.5,1) 的顶对齐容器（从 viewport 顶边向下延伸 56n），
                // 旧代码用 anchor=(0.5,0.5) 把行排在了 content 矩形中心附近——
                // 10 行时第 5~9 行落在 content 之外，Clamped 滚动到不了，最近的几个周期永远看不到。
                var row = CreatePanel("Row_" + i, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(960, 50), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
                var rowRt = row.GetComponent<RectTransform>();
                rowRt.SetParent(_listContent, false);
                rowRt.anchoredPosition = new Vector2(0, startTop - i * spacing);
                var m = rows[i];
                CreateText("L_" + i, m.Label, 20, UITheme.TextPrimary, TextAnchor.MiddleLeft, rowRt,
                    new Vector2(200, 40), new Vector2(-360, 0));
                CreateText("M_" + i, m.MainValue, 22, UITheme.Highlight, TextAnchor.MiddleLeft, rowRt,
                    new Vector2(160, 40), new Vector2(-150, 0));
                CreateText("S_" + i, m.SubValue, 17, UITheme.TextSecondary, TextAnchor.MiddleLeft, rowRt,
                    new Vector2(300, 40), new Vector2(80, 0));
                if (!string.IsNullOrEmpty(m.Ma3Text))
                    CreateText("MA_" + i, m.Ma3Text, 18, UITheme.Accent, TextAnchor.MiddleLeft, rowRt,
                        new Vector2(130, 40), new Vector2(290, 0));
                if (!string.IsNullOrEmpty(m.Trend))
                    CreateText("T_" + i, m.Trend, 20, m.TrendColor, TextAnchor.MiddleRight, rowRt,
                        new Vector2(110, 40), new Vector2(420, 0));
            }
            _listContent.sizeDelta = new Vector2(0, Mathf.Max(100f, rows.Count * spacing));
            if (_summaryText != null) _summaryText.text = BuildSummary();
        }

        private List<RowModel> BuildRows()
        {
            var rows = new List<RowModel>();
            if (_filter == Filter.All)
            {
                var sorted = new List<SessionRecord>(_records);
                sorted.Sort((a, b) =>
                {
                    if (_metric == Metric.Accuracy) return b.Accuracy.CompareTo(a.Accuracy);
                    if (_metric == Metric.Reaction) return a.AvgReactionMs.CompareTo(b.AvgReactionMs);
                    return b.Score.CompareTo(a.Score);
                });
                int n = Math.Min(sorted.Count, 30);
                for (int i = 0; i < n; i++)
                {
                    var r = sorted[i];
                    string main, sub;
                    if (_metric == Metric.Accuracy) { main = $"#{i + 1}  {r.Accuracy * 100:F0}%"; sub = Localization.Tr("得分 {0} · 反应 {1:F0}ms", r.Score, r.AvgReactionMs); }
                    else if (_metric == Metric.Reaction) { main = $"#{i + 1}  {r.AvgReactionMs:F0}ms"; sub = Localization.Tr("得分 {0} · 命中 {1:F0}%", r.Score, r.Accuracy * 100); }
                    else { main = $"#{i + 1}  {r.Score}"; sub = Localization.Tr("命中 {0:F0}% · 反应 {1:F0}ms", r.Accuracy * 100, r.AvgReactionMs); }
                    rows.Add(new RowModel { Label = r.Timestamp.ToString("MM-dd HH:mm"), MainValue = main, SubValue = sub, Ma3Text = "", Trend = "" });
                }
                return rows;
            }

            // 按日 / 按周：周期聚合，按所选指标排序（反应越低越靠前），相邻周期给箭头
            var aggs = ComputePeriods();
            aggs.Sort((a, b) =>
            {
                if (_metric == Metric.Accuracy) return b.AvgAccuracy.CompareTo(a.AvgAccuracy);
                if (_metric == Metric.Reaction) return a.AvgReaction.CompareTo(b.AvgReaction);
                return b.Start.CompareTo(a.Start);   // 最佳：最新在前（保留时间趋势）
            });
            string maLabel = MaLabel();
            for (int i = 0; i < aggs.Count; i++)
            {
                var a = aggs[i];
                string trend = ""; Color tc = UITheme.TextSecondary;
                if (i < aggs.Count - 1)
                {
                    double d = MetricGap(a, aggs[i + 1]);   // >0 表示当前更好
                    if (d > 0.0001) { trend = $"↑ {FormatGap(d)}"; tc = UITheme.Success; }
                    else if (d < -0.0001) { trend = $"↓ {FormatGap(d)}"; tc = UITheme.Danger; }
                    else { trend = Localization.Tr("→ 持平"); }
                }
                rows.Add(new RowModel
                {
                    Label = a.Label,
                    MainValue = MetricMain(a),
                    SubValue = MetricSub(a),
                    Ma3Text = $"{maLabel} {a.Ma3:F0}",
                    Trend = trend,
                    TrendColor = tc,
                });
            }
            return rows;
        }

        private string BuildSummary()
        {
            if (_filter == Filter.All)
            {
                int best = int.MinValue;
                foreach (var r in _records) if (r.Score > best) best = r.Score;
                return Localization.Tr("共 {0} 局 · 历史最佳 {1}", _records.Count, best);
            }

            var aggs = ComputePeriods();
            if (aggs.Count == 0) return "";
            var latest = aggs[aggs.Count - 1];

            var bestSeries = new List<double>();
            var accSeries = new List<double>();
            var reactSeries = new List<double>();
            foreach (var a in aggs) { bestSeries.Add(a.Best); accSeries.Add(a.AvgAccuracy * 100); reactSeries.Add(a.AvgReaction); }

            string trendLine;
            if (aggs.Count >= 2)
            {
                double full = LinSlope(bestSeries);
                int n6 = Math.Min(6, bestSeries.Count);
                double recent = LinSlope(bestSeries.GetRange(bestSeries.Count - n6, n6));
                string verdict = Localization.Tr(recent > 0.5 ? "变好" : (recent < -0.5 ? "变差" : "持平"));
                trendLine = Localization.Tr("趋势(得分)：全量 {0}/周期 ｜ 近6 {1}/周期 → 技术{2}", full.ToString("+0"), recent.ToString("+0"), verdict);
            }
            else trendLine = Localization.Tr("趋势(得分)：仅一个周期，多练几天/周再看变化");

            string skillLine;
            if (aggs.Count >= 2)
            {
                double accSl = LinSlope(accSeries);
                double rSl = LinSlope(reactSeries);
                string accV = Localization.Tr(accSl > 0.1 ? "变好" : (accSl < -0.1 ? "变差" : "持平"));
                string rV = Localization.Tr(rSl < -0.5 ? "变快(好)" : (rSl > 0.5 ? "变慢(差)" : "持平"));
                skillLine = Localization.Tr("命中率 {0:+0.0}%/周期（{1}）｜反应 {2:+0.0}ms/周期（{3}）", accSl, accV, rSl, rV);
            }
            else skillLine = Localization.Tr("命中率/反应：仅一个周期，样本不足");

            double meanB = 0; foreach (var a in aggs) meanB += a.Best; meanB /= aggs.Count;
            double varsum = 0; foreach (var a in aggs) { double d = a.Best - meanB; varsum += d * d; }
            double std = Math.Sqrt(varsum / aggs.Count);
            double cv = meanB != 0 ? std / meanB : 0;
            string stabLine = Localization.Tr("稳定度：最佳分变异系数 {0:F0}%（越低越稳）｜最新周期波动 ±{1}", cv * 100, (latest.Best - latest.Worst) / 2);
            return trendLine + "\n" + skillLine + "\n" + stabLine;
        }
    }
}
