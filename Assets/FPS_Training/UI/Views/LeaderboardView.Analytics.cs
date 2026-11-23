using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>LeaderboardView 的「统计分析」子面板（指标辅助 / 周期聚合 / 趋势斜率 / ISO 周计算）。从单体文件拆出的 partial，行为不变。</summary>
    public partial class LeaderboardView
    {
        /// <summary>当前周期相对「排序中下一周期」的优势量（>0 表示当前更好）。</summary>
        private double MetricGap(PeriodAgg cur, PeriodAgg nxt)
        {
            if (_metric == Metric.Accuracy) return (cur.AvgAccuracy - nxt.AvgAccuracy) * 100;
            if (_metric == Metric.Reaction) return nxt.AvgReaction - cur.AvgReaction; // 反应越低越好
            return cur.Best - nxt.Best;
        }

        private string FormatGap(double d)
        {
            if (_metric == Metric.Accuracy) return d.ToString("+0.0;-0.0");
            return d.ToString("+0;-#");
        }

        private string MetricMain(PeriodAgg a)
        {
            if (_metric == Metric.Accuracy) return Localization.Tr("命中 {0:F0}%", a.AvgAccuracy * 100);
            if (_metric == Metric.Reaction) return Localization.Tr("反应 {0:F0}ms", a.AvgReaction);
            return Localization.Tr("最佳 {0}", a.Best);
        }

        private string MetricSub(PeriodAgg a)
        {
            if (_metric == Metric.Accuracy) return Localization.Tr("最佳 {0} · 反应 {1:F0}ms · {2}局", a.Best, a.AvgReaction, a.Count);
            if (_metric == Metric.Reaction) return Localization.Tr("最佳 {0} · 命中 {1:F0}% · {2}局", a.Best, a.AvgAccuracy * 100, a.Count);
            return Localization.Tr("均 {0:F0} · 命中 {1:F0}% · {2}局", a.Avg, a.AvgAccuracy * 100, a.Count);
        }

        private string MaLabel()
        {
            if (_maWindow == MaWindow.W5) return "MA5";
            if (_maWindow == MaWindow.All) return "MA全";
            return "MA3";
        }

        /// <summary>一元线性回归斜率（y 对索引 0..n-1），即「每周期平均变化量」。</summary>
        private static double LinSlope(IReadOnlyList<double> ys)
        {
            int n = ys.Count;
            if (n < 2) return 0;
            double meanX = (n - 1) / 2.0;
            double sumY = 0; foreach (var y in ys) sumY += y;
            double meanY = sumY / n;
            double sxx = 0, sxy = 0;
            for (int i = 0; i < n; i++) { double dx = i - meanX; sxx += dx * dx; sxy += dx * (ys[i] - meanY); }
            return sxx > 0 ? sxy / sxx : 0;
        }

        /// <summary>按当前筛选把记录聚合为周期列表（按周期起点升序），并计算指定窗口的移动平均。</summary>
        private List<PeriodAgg> ComputePeriods()
        {
            var map = new SortedList<DateTime, PeriodAgg>();
            foreach (var r in _records)
            {
                DateTime key; string label;
                if (_filter == Filter.Day) { key = r.Timestamp.Date; label = key.ToString("MM-dd"); }
                else { var mon = IsoMonday(r.Timestamp); key = mon; label = $"W{IsoWeekNum(r.Timestamp)} {mon:MM-dd}~{mon.AddDays(6):MM-dd}"; }
                if (!map.TryGetValue(key, out var a)) { a = new PeriodAgg { Start = key, Label = label }; map[key] = a; }
                a.Records.Add(r);
            }

            var aggs = new List<PeriodAgg>();
            foreach (var kv in map)
            {
                var a = kv.Value;
                int best = int.MinValue, worst = int.MaxValue;
                float sum = 0, sumAcc = 0, sumReact = 0;
                foreach (var r in a.Records)
                {
                    if (r.Score > best) best = r.Score;
                    if (r.Score < worst) worst = r.Score;
                    sum += r.Score; sumAcc += r.Accuracy; sumReact += r.AvgReactionMs;
                }
                a.Best = best; a.Worst = worst;
                a.Avg = sum / a.Records.Count;
                a.AvgAccuracy = sumAcc / a.Records.Count;
                a.AvgReaction = sumReact / a.Records.Count;
                a.Count = a.Records.Count;
                aggs.Add(a);
            }

            int w = _maWindow == MaWindow.W5 ? 5 : (_maWindow == MaWindow.All ? aggs.Count : 3);
            for (int i = 0; i < aggs.Count; i++)
            {
                int s = Math.Max(0, i - w + 1);
                float sumMa = 0; int cnt = 0;
                for (int k = s; k <= i; k++) { sumMa += aggs[k].Best; cnt++; }
                aggs[i].Ma3 = cnt > 0 ? sumMa / cnt : 0;
            }
            return aggs;
        }

        // ===== 周期 / ISO 周工具 =====

        private static DateTime IsoMonday(DateTime dt)
        {
            int diff = (int)dt.DayOfWeek - (int)DayOfWeek.Monday;
            if (diff < 0) diff += 7;
            return dt.Date.AddDays(-diff);
        }

        private static int IsoWeekNum(DateTime dt)
        {
            int off = (int)DayOfWeek.Thursday - (int)dt.DayOfWeek;
            if (off > 3) off -= 7;
            if (off < -3) off += 7;
            var thursday = dt.AddDays(off);
            var jan1 = new DateTime(thursday.Year, 1, 1);
            return (int)((thursday - jan1).TotalDays) / 7 + 1;
        }
    }
}
