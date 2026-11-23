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
    /// <summary>
    /// 成绩统计视图（v4 合并自测评估页，2026-10-15 排版重排对齐设置页风格）：
    /// - 标题居中 + 顶部两个 Tab（成绩统计 / 自测评估），返回固定右下角
    /// - 成绩统计页：模式筛选行 + 列表（带表头）占左半屏，得分趋势（线性分数图）占右半屏等高，底部清空/导出
    /// - 自测评估页：雷达图（左）+ 维度行分数面板（中）+ 自测对比/诊断/操作（右）三栏排布
    /// 即「记录 + 测量 + 诊断」合一，彻底取消独立自测页的重复。
    ///
    /// 拆分说明（2026-10-17）：本文件仅保留字段声明、事件、以及 BuildUI/ShowTab/FilterRecords/清空 等编排逻辑；
    /// 其余方法组按职责拆到同类的 partial 文件，行为零变化：
    ///   StatsPanelView.List.cs     —— 列表渲染 / 模式筛选 / 清空 / 导出
    ///   StatsPanelView.Trend.cs    —— 趋势图绘制 / 悬停吸附 / 指标切换
    ///   StatsPanelView.SelfTest.cs —— 自测评估（雷达 / 维度行 / 诊断 / 处方）
    /// </summary>
    public partial class StatsPanelView : ViewBase, IStatsPanel
    {
        // 模式筛选按钮的 id（null = 全部）；与 SessionRecord.ModeId 取值对应
        private static readonly string[] FilterModeIds = { null, "static", "flick", "track", "longrange" };
        private static readonly string[] FilterLabels = { "全部", "静态", "甩枪", "跟枪", "长距离" };

        // 列表行内 ModeId → 可读标签（补充筛选行未覆盖的模式）
        private static readonly Dictionary<string, string> ModeLabels = new Dictionary<string, string>
        {
            { "static", "静态" }, { "flick", "甩枪" }, { "track", "跟枪" }, { "longrange", "长距离" },
            { "reflex", "反应" }, { "comprehensive", "综合" }, { "hostage", "人质" }
        };

        private RectTransform _listContent;
        private RectTransform _graphArea;
        private Text _emptyText;
        private Text _graphEmpty;
        // 趋势图悬停十字线 + 局信息浮层：持久元素（BuildUI 创建、默认隐藏），悬停数据点时显示
        private RectTransform _crossV, _crossH, _tipPanel;
        private Text _tipText;
        private Image _hoverDot;
        // 趋势图几何缓存（渲染时填充，Update 轮询鼠标用）：点的左下原点局部坐标 + 记录
        private float[] _dotX, _dotY;
        private SessionRecord[] _dotRecs;
        private bool _dotShown;
        private readonly List<GameObject> _rowObjects = new List<GameObject>();
        private readonly List<GameObject> _graphObjects = new List<GameObject>();
        private IDataExportService _exporter;
        private List<SessionRecord> _allRecords;   // BindRecords 的全量源数据（本地筛选基于它）
        private List<SessionRecord> _trendSource;  // BindTrend 的全量源数据
        // 趋势指标切换（M3）：0=得分（既有） 1=瞄准平滑度 2=平均角速度
        private int _trendMetric;
        private Text _graphTitle;
        private readonly List<Button> _metricBtns = new List<Button>();   // 与 _trendMetric 索引对应，用于选中高亮
        private ScrollRect _listScroll;            // 列表滚动容器（渲染后回顶用）
        private string _activeFilter;              // 当前筛选模式 id（null = 全部）
        private readonly List<Button> _filterButtons = new List<Button>();
        private Text _toastText;
        private Button _clearButton;
        private Text _clearLabel;
        private bool _clearArmed;

        // ===== 合并自测评估：雷达图 + 维度行 + 诊断 + 自测对比 + 操作 =====
        private RadarChart _radar;
        private RectTransform _dimPanel;
        private readonly List<GameObject> _dimObjects = new List<GameObject>();
        private Text _adviceText;
        private Text _selfTestSummary;
        private Button _recommendButton;
        private Text _recommendLabel;
        private Button _startButton;
        private string _recommendModeId;

        // 最近一次绑定数据缓存：语言切换触发 Rebuild 后 BuildUI 末尾自动重渲染，
        // 避免成绩页在切语言后变空白（数据只在 presenter 调 Bind 时到来）。
        // 注意 AssessmentReport/AssessmentAdvice 是 struct，用 bool 标记是否有数据。
        private AssessmentReport _lastReport;
        private bool _hasProfile;
        private SelfTestRecord _stCurrent, _stPrevious, _stBest;
        private int _stCount;
        private AssessmentAdvice _stAdvice;
        private bool _hasSelfTest;

        // ===== 性能（2026-10-18 用户反馈"点成绩中心反应慢"）=====
        // 症结：BindRecords/BindTrend 每次进页都全量重建——每局记录 = 列表 6 个 GO + 趋势 2 个 GO，
        // 几百局即几千个 Destroy+Instantiate 全挤在点击帧，且数据没变也照建。
        // 对策①指纹跳过：局数+最新局时间戳+筛选都没变 → 直接复用上次渲染（重复进出秒开）；
        // 记录只增/清零/导入，Count+最新时间戳足以判"没变"。对策②渲染上限（见 RenderRows/RenderTrend）。
        // Rebuild（切语言/导入）恢复路径在 BuildUI 末尾直接调 RenderRows/RenderTrend，不经过 Bind，不受指纹影响。
        private int _rowsFpCount = -1;
        private long _rowsFpStamp = -1;
        private string _rowsFpFilter;
        private int _trendFpCount = -1;
        private long _trendFpStamp = -1;
        private string _trendFpFilter;

        // ===== v4.1 Tab 分隔：成绩统计 / 自测评估 两个分页容器与按钮 =====
        private RectTransform _tabStats;
        private RectTransform _tabSelfTest;
        private Button _tabStatsBtn;
        private Button _tabSelfTestBtn;

        public event Action<string> OnModeFilterChanged;
        public event Action<string> OnOpenLeaderboard;
        public event Action OnBackRequested;
        public event Action OnClearRequested;
        public event Action OnStartSelfTest;
        public event Action<string> OnStartRecommended;

        protected override void BuildUI()
        {
            // Rebuild 会销毁 Root 下全部子节点后重走 BuildUI；累积 Add 的列表必须先清空，
            // 否则残留已销毁引用（同 SettingsPanelView 2026-10-14 的 MissingReferenceException 教训）。
            _filterButtons.Clear();
            ClearList();
            ClearGraph();
            ClearDims();

            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            // 顶部：标题居中，Tab 栏居中一排（对齐设置页：标题 y=370、Tab y=320）
            CreateText("Title", "成绩中心", 48, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(300, 60), new Vector2(0, 370), UITheme.TitleFont);
            _tabStatsBtn = CreateButton("TabStatsBtn", "成绩统计", 20, Root, new Vector2(180, 44),
                new Vector2(-96, 320), () => ShowTab(0));
            _tabSelfTestBtn = CreateButton("TabSelfTestBtn", "自测评估", 20, Root, new Vector2(180, 44),
                new Vector2(96, 320), () => ShowTab(1));
            AddToggleOutline(_tabStatsBtn, UITheme.Accent);
            AddToggleOutline(_tabSelfTestBtn, UITheme.Accent);

            // 返回：始终可见，右下角（与设置页一致）
            CreateButton("BtnBack", "返回", 22, Root, new Vector2(120, 44),
                new Vector2(620, -450), () => OnBackRequested?.Invoke());
            _toastText = CreateText("Toast", "", 18, UITheme.Success,
                TextAnchor.MiddleCenter, Root, new Vector2(520, 28), new Vector2(255, -450));

            // 两个 Tab 容器：全屏且与 Root 坐标空间一致，仅切换 active 实现分页（元素坐标无需改动）
            _tabStats = CreatePanel("TabStats", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f), null);
            _tabSelfTest = CreatePanel("TabSelfTest", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f), null);

            // ===== 成绩统计 Tab：筛选行 + 表头 + 列表 + 趋势 + 清空 / 导出 =====
            for (int i = 0; i < FilterLabels.Length; i++)
            {
                int idx = i;
                var fb = CreateButton($"Filter_{i}", Localization.Tr(FilterLabels[i]), 18, _tabStats, new Vector2(110, 36),
                    new Vector2(-244 + 122 * i, 272),
                    () => SetFilter(FilterModeIds[idx]));
                AddToggleOutline(fb, UITheme.Accent);
                _filterButtons.Add(fb);
            }
            UpdateFilterVisuals();

            // 列表表头：与行内单元格同一套横向偏移（列表中心 x = -480，宽 845）
            var headerRt = CreatePanel("ListHeader", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(845, 26), new Vector2(0.5f, 0.5f), null);
            headerRt.transform.SetParent(_tabStats, false);
            headerRt.anchoredPosition = new Vector2(-480, 236);
            CreateText("HMode", "模式", 16, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                headerRt, new Vector2(140, 26), new Vector2(-330, 0));
            CreateText("HScore", "得分", 16, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                headerRt, new Vector2(100, 26), new Vector2(-160, 0));
            CreateText("HAcc", "命中率", 16, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                headerRt, new Vector2(90, 26), new Vector2(-30, 0));
            CreateText("HReact", "反应", 16, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                headerRt, new Vector2(110, 26), new Vector2(110, 0));
            CreateText("HTime", "时间", 16, UITheme.TextSecondary, TextAnchor.MiddleRight,
                headerRt, new Vector2(160, 26), new Vector2(330, 0));

            // 成绩列表（ScrollView）：左半屏，与趋势图同一条水平带
            var scrollRt = CreatePanel("ScrollView", new Vector2(0, 0), new Vector2(0.5f, 0.85f),
                Vector2.zero, new Vector2(0, 0), UITheme.PanelBg);
            scrollRt.transform.SetParent(_tabStats, false);
            scrollRt.anchorMin = new Vector2(0.03f, 0.115f);
            scrollRt.anchorMax = new Vector2(0.47f, 0.70f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;

            var scrollRect = scrollRt.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            _listScroll = scrollRect;

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(scrollRt, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = Vector2.zero;
            var vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0);
            // 用 RectMask2D（纯几何裁剪）而非 Mask（模板缓冲）：Linux/OpenGL 下 stencil 写入
            // 失败时 Mask 会把其下所有子元素整体裁掉——表现为"列表数据都在但整块空白"
            // （表头/趋势图在 Mask 外所以正常）。2026-10-14 成绩列表空白实锤。
            viewport.AddComponent<RectMask2D>();
            scrollRect.viewport = vpRt;

            _listContent = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            _listContent.SetParent(vpRt, false);
            _listContent.anchorMin = new Vector2(0, 1);
            _listContent.anchorMax = new Vector2(1, 1);
            _listContent.pivot = new Vector2(0.5f, 1);
            _listContent.sizeDelta = new Vector2(0, 100);
            scrollRect.content = _listContent;

            _emptyText = CreateText("Empty", "暂无训练记录", 24, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _listContent, new Vector2(400, 40), new Vector2(0, -50));

            // 趋势图区域（右半屏，与列表等高）：线性分数图
            _graphArea = CreatePanel("GraphArea", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            _graphArea.transform.SetParent(_tabStats, false);
            _graphArea.anchorMin = new Vector2(0.52f, 0.115f);
            _graphArea.anchorMax = new Vector2(0.97f, 0.70f);
            _graphArea.offsetMin = Vector2.zero;
            _graphArea.offsetMax = Vector2.zero;
            // 图表标题钉在区域左上角（锚点覆盖，避免区域尺寸变化后落进图中间）；
            // 切换指标时由 UpdateTrendTitle 更新（默认得分趋势）
            _graphTitle = CreateText("GraphTitle", "得分趋势（线性分数）", 20, UITheme.TextSecondary,
                TextAnchor.UpperLeft, _graphArea, new Vector2(320, 28), Vector2.zero);
            var gtRt = _graphTitle.rectTransform;
            gtRt.anchorMin = new Vector2(0, 1);
            gtRt.anchorMax = new Vector2(0, 1);
            gtRt.pivot = new Vector2(0, 1);
            gtRt.anchoredPosition = new Vector2(16, -10);
            // 指标切换按钮组（M3）：钉在趋势区右上角，横排 得分 | 平滑度 | 角速度
            string[] metricKeys = { "得分", "平滑度", "角速度" };
            _metricBtns.Clear();
            for (int i = 0; i < metricKeys.Length; i++)
            {
                int idx = i;   // 闭包捕获
                var mb = CreateButton($"Metric_{i}", metricKeys[i], 15, _graphArea,
                    new Vector2(88, 30), new Vector2(-16 - (metricKeys.Length - 1 - i) * 96, -10),
                    () => OnTrendMetricClicked(idx));
                var mrt = mb.GetComponent<RectTransform>();
                mrt.anchorMin = new Vector2(1, 1);
                mrt.anchorMax = new Vector2(1, 1);
                mrt.pivot = new Vector2(1, 1);
                _metricBtns.Add(mb);
            }
            UpdateTrendMetricButtons();
            _graphEmpty = CreateText("GraphEmpty", "记录不足，暂无趋势", 20, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _graphArea, new Vector2(400, 40), new Vector2(0, -20));

            // 悬停十字线（横/纵）+ 高亮块 + 局信息浮层：坐标以区域左下角为原点，与数据点一致；
            // 一律不接收射线（不挡数据点命中框），浮层显示时置顶
            _crossV = CreateOverlayLine();
            _crossH = CreateOverlayLine();
            var hoverGo = new GameObject("HoverDot", typeof(RectTransform));
            hoverGo.transform.SetParent(_graphArea, false);
            var hrt = hoverGo.GetComponent<RectTransform>();
            hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.zero; hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = new Vector2(14, 14);
            _hoverDot = hoverGo.AddComponent<Image>();
            _hoverDot.color = UITheme.Highlight;
            _hoverDot.raycastTarget = false;
            hoverGo.SetActive(false);
            _tipPanel = CreatePanel("GraphTip", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(320, 70), new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0.85f));
            _tipPanel.transform.SetParent(_graphArea, false);
            var tipImg = _tipPanel.GetComponent<Image>();
            if (tipImg != null) tipImg.raycastTarget = false;
            _tipText = CreateText("TipText", "", 15, UITheme.TextPrimary,
                TextAnchor.UpperLeft, _tipPanel, new Vector2(300, 60), Vector2.zero);
            _tipText.raycastTarget = false;
            _tipPanel.gameObject.SetActive(false);

            // 底部操作（本页）：清空靠左，导出居其右，排行榜随后（带当前模式筛选进入）；
            // 返回在 Root 右下角
            _clearButton = CreateButton("BtnClear", "清空历史记录", 18, _tabStats, new Vector2(180, 40),
                new Vector2(-620, -450), OnClearClicked);
            _clearLabel = _clearButton != null ? _clearButton.GetComponentInChildren<Text>() : null;
            CreateButton("BtnExportCsv", "导出 CSV", 18, _tabStats, new Vector2(150, 40),
                new Vector2(-430, -450), () => ExportData("csv"));
            CreateButton("BtnExportJson", "导出 JSON", 18, _tabStats, new Vector2(150, 40),
                new Vector2(-260, -450), () => ExportData("json"));
            CreateButton("BtnLeaderboard", "排行榜", 18, _tabStats, new Vector2(150, 40),
                new Vector2(-90, -450), () => OnOpenLeaderboard?.Invoke(_activeFilter));

            // ===== 自测评估 Tab：三栏（雷达 | 维度面板 | 对比/诊断/操作） =====
            CreateText("RadarTitle", "维度分数（多角图）", 18, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _tabSelfTest, new Vector2(280, 24), new Vector2(-540, 190));
            var radarGo = new GameObject("Radar", typeof(RectTransform));
            radarGo.transform.SetParent(_tabSelfTest, false);
            var radarRt = radarGo.GetComponent<RectTransform>();
            radarRt.anchorMin = new Vector2(0.5f, 0.5f);
            radarRt.anchorMax = new Vector2(0.5f, 0.5f);
            radarRt.pivot = new Vector2(0.5f, 0.5f);
            radarRt.sizeDelta = new Vector2(300, 300);
            radarRt.anchoredPosition = new Vector2(-540, -30);
            radarGo.AddComponent<CanvasRenderer>();
            _radar = radarGo.AddComponent<RadarChart>();

            // 维度分数面板：340x340 装得下 6 行维度（反应/准确/稳定/综合/连击/效率），可扩展
            _dimPanel = CreatePanel("DimPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(340, 340), new Vector2(0.5f, 0.5f), UITheme.PanelBg);
            _dimPanel.transform.SetParent(_tabSelfTest, false);
            _dimPanel.anchoredPosition = new Vector2(-160, -30);

            // 自测对比 + 诊断：右栏，宽 640 足够单行放下最长文案
            _selfTestSummary = CreateText("SelfTestSummary", "", 18, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _tabSelfTest, new Vector2(640, 56), new Vector2(400, 90));
            _adviceText = CreateText("Advice", "", 17, UITheme.Highlight,
                TextAnchor.MiddleCenter, _tabSelfTest, new Vector2(640, 76), new Vector2(400, 0));

            // 操作按钮：与诊断文案同处右栏，"去练"按钮加宽到 260 容纳最长处方名（如 去练【瞬现反应靶】）
            _startButton = CreateButton("BtnStartSelfTest", "开始自测", 20, _tabSelfTest, new Vector2(200, 48),
                new Vector2(250, -130), () => OnStartSelfTest?.Invoke());
            _recommendButton = CreateButton("BtnRecommend", "去练【推荐】", 20, _tabSelfTest, new Vector2(260, 48),
                new Vector2(530, -130), () =>
                {
                    if (!string.IsNullOrEmpty(_recommendModeId)) OnStartRecommended?.Invoke(_recommendModeId);
                });
            _recommendLabel = _recommendButton != null ? _recommendButton.GetComponentInChildren<Text>() : null;
            if (_recommendButton != null) _recommendButton.gameObject.SetActive(false);

            // ===== Rebuild（切语言/导入）后用缓存数据自恢复，避免成绩页空白 =====
            if (_allRecords != null) { RenderRows(); RenderTrend(); }
            if (_hasProfile) RenderProfile(_lastReport);
            if (_hasSelfTest) BindSelfTest(_stCurrent, _stPrevious, _stBest, _stCount, _stAdvice);

            ShowTab(0);
        }

        /// <summary>
        /// 切换成绩中心分页：0=成绩统计（列表/趋势/清空/导出），1=自测评估（雷达/维度/诊断/开始自测）。
        /// 容器全屏且与 Root 坐标空间一致，仅切换 active，元素坐标无需改动。
        /// </summary>
        private void ShowTab(int idx)
        {
            if (_tabStats != null) _tabStats.gameObject.SetActive(idx == 0);
            if (_tabSelfTest != null) _tabSelfTest.gameObject.SetActive(idx == 1);
            var sel = new Color(0.20f, 0.45f, 0.70f, 1f);
            ApplyToggleVisual(_tabStatsBtn, idx == 0, sel, UITheme.ButtonBg);
            ApplyToggleVisual(_tabSelfTestBtn, idx == 1, sel, UITheme.ButtonBg);
        }

        /// <summary>本地筛选：按当前模式过滤源数据（列表与趋势共用）。</summary>
        private List<SessionRecord> FilterRecords(IReadOnlyList<SessionRecord> src)
        {
            var res = new List<SessionRecord>();
            if (src == null) return res;
            for (int i = 0; i < src.Count; i++)
            {
                if (string.IsNullOrEmpty(_activeFilter) || src[i].ModeId == _activeFilter)
                    res.Add(src[i]);
            }
            return res;
        }

        private void ClearList()
        {
            foreach (var go in _rowObjects) if (go != null) Destroy(go);
            _rowObjects.Clear();
        }

        private void ClearGraph()
        {
            foreach (var go in _graphObjects) if (go != null) Destroy(go);
            _graphObjects.Clear();
            _dotX = null; _dotY = null; _dotRecs = null;   // 几何缓存随之失效，防悬停引用旧点
        }

        private void ClearDims()
        {
            foreach (var go in _dimObjects) if (go != null) Destroy(go);
            _dimObjects.Clear();
        }
    }
}
