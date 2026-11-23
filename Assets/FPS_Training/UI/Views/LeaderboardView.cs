using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 本地排行榜：按「总榜 / 按日 / 按周」筛选，并支持：
    /// - 主排序切换（最佳分 / 命中率 / 反应时间）：周期行按所选指标排名并作为主显示（反应越低越靠前）。
    /// - MA 窗口可调（MA3 / MA5 / MA全）：最佳分的移动平均平滑窗口，抗单局运气噪声。
    /// 周期聚合给出最佳 / 均值 / 命中率 / 局数、移动平均与相对相邻周期的箭头；顶部总结给三类趋势
    /// （得分 / 命中率 / 反应）的线性回归斜率（全量 + 近 6 周期）与稳定度（变异系数 CV）。
    /// 禁联网，仅本地记录。
    ///
    /// 拆分说明（2026-10-17）：主文件仅保留字段、枚举、内部模型（RowModel/PeriodAgg）、BuildUI 与
    /// 筛选/排序/MA 编排；其余职责拆到同类的 partial（行为不变）：
    ///   LeaderboardView.Render.cs     —— 周期行构建 + 列表重建 + 顶部总结渲染
    ///   LeaderboardView.Analytics.cs  —— 指标辅助 / 周期聚合 / 趋势斜率 / ISO 周计算
    /// </summary>
    public partial class LeaderboardView : ViewBase, ILeaderboardView
    {
        private enum Filter { All, Day, Week }
        private enum Metric { Best, Accuracy, Reaction }
        private enum MaWindow { W3, W5, All }

        private Text _title;
        private Text _summaryText;
        private RectTransform _listContent;   // 滚动内容容器（周期行挂这里）
        private Text _emptyText;
        private Button _btnAll, _btnDay, _btnWeek;
        private Button _btnSortBest, _btnSortAcc, _btnSortReact;
        private Button _btnMa3, _btnMa5, _btnMaAll;
        private Filter _filter = Filter.Day;
        private Metric _metric = Metric.Best;
        private MaWindow _maWindow = MaWindow.W3;
        private string _modeId;
        private IReadOnlyList<SessionRecord> _records;

        // ModeId → 可读标签（与 StatsPanelView.ModeLabels 一致；显示时经 Tr 翻译）
        private static readonly Dictionary<string, string> ModeLabels = new Dictionary<string, string>
        {
            { "static", "静态" }, { "flick", "甩枪" }, { "track", "跟枪" }, { "longrange", "长距离" },
            { "reflex", "反应" }, { "comprehensive", "综合" }, { "hostage", "人质" }
        };

        private static string ModeLabel(string modeId)
            => ModeLabels.TryGetValue(modeId, out var l) ? Localization.Tr(l) : modeId;

        public event Action OnBackRequested;

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            _title = CreateText("Title", "本地排行榜", 40, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(900, 60), new Vector2(0, 450));

            // 一级筛选：总榜 / 按日 / 按周
            _btnAll = CreateButton("BtnAll", "总榜", 20, Root, new Vector2(130, 42), new Vector2(-150, 408),
                () => SetFilter(Filter.All));
            _btnDay = CreateButton("BtnDay", "按日", 20, Root, new Vector2(130, 42), new Vector2(0, 408),
                () => SetFilter(Filter.Day));
            _btnWeek = CreateButton("BtnWeek", "按周", 20, Root, new Vector2(130, 42), new Vector2(150, 408),
                () => SetFilter(Filter.Week));
            AddToggleOutline(_btnAll, UITheme.Accent);
            AddToggleOutline(_btnDay, UITheme.Accent);
            AddToggleOutline(_btnWeek, UITheme.Accent);

            // 二级控件：排序依据 + MA 窗口
            CreateText("LblSort", "排序", 16, UITheme.TextSecondary, TextAnchor.MiddleCenter, Root,
                new Vector2(60, 30), new Vector2(-330, 360));
            _btnSortBest = CreateButton("BtnSortBest", "最佳", 18, Root, new Vector2(90, 36), new Vector2(-250, 360),
                () => SetMetric(Metric.Best));
            _btnSortAcc = CreateButton("BtnSortAcc", "命中率", 18, Root, new Vector2(100, 36), new Vector2(-150, 360),
                () => SetMetric(Metric.Accuracy));
            _btnSortReact = CreateButton("BtnSortReact", "反应", 18, Root, new Vector2(90, 36), new Vector2(-40, 360),
                () => SetMetric(Metric.Reaction));
            AddToggleOutline(_btnSortBest, UITheme.Highlight);
            AddToggleOutline(_btnSortAcc, UITheme.Highlight);
            AddToggleOutline(_btnSortReact, UITheme.Highlight);

            CreateText("LblMa", "平滑", 16, UITheme.TextSecondary, TextAnchor.MiddleCenter, Root,
                new Vector2(50, 30), new Vector2(110, 360));
            _btnMa3 = CreateButton("BtnMa3", "MA3", 18, Root, new Vector2(70, 36), new Vector2(180, 360),
                () => SetMaWindow(MaWindow.W3));
            _btnMa5 = CreateButton("BtnMa5", "MA5", 18, Root, new Vector2(70, 36), new Vector2(255, 360),
                () => SetMaWindow(MaWindow.W5));
            _btnMaAll = CreateButton("BtnMaAll", "全", 18, Root, new Vector2(70, 36), new Vector2(330, 360),
                () => SetMaWindow(MaWindow.All));
            AddToggleOutline(_btnMa3, UITheme.Highlight);
            AddToggleOutline(_btnMa5, UITheme.Highlight);
            AddToggleOutline(_btnMaAll, UITheme.Highlight);

            _summaryText = CreateText("Summary", "", 17, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(900, 80), new Vector2(0, 300));

            // 滚动列表区域（周期行可能很多，需可滚动）
            var scrollRt = CreatePanel("ListScroll", new Vector2(0.06f, 0.10f), new Vector2(0.94f, 0.66f),
                new Vector2(0.5f, 0.5f), Vector2.zero, UITheme.PanelBg);
            var scrollRect = scrollRt.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(scrollRt, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero; vpRt.offsetMax = Vector2.zero;
            var vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0);
            // 用 RectMask2D（纯几何裁剪）而非 Mask（模板缓冲）：Linux/OpenGL 下 stencil 写入会失败，
            // 把其下所有子元素整体裁掉，表现为列表整块空白（与 StatsPanelView 成绩列表处理一致）。
            viewport.AddComponent<RectMask2D>();
            scrollRect.viewport = vpRt;

            _listContent = new GameObject("ListContent", typeof(RectTransform)).GetComponent<RectTransform>();
            _listContent.SetParent(vpRt, false);
            _listContent.anchorMin = new Vector2(0, 1);
            _listContent.anchorMax = new Vector2(1, 1);
            _listContent.pivot = new Vector2(0.5f, 1);
            _listContent.sizeDelta = new Vector2(0, 100);
            scrollRect.content = _listContent;

            _emptyText = CreateText("Empty", "暂无记录", 24, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _listContent, new Vector2(400, 40), new Vector2(0, -50));
            _emptyText.gameObject.SetActive(false);

            CreateButton("BtnBack", "返回", 22, Root, new Vector2(160, 50),
                new Vector2(0, -490), () => OnBackRequested?.Invoke());

            RefreshVisual();
            _Render();
        }

        public void BindLeaderboard(string modeId, IReadOnlyList<SessionRecord> records)
        {
            _modeId = modeId;
            _records = records;
            if (_title != null) _title.text = Localization.Tr("本地排行榜 · {0}", ModeLabel(modeId));
            _Render();
        }

        private void SetFilter(Filter f) { _filter = f; RefreshVisual(); _Render(); }
        private void SetMetric(Metric m) { _metric = m; RefreshVisual(); _Render(); }
        private void SetMaWindow(MaWindow w) { _maWindow = w; RefreshVisual(); _Render(); }

        private void RefreshVisual()
        {
            ApplyToggleVisual(_btnAll, _filter == Filter.All, UITheme.Accent, UITheme.ButtonBg);
            ApplyToggleVisual(_btnDay, _filter == Filter.Day, UITheme.Accent, UITheme.ButtonBg);
            ApplyToggleVisual(_btnWeek, _filter == Filter.Week, UITheme.Accent, UITheme.ButtonBg);
            ApplyToggleVisual(_btnSortBest, _metric == Metric.Best, UITheme.Highlight, UITheme.ButtonBg);
            ApplyToggleVisual(_btnSortAcc, _metric == Metric.Accuracy, UITheme.Highlight, UITheme.ButtonBg);
            ApplyToggleVisual(_btnSortReact, _metric == Metric.Reaction, UITheme.Highlight, UITheme.ButtonBg);
            ApplyToggleVisual(_btnMa3, _maWindow == MaWindow.W3, UITheme.Highlight, UITheme.ButtonBg);
            ApplyToggleVisual(_btnMa5, _maWindow == MaWindow.W5, UITheme.Highlight, UITheme.ButtonBg);
            ApplyToggleVisual(_btnMaAll, _maWindow == MaWindow.All, UITheme.Highlight, UITheme.ButtonBg);
        }

        // ===== 内部模型 =====

        private class RowModel
        {
            public string Label;
            public string MainValue;
            public string SubValue;
            public string Ma3Text;
            public string Trend;
            public Color TrendColor;
        }

        private class PeriodAgg
        {
            public DateTime Start;
            public string Label;
            public List<SessionRecord> Records = new List<SessionRecord>();
            public int Best;
            public int Worst;
            public float Avg;
            public float AvgAccuracy;   // 0~1
            public float AvgReaction;  // ms
            public int Count;
            public float Ma3;
        }
    }
}
