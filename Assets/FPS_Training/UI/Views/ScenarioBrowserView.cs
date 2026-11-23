using System;
using System.Collections.Generic;
using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 训练场景浏览器：列出任务库、按技能分类筛选、查看个人 PB、启动训练。
    ///
    /// 列表改由 ScrollRect + VerticalLayoutGroup 承载（2026-10-12 真机走查修复）：
    /// 原实现把卡片按固定 100px 行距直接铺在固定高（820）的容器里且不可滚动，
    /// 任务一多（现 10 条）末尾卡片就会溢出容器、压在"返回主菜单"按钮与屏幕外，
    /// 表现为"底部卡片显示不全 / 与下方元素堆在一起"。
    /// </summary>
    public partial class ScenarioBrowserView : ViewBase, IScenarioBrowserView
    {
        private const float CardHeight = 92f;
        private const float CardSpacing = 8f;
        private const float ListWidth = 620f;
        private const float DetailWidth = 560f;
        // 800（原 740）：详情面板下半区要容纳 人质行+地图行+开始/排行+背包标题+3 行道具，
        // 740 时最后一行道具会探出面板底边、血包行悬空（2026-10-22 排版修正）。
        // 上限核算：筛选按钮底边 377、面板顶 360；返回按钮顶 -465、面板底 -440，均留 17/25px 间距。
        private const float PanelHeight = 800f;
        /// <summary>选中态强调色（比常态的 UITheme.ButtonBg 亮得多，且配描边）。</summary>
        private static readonly Color SelectedBlue = new Color(0.20f, 0.45f, 0.70f, 1f);

        private IReadOnlyList<TrainingScenario> _scenarios;
        private ISessionRepository _repo;
        private GameSettings _settings;
        private ScenarioCategory? _filter;
        private int _filterIndex;
        private RectTransform _listPanel;
        private RectTransform _content;      // 滚动内容（VerticalLayoutGroup + ContentSizeFitter）
        private ScrollRect _scroll;
        private TrainingScenario _selected;
        private Text _detailTitle;
        private Text _detailDesc;
        private Text _detailMeta;
        private Text _detailPb;
        private RectTransform _detailPanel;   // 详情面板（BuildLoadoutUi / 地图下拉挂其下）
        private Text _detailPlayLabel;
        private Text _emptyHint;
        private RectTransform _hostageRow;   // 劫匪人数步进行（仅人质场景显示，2026-10-20）
        private Text _hostageCountText;
        private readonly List<Button> _filterButtons = new List<Button>();
        private readonly List<CardRef> _cards = new List<CardRef>();

        /// <summary>卡片引用：选中态需要同时改底色、文字色与描边，必须留存句柄。</summary>
        private class CardRef
        {
            public TrainingScenario Scenario;
            public Button Btn;
            public Text Name;
        }

        public event Action<TrainingScenario> OnPlayScenario;
        public event Action<string> OnOpenLeaderboard;
        public event Action OnBackRequested;
        public event Action OnScenarioSettingsChanged;

        public void BindSettings(GameSettings settings)
        {
            _settings = settings;
            RefreshHostageLabel();
        }

        /// <summary>当前劫匪人数显示值：设置覆盖优先，否则场景默认（GoalValue），再兜底 3。</summary>
        private int HostageCurrentValue()
        {
            if (_settings != null && _settings.HostageTerroristCount > 0) return _settings.HostageTerroristCount;
            if (_selected != null && _selected.GoalValue > 0f) return Mathf.RoundToInt(_selected.GoalValue);
            return 3;
        }

        private void RefreshHostageLabel()
        {
            if (_hostageCountText != null) _hostageCountText.text = HostageCurrentValue().ToString();
        }

        /// <summary>±步进：钳到 [1, 场景TargetCount−1]（无辜者 ≥1），写设置并通知宿主持久化。</summary>
        private void NudgeHostage(int delta)
        {
            if (_selected == null || _selected.ModeId != "hostage") return;
            int max = Mathf.Max(1, (_selected.TargetCount > 0 ? _selected.TargetCount : 15) - 1);
            int v = Mathf.Clamp(HostageCurrentValue() + delta, 1, max);
            if (_settings != null && _settings.HostageTerroristCount != v)
            {
                _settings.HostageTerroristCount = v;
                OnScenarioSettingsChanged?.Invoke();
            }
            RefreshHostageLabel();
        }

        protected override void BuildUI()
        {
            // 累积 Add 列表先清空：Rebuild（语言切换）后残留已销毁按钮引用，
            // BuildUI 末尾 SetFilter(0) → ApplyFilterVisuals 遍历即崩（同 2026-10-14 教训）
            _filterButtons.Clear();
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            CreateText("Title", Localization.Tr("训练库"), 44, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(500, 60), new Vector2(0, 470), UITheme.TitleFont);

            // 分类筛选按钮：整体居中（原来从 -460 起排，右半边空着、跟左侧列表错位）
            // 2026-10-20：补上"综合战术"——此前 5 个筛选按钮缺它，
            // 导致 3 张新图对应的综合场景只能挤在"全部"里，按分类永远点不到。
            // 枚举顺序 Click/Flick/Track/Micro/Comprehensive 与按钮顺序一一对应（idx-1）。
            string[] labels = { Localization.Tr("全部"), Localization.Tr("点击定位"), Localization.Tr("快速甩枪"), Localization.Tr("跟枪"), Localization.Tr("微操"), Localization.Tr("综合战术") };
            const float fw = 168f, fspacing = 178f;
            float fx = -(labels.Length - 1) * fspacing * 0.5f;
            for (int i = 0; i < labels.Length; i++)
            {
                var idx = i;
                var btn = CreateButton("Filter_" + i, labels[i], 20, Root, new Vector2(fw, 46),
                    new Vector2(fx + fspacing * idx, 400), () => SetFilter(idx));
                AddToggleOutline(btn, UITheme.Accent);
                _filterButtons.Add(btn);
            }

            // 列表容器（左）：内部再建 Viewport + Content 做滚动
            _listPanel = CreatePanel("ListPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(ListWidth, PanelHeight), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
            _listPanel.anchoredPosition = new Vector2(-(ListWidth * 0.5f - 10f), -40f);
            BuildScrollList(_listPanel);

            // 空列表提示（列表为空时才显示）
            _emptyHint = CreateText("EmptyHint", Localization.Tr("该分类下暂无训练任务"), 20, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, _listPanel, new Vector2(ListWidth - 40, 32), Vector2.zero);
            _emptyHint.gameObject.SetActive(false);

            // 详情面板（右）
            var detail = CreatePanel("Detail", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(DetailWidth, PanelHeight), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
            detail.anchoredPosition = new Vector2(DetailWidth * 0.5f + 10f, -40f);
            _detailPanel = detail;   // 供 BuildLoadoutUi / BuildMapDropdownUi 挂载子元素
            _detailTitle = CreateText("DetailTitle", Localization.Tr("选择一个训练"), 28, UITheme.Accent,
                TextAnchor.MiddleCenter, detail, new Vector2(DetailWidth - 40, 50), new Vector2(0, 330));
            // 盒高 110：文字 UpperCenter 从顶 295 往下排，按最长 4 行描述（100px）预留，
            // 下方 meta 顶 205 与 4 行文字底 195 仍留 10px（2026-10-22 二次排版：信息区上移收紧）
            _detailDesc = CreateText("DetailDesc", Localization.Tr("点击左侧任务查看说明。"), 20, UITheme.TextPrimary,
                TextAnchor.UpperCenter, detail, new Vector2(DetailWidth - 60, 110), new Vector2(0, 240));
            _detailMeta = CreateText("DetailMeta", "", 18, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, detail, new Vector2(DetailWidth - 40, 40), new Vector2(0, 185));
            _detailPb = CreateText("DetailPb", "", 20, UITheme.Success,
                TextAnchor.MiddleCenter, detail, new Vector2(DetailWidth - 40, 36), new Vector2(0, 137));
            // 劫匪人数步进行（2026-10-20 用户需求）：仅人质模式场景显示，± 写 GameSettings 并触发持久化。
            // HostageRescueMode 口径：匪徒数 = EndRule.GoalValue、无辜者 = TargetCount − 匪徒数，
            // 上限按场景 TargetCount−1 钳制保证无辜者 ≥1。开局生效点在 TrainingFlowController.ScenarioToConfig。
            // 2026-10-22：必须显式挂进详情面板——CreatePanel 默认挂 Root，此前整行摆到屏幕中心、
            // 选人质场景时叠在左侧列表上（与地图行同源 bug）。
            _hostageRow = CreatePanel("HostageRow", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(DetailWidth - 40, 44), new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0f));
            _hostageRow.SetParent(detail, false);
            _hostageRow.anchoredPosition = new Vector2(0f, 89f);
            CreateText("HostageLabel", Localization.Tr("劫匪人数"), 20, UITheme.TextPrimary,
                TextAnchor.MiddleLeft, _hostageRow, new Vector2(170, 30), new Vector2(-165, 0));
            CreateButton("HostageMinus", "−", 24, _hostageRow, new Vector2(44, 44),
                new Vector2(115f, 0f), () => NudgeHostage(-1));
            _hostageCountText = CreateText("HostageCount", "3", 22, UITheme.Accent,
                TextAnchor.MiddleCenter, _hostageRow, new Vector2(70, 30), new Vector2(50f, 0f));
            CreateButton("HostagePlus", "+", 24, _hostageRow, new Vector2(44, 44),
                new Vector2(165f, 0f), () => NudgeHostage(1));
            _hostageRow.gameObject.SetActive(false);
            // 未选中任务时必须给出反馈：此前是静默 return，玩家点"开始训练"毫无反应，
            // 与"按钮失效"完全无法区分（真机上最容易被当成 bug 报上来）。
            // 2026-10-22 二次排版：开始训练/本地排行按用户标注下移到面板底部（背包区块之下），主操作沉底
            var playBtn = CreateButton("DetailPlay", Localization.Tr("开始训练"), 24, detail, new Vector2(240, 56),
                new Vector2(0, -284), () =>
                {
                    if (_selected != null) { OnPlayScenario?.Invoke(ScenarioWithMapOverride(_selected)); return; }
                    if (_detailDesc != null) _detailDesc.text = Localization.Tr("请先在左侧点选一个训练任务");
                });
            _detailPlayLabel = playBtn != null ? playBtn.GetComponentInChildren<Text>() : null;
            CreateButton("DetailRank", Localization.Tr("本地排行"), 22, detail, new Vector2(240, 50),
                new Vector2(0, -362), () => { if (_selected != null) OnOpenLeaderboard?.Invoke(_selected.ModeId); });

            // 返回
            CreateButton("BtnBack", Localization.Tr("返回主菜单"), 22, Root, new Vector2(180, 50),
                new Vector2(0, -490), () => OnBackRequested?.Invoke());

            // 2026-10-20：地图选择下拉（不同模式各自可选地图）。
            // 必须在 _detailPanel 赋值之后建——地图行显式挂在详情面板下，
            // 且 UpdateDetail 会反向刷新它的显示文案。
            BuildMapDropdownUi();
            BuildLoadoutUi();

            SetFilter(0);
        }

        /// <summary>
        /// 在面板内搭建 ScrollRect：Viewport(RectMask2D 裁剪) + Content(VerticalLayoutGroup + ContentSizeFitter)。
        /// Content 高度由布局自动撑开，任务再多也不会溢出面板，滚轮即可翻到末尾。
        /// </summary>
        private void BuildScrollList(RectTransform panel)
        {
            var viewportGo = new GameObject("Viewport", typeof(RectTransform));
            var viewport = viewportGo.GetComponent<RectTransform>();
            viewport.SetParent(panel, false);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(8f, 8f);
            viewport.offsetMax = new Vector2(-8f, -8f);
            viewportGo.AddComponent<RectMask2D>();   // 裁剪只需 RectMask2D，不必额外 Graphic

            var contentGo = new GameObject("Content", typeof(RectTransform));
            _content = contentGo.GetComponent<RectTransform>();
            _content.SetParent(viewport, false);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = Vector2.zero;
            _content.offsetMax = Vector2.zero;
            _content.sizeDelta = Vector2.zero;

            var layout = contentGo.AddComponent<VerticalLayoutGroup>();
            layout.spacing = CardSpacing;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;

            var fitter = contentGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scroll = panel.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 45f;
            _scroll.inertia = false;
        }

        public void BindScenarios(IReadOnlyList<TrainingScenario> scenarios, ISessionRepository repo)
        {
            _scenarios = scenarios;
            _repo = repo;
            RenderList();
        }

        private void SetFilter(int idx)
        {
            _filterIndex = idx;
            _filter = idx == 0 ? (ScenarioCategory?)null : (ScenarioCategory)(idx - 1);
            RenderList();
        }

        private void RenderList()
        {
            if (_content == null) return;
            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                var child = _content.GetChild(i);
                child.SetParent(null);   // 先脱离布局，避免销毁当帧仍参与排版
                Destroy(child.gameObject);
            }
            _cards.Clear();
            ApplyFilterVisuals();

            PopulateCards();
            ApplySelectionVisuals();
            UpdateDetail();

            // 切筛选后回到列表顶部
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>按当前筛选铺卡片（行高由布局组按 LayoutElement 自动排，不再手算行距）。</summary>
        private void PopulateCards()
        {
            TrainingScenario first = null;
            int idx = 0;
            if (_scenarios != null)
            {
                foreach (var sc in _scenarios)
                {
                    if (_filter.HasValue && sc.Category != _filter.Value) continue;
                    if (first == null) first = sc;
                    BuildCard(sc, idx++);
                }
            }
            if (_emptyHint != null) _emptyHint.gameObject.SetActive(idx == 0);
            // 默认选中第一项（含切筛选后）：右侧"开始训练"依赖 _selected，
            // 不预选则玩家进来直接点"开始训练"什么都不会发生。
            if (first != null && (_selected == null || !MatchesFilter(_selected))) _selected = first;
            if (_emptyHint != null && _emptyHint.gameObject.activeSelf) _selected = null;
        }

        private bool MatchesFilter(TrainingScenario sc)
            => !_filter.HasValue || sc.Category == _filter.Value;

        private void BuildCard(TrainingScenario sc, int idx)
        {
            var card = CreateButton("Card_" + idx, "", 1, _content, new Vector2(0, CardHeight), Vector2.zero,
                () => SelectScenario(sc));
            if (card == null) return;
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.minHeight = CardHeight;
            le.preferredHeight = CardHeight;
            var outline = AddToggleOutline(card, UITheme.Accent);

            var name = CreateText("Name_" + idx, sc.DisplayName, 24, UITheme.Accent,
                TextAnchor.MiddleLeft, card.GetComponent<RectTransform>(), new Vector2(320, 32), new Vector2(-95, 18));
            CreateText("Cat_" + idx,
                $"{Localization.Tr(TrainingScenario.CategoryLabel(sc.Category))} · {Localization.Tr("难度")}{sc.Difficulty}",
                16, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, card.GetComponent<RectTransform>(), new Vector2(320, 26), new Vector2(-95, -16));

            var pb = _repo != null ? _repo.GetBestByMode(sc.ModeId) : null;
            CreateText("Pb_" + idx, pb != null ? $"PB {pb.Score}" : "PB —", 16, UITheme.Success,
                TextAnchor.MiddleRight, card.GetComponent<RectTransform>(), new Vector2(150, 30), new Vector2(180, 0));
            // 不再在每张卡片上放"开始"按钮：点击卡片选中 → 右侧详情面板点"开始训练"启动。

            _cards.Add(new CardRef { Scenario = sc, Btn = card, Name = name });
        }

        private void SelectScenario(TrainingScenario sc)
        {
            _selected = sc;
            ApplySelectionVisuals();
            UpdateDetail();
        }

        private void UpdateDetail()
        {
            var sc = _selected;
            bool hostage = sc != null && sc.ModeId == "hostage";
            if (_hostageRow != null) _hostageRow.gameObject.SetActive(hostage);
            if (hostage) RefreshHostageLabel();
            if (sc == null)
            {
                if (_detailTitle != null) _detailTitle.text = Localization.Tr("选择一个训练");
                if (_detailDesc != null) _detailDesc.text = Localization.Tr("点击左侧任务查看说明。");
                if (_detailMeta != null) _detailMeta.text = "";
                if (_detailPb != null) _detailPb.text = "";
                if (_detailPlayLabel != null) _detailPlayLabel.color = UITheme.TextSecondary;
                return;
            }
            if (_detailTitle != null) _detailTitle.text = Localization.Tr(sc.DisplayName);
            if (_detailDesc != null) _detailDesc.text = Localization.Tr(sc.Description);
            if (_detailMeta != null)
                _detailMeta.text = $"{Localization.Tr(TrainingScenario.CategoryLabel(sc.Category))} · {Localization.Tr("难度")} {sc.Difficulty} · {Localization.Tr("约")} {sc.DurationSec}s";
            var pb = _repo != null ? _repo.GetBestByMode(sc.ModeId) : null;
            if (_detailPb != null) _detailPb.text = pb != null ? Localization.Tr("个人最佳：{0}（{1} {2:F0}%）", pb.Score, Localization.Tr("命中率"), pb.Accuracy * 100) : Localization.Tr("暂无记录");
            if (_detailPlayLabel != null) _detailPlayLabel.color = UITheme.TextPrimary;
            // 切场景后地图行要跟着切到该场景的当前地图（含"随场景默认"）
            RefreshMapLabel();
            RefreshLoadoutLabels();
        }

        /// <summary>筛选按钮：当前分类高亮。</summary>
        private void ApplyFilterVisuals()
        {
            for (int i = 0; i < _filterButtons.Count; i++)
                ApplyToggleVisual(_filterButtons[i], i == _filterIndex, SelectedBlue, UITheme.ButtonBg);
        }

        /// <summary>卡片：当前选中项高亮 + 描边（此前列表点了哪一条完全看不出来）。</summary>
        private void ApplySelectionVisuals()
        {
            foreach (var c in _cards)
            {
                bool active = c.Scenario != null && c.Scenario == _selected;
                ApplyToggleVisual(c.Btn, active, SelectedBlue, UITheme.ButtonBg);
                if (c.Name != null) c.Name.color = active ? UITheme.Highlight : UITheme.Accent;
            }
        }
    }
}
