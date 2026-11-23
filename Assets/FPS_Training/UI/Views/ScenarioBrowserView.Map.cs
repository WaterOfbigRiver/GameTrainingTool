using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.GameProfiles;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// ScenarioBrowserView 的「地图选择」下拉（2026-10-20，设计文档 §7）。
    ///
    /// 完全复刻 SettingsPanelView.Display.cs::BuildResDropdown 的既有下拉范式：
    /// 按钮展开 + 全屏透明遮罩（点空白关闭）+ VerticalLayoutGroup + 选中高亮 + SetAsLastSibling。
    ///
    /// 两条必须守住的实现纪律：
    /// ① **绝不直接改 _selected.MapId** —— ScenarioLibrary.All 是共享引用，
    ///    直接改会污染场景库（且在语言切换 Rebuild 后丢失）；
    ///    改为在视图内维护 override 字典，点"开始训练"时传**克隆副本**（Boot 层零改动）。
    /// ② 下拉选项按当前场景的 ModeId 过滤（MapLibrary.ForMode）：
    ///    否则会出现"给纯瞄准的对称靶场开乱斗"这种无掩体的退化组合。
    /// </summary>
    public partial class ScenarioBrowserView
    {
        private RectTransform _mapDropdown;
        private GameObject _mapBlocker;
        private Button _mapButton;
        private Text _mapLabel;
        private Text _mapValueText;
        private readonly List<Button> _mapOptionButtons = new List<Button>();
        /// <summary>与 _mapOptionButtons 平行的选项值（0 号恒为空 = 随场景默认）。</summary>
        private readonly List<string> _mapOptionIds = new List<string>();
        /// <summary>场景 → 玩家选中的地图 id（值登记但为空 = 随场景默认；未登记 = 无覆盖）。</summary>
        private readonly Dictionary<string, string> _mapOverride = new Dictionary<string, string>();

        /// <summary>场景的稳定键（TrainingScenario 没有唯一 id，用三元组代替）。</summary>
        private static string KeyOf(TrainingScenario sc)
            => sc == null ? "" : sc.ModeId + "|" + sc.DisplayName + "|" + sc.Difficulty;

        /// <summary>由主文件 BuildUI 调用（放在 _detailPanel 赋值与人质行之后）。</summary>
        public void BuildMapDropdownUi()
        {
            // 累积列表先清空：Rebuild（语言切换）后残留已销毁按钮引用会让遍历直接崩
            _mapOptionButtons.Clear();
            _mapOptionIds.Clear();

            // 显式挂详情面板（2026-10-22 排版修正）：CreatePanel 默认挂 Root，
            // 旧代码经由 _hostageRow.parent 拿到的也是 Root（HostageRow 同样默认挂 Root），
            // 结果地图行按屏幕中心摆放、整行叠在左侧场景列表上。
            var parent = _detailPanel != null ? _detailPanel : Root;
            var row = CreatePanel("MapRow", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(DetailWidth - 40, 44), new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0f));
            row.SetParent(parent, false);
            row.anchoredPosition = new Vector2(0f, 39f);   // 2026-10-22 二次排版：紧跟个人最佳之后（信息区整体上移）

            _mapLabel = CreateText("MapTitle", "", 20, UITheme.TextPrimary,
                TextAnchor.MiddleLeft, row, new Vector2(170, 30), new Vector2(-165, 0));
            _mapButton = CreateButton("MapSelect", "", 20, row, new Vector2(240, 40),
                new Vector2(65f, 0f), ToggleMapDropdown);
            _mapValueText = _mapButton != null ? _mapButton.GetComponentInChildren<Text>() : null;

            BuildDropdownAndBlocker();
            RefreshMapLabel();
        }

        private void BuildDropdownAndBlocker()
        {
            // 透明遮罩：覆盖整页，点击任意空白处关闭下拉（置于下拉之下）
            var blocker = new GameObject("MapBlocker", typeof(RectTransform));
            blocker.transform.SetParent(Root, false);
            var brt = blocker.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var bImg = blocker.AddComponent<Image>();
            bImg.color = new Color(0, 0, 0, 0);
            bImg.raycastTarget = true;
            var bBtn = blocker.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            bBtn.onClick.AddListener(CloseMapDropdown);
            _mapBlocker = blocker;

            // 下拉容器：紧贴地图按钮下方，纵向布局 + 内容自适应高度
            var dd = new GameObject("MapDropdown", typeof(RectTransform)).GetComponent<RectTransform>();
            dd.SetParent(Root, false);
            dd.anchorMin = new Vector2(0.5f, 0.5f);
            dd.anchorMax = new Vector2(0.5f, 0.5f);
            dd.pivot = new Vector2(0.5f, 1f);                    // 顶部居中，向下展开
            dd.anchoredPosition = MapDropdownAnchor();           // 动态对齐按钮（勿硬编码：行位置调整后旧硬编码曾飘到列表上）
            dd.sizeDelta = new Vector2(230, 0);
            var dImg = dd.gameObject.AddComponent<Image>();
            dImg.color = UITheme.PanelBg;
            dImg.raycastTarget = true;
            var vlg = dd.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = dd.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _mapDropdown = dd;

            _mapDropdown.gameObject.SetActive(false);
            _mapBlocker.gameObject.SetActive(false);
        }

        private void ToggleMapDropdown()
        {
            if (_mapDropdown == null || _mapBlocker == null) return;
            var open = !_mapDropdown.gameObject.activeSelf;
            if (open)
            {
                RebuildMapOptions();
                _mapDropdown.anchoredPosition = MapDropdownAnchor();   // 每次展开重新对齐按钮，防布局变动后错位
                _mapBlocker.transform.SetAsLastSibling();
                _mapDropdown.transform.SetAsLastSibling();   // 下拉置于遮罩之上
            }
            _mapDropdown.gameObject.SetActive(open);
            _mapBlocker.gameObject.SetActive(open);
        }

        /// <summary>
        /// 下拉弹出位：地图按钮正下方（顶边贴按钮底边）。
        /// 沿父链累加 anchoredPosition 得到按钮在 Root 坐标系的中心——
        /// 本视图所有元素均用中心锚点 (0.5,0.5)，anchoredPosition 可直接相加；
        /// 下拉自身 pivot (0.5,1)，故再减半个按钮高即贴到按钮底边。
        /// </summary>
        private Vector2 MapDropdownAnchor()
        {
            var pos = Vector2.zero;
            var t = _mapButton != null ? _mapButton.transform as RectTransform : null;
            while (t != null && t != Root)
            {
                pos += t.anchoredPosition;
                t = t.parent as RectTransform;
            }
            var halfButton = 20f;   // 兜底：按钮缺失时按 40 高估算
            var brt = _mapButton != null ? _mapButton.transform as RectTransform : null;
            if (brt != null) halfButton = brt.rect.height * 0.5f;
            return pos + new Vector2(0f, -halfButton);
        }

        private void CloseMapDropdown()
        {
            if (_mapDropdown != null) _mapDropdown.gameObject.SetActive(false);
            if (_mapBlocker != null) _mapBlocker.gameObject.SetActive(false);
        }

        /// <summary>
        /// 每次展开都重建选项：适用地图随"当前选中场景的 ModeId"变化，
        /// 不像分辨率下拉那样是固定列表。
        /// </summary>
        private void RebuildMapOptions()
        {
            if (_mapDropdown == null) return;
            for (var i = _mapDropdown.childCount - 1; i >= 0; i--)
            {
                var child = _mapDropdown.GetChild(i);
                child.SetParent(null);   // 先脱离布局，避免销毁当帧仍参与排版
                Destroy(child.gameObject);
            }
            _mapOptionButtons.Clear();
            _mapOptionIds.Clear();

            var modeId = _selected != null ? _selected.ModeId : "";
            // 第 0 项恒为"随场景默认"：撤销覆盖的出口，没有它玩家选错了就退不回来
            AddMapOption(Localization.Tr("随场景默认"), "");
            var candidates = MapLibrary.ForMode(modeId);
            // 内置图名与场景名同走词典（外置用户自建图名查不到 → 缺译回退原文，正是期望行为）
            foreach (var m in candidates) AddMapOption(Localization.Tr(m.DisplayName), m.Id);
            // 当前场景自带的地图即使不在白名单内也要列出：
            // 否则下拉里看不到"当前生效的是哪张"，玩家会以为没生效
            var own = _selected != null ? MapLibrary.Find(_selected.MapId) : null;
            if (own != null && !candidates.Exists(x => x.Id == own.Id))
                AddMapOption(Localization.Tr(own.DisplayName), own.Id);

            RefreshMapHighlight();
        }

        private void AddMapOption(string label, string mapId)
        {
            var btn = CreateButton("MapOpt_" + _mapOptionIds.Count, label, 16,
                _mapDropdown, new Vector2(210, 30), Vector2.zero, () => SelectMap(mapId));
            if (btn == null) return;
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 30;
            le.flexibleWidth = 1;
            _mapOptionButtons.Add(btn);
            _mapOptionIds.Add(mapId);
        }

        /// <summary>选中某张地图（mapId 为空 = 随场景默认）。</summary>
        private void SelectMap(string mapId)
        {
            if (_selected == null) { CloseMapDropdown(); return; }
            var key = KeyOf(_selected);
            if (string.IsNullOrEmpty(mapId)) _mapOverride.Remove(key);
            else _mapOverride[key] = mapId;
            GameDebugger.Event("Browser",
                $"地图选择: 场景「{_selected.DisplayName}」→ {(string.IsNullOrEmpty(mapId) ? "随场景默认" : mapId)}");
            RefreshMapLabel();
            CloseMapDropdown();
        }

        private void RefreshMapHighlight()
        {
            var current = CurrentMapId(_selected);
            for (var i = 0; i < _mapOptionButtons.Count; i++)
            {
                var btn = _mapOptionButtons[i];
                if (btn == null) continue;   // Rebuild 兜底：残留已销毁引用跳过
                var img = btn.GetComponent<Image>();
                if (img == null) continue;
                var id = i < _mapOptionIds.Count ? _mapOptionIds[i] : "";
                // 未覆盖（随场景默认）时高亮第 0 项；否则高亮匹配项
                var on = string.IsNullOrEmpty(current)
                    ? string.IsNullOrEmpty(id)
                    : id == current;
                img.color = on ? UITheme.Accent : UITheme.ButtonBg;
            }
        }

        /// <summary>当前生效地图 id（覆盖优先，否则场景自带；空 = 随场景默认）。</summary>
        private string CurrentMapId(TrainingScenario sc)
        {
            if (sc == null) return "";
            if (_mapOverride.TryGetValue(KeyOf(sc), out var id)) return id;
            return sc.MapId ?? "";
        }

        /// <summary>刷新详情面板的地图行（切场景 / 选完地图 / 语言 Rebuild 后都要走一次）。</summary>
        public void RefreshMapLabel()
        {
            if (_mapLabel != null) _mapLabel.text = Localization.Tr("地图");
            if (_mapValueText == null) return;
            var id = CurrentMapId(_selected);
            var map = string.IsNullOrEmpty(id) ? null : MapLibrary.Find(id);
            var name = map != null ? Localization.Tr(map.DisplayName) : Localization.Tr("随场景默认");
            _mapValueText.text = name + "  ▾";
        }

        /// <summary>
        /// 把地图覆盖写进场景副本再交给 Boot。
        /// 直接用 _selected 会把 MapId 写进共享的 ScenarioLibrary 条目——
        /// 那条条目还会被结算页 / 计划串场 / 排行榜复用，污染后全站串图。
        /// </summary>
        private TrainingScenario ScenarioWithMapOverride(TrainingScenario sc)
        {
            if (sc == null) return null;
            if (!_mapOverride.TryGetValue(KeyOf(sc), out var mapId)) return sc;
            var clone = GameProfileApplier.CloneScenario(sc);
            clone.MapId = mapId;
            return clone;
        }

        // ===== 2026-10-20 训练前背包配置：手雷 / 烟雾弹 / 血包数量步进器 =====
        // 写入 GameSettings（随设置持久化），开局由 GadgetController.SetupForScenario 读取。
        // -1 = 随模式默认（乱斗 3 手雷 / 2 烟雾，其余 0）；≥0 = 玩家强制指定数量。
        private Text _loGrenadeLabel, _loSmokeLabel, _loHealthLabel;

        private void BuildLoadoutUi()
        {
            // 2026-10-22 二次排版：背包区块上移到地图行之下，开始训练/本地排行下移沉底；
            // 各行间隙 25px 均匀分布，最底行距面板底边 13px
            CreateText("LoadoutTitle", Localization.Tr("训练前背包（带入道具）"), 22, UITheme.Accent, TextAnchor.MiddleLeft,
                _detailPanel, new Vector2(360, 28), new Vector2(-70f, -22f));
            _loGrenadeLabel = MakeLoadoutRow(Localization.Tr("手雷"),
                () => GetScenarioLo(0),
                v => SetScenarioLo(0, v), -81f, LoadoutSlot.Grenade);
            _loSmokeLabel = MakeLoadoutRow(Localization.Tr("烟雾弹"),
                () => GetScenarioLo(1),
                v => SetScenarioLo(1, v), -146f, LoadoutSlot.Smoke);
            _loHealthLabel = MakeLoadoutRow(Localization.Tr("血包"),
                () => GetScenarioLo(2),
                v => SetScenarioLo(2, v), -211f, LoadoutSlot.Health);
        }

        /// <summary>
        /// 单行道具步进器：标签左缘 -250、数量中点 50、−/+ 右缘 185——
        /// 与人质行/地图行共用同一套横向栅格（2026-10-22 排版对齐）。
        /// </summary>
        private Text MakeLoadoutRow(string title, Func<int> getVal, Action<int> setVal, float y, LoadoutSlot slot)
        {
            CreateText("Lbl_" + title, title, 18, UITheme.TextPrimary, TextAnchor.MiddleLeft, _detailPanel, new Vector2(170, 28), new Vector2(-165f, y));
            // 数量框 80 宽：容纳「随模式 3」回显（约 69px），且不触碰 − 键左缘（95）
            var label = CreateText("Cnt_" + title, "", 18, UITheme.TextSecondary, TextAnchor.MiddleCenter, _detailPanel, new Vector2(80, 28), new Vector2(50f, y));
            System.Action refresh = () => RefreshLoadoutLabel(label, getVal(), slot);
            CreateButton("Minus_" + title, "−", 22, _detailPanel, new Vector2(40, 40), new Vector2(115f, y), () =>
            {
                NudgeLoadout(getVal, setVal, -1);
                refresh();
                OnScenarioSettingsChanged?.Invoke();
            });
            CreateButton("Plus_" + title, "+", 22, _detailPanel, new Vector2(40, 40), new Vector2(165f, y), () =>
            {
                NudgeLoadout(getVal, setVal, +1);
                refresh();
                OnScenarioSettingsChanged?.Invoke();
            });
            refresh();
            return label;
        }

        private void NudgeLoadout(Func<int> getVal, Action<int> setVal, int delta)
        {
            int v = getVal() < 0 ? 0 : getVal();   // -1（随模式）按 0 计
            v = Mathf.Clamp(v + delta, -1, 9);
            setVal(v);
        }

        /// <summary>
        /// 随模式回显：未指定数量（-1）时在「随模式」后标注当前选中场景模式默认量，
        /// 口径取 LoadoutDefaults.ModeDefault（与开局发装备同一份）；
        /// 未选中场景时不标注，避免误导。
        /// </summary>
        private void RefreshLoadoutLabel(Text label, int val, LoadoutSlot slot)
        {
            if (label == null) return;
            if (val < 0)
            {
                if (_selected != null)
                {
                    var def = LoadoutDefaults.ModeDefault(_selected.ModeId, slot);
                    label.text = Localization.Tr("随模式") + " " + def;
                    return;
                }
                label.text = Localization.Tr("随模式");
                return;
            }
            label.text = val.ToString();
        }

        private void RefreshLoadoutLabels()
        {
            if (_loGrenadeLabel != null) RefreshLoadoutLabel(_loGrenadeLabel, GetScenarioLo(0), LoadoutSlot.Grenade);
            if (_loSmokeLabel != null) RefreshLoadoutLabel(_loSmokeLabel, GetScenarioLo(1), LoadoutSlot.Smoke);
            if (_loHealthLabel != null) RefreshLoadoutLabel(_loHealthLabel, GetScenarioLo(2), LoadoutSlot.Health);
        }

        /// <summary>读选中场景的背包槽位（0雷/1烟/2血）；未选中场景或未设置过返回 -1（随模式）。</summary>
        private int GetScenarioLo(int slot)
        {
            if (_settings == null || _selected == null) return -1;
            var e = _settings.GetScenarioLoadout(_selected.DisplayName);
            if (e == null) return -1;
            return slot == 0 ? e.grenades : slot == 1 ? e.smokes : e.healthPacks;
        }

        /// <summary>写选中场景的背包槽位（按场景记忆，互不影响）；未选中场景时忽略。</summary>
        private void SetScenarioLo(int slot, int v)
        {
            if (_settings == null || _selected == null) return;
            _settings.SetScenarioLoadout(_selected.DisplayName, slot, v);
        }
    }
}
