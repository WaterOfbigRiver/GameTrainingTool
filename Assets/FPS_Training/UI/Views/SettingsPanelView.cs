using System;
using System.IO;
using FPS_Training.Core;
using FPS_Training.Core.Character;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.Sensitivity;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 设置面板视图：音量、灵敏度、分辨率、FOV、全屏
    /// </summary>
    public partial class SettingsPanelView : ViewBase, ISettingsPanel
    {
        // 数据源与持久化已收口到 SettingsViewModel（2026-10-12）：
        // _current 只读自 VM（换源走 _vm.Adopt），IConfigLoader / 文件 IO 不再被 UI 直接触碰；
        // 变更提交统一走 ApplySettings() 单一漏斗 → ISettingsPanel.OnSettingsChanged → Boot 应用+落盘。
        private readonly SettingsViewModel _vm = new SettingsViewModel();
        private GameSettings _current => _vm.Current;
        private Slider _volumeSlider;
        private Slider _sensitivitySlider;
        private Slider _fovSlider;
        private Text _volumeLabel;
        private Text _sensitivityLabel;
        private Text _fovLabel;
        private Text _resolutionLabel;
        private bool _fullscreen;

        private int _resIdx = 2;
        private Button _resButton;

        private Button _fullscreenButton;
        private Text _fullscreenLabel;
        private Slider _dpiSlider;
        private Text _dpiLabel;
        private Text _convSensLabel;
        private Text _convDpiLabel;
        private Slider _ySensitivitySlider;
        private Text _ySensitivityLabel;
        private bool _mouseSmoothing;
        private float _smoothAmount;
        private Button _smoothingButton;
        private Text _smoothingLabel;
        private Slider _smoothAmountSlider;
        private Text _smoothAmountLabel;
        private readonly System.Collections.Generic.List<Button> _setGameButtons = new System.Collections.Generic.List<Button>();
        private readonly string[] _hudIds = { "status", "fps", "prompt", "crosshair", "ammo" };
        // ===== 弹药与换弹子面板 =====
        private RectTransform _combatPanel;
        private RectTransform _combatContent;   // 战斗面板滚动内容容器（小屏可滚动避免裁切）
        private Slider _reloadSlider;
        private Text _reloadLabel;
        private Slider _reserveLongSlider;
        private Text _reserveLongLabel;
        private Slider _reserveSidearmSlider;
        private Text _reserveSidearmLabel;
        private Slider _recoilSlider;
        private Text _recoilLabel;

        // ===== 训练设置子面板（综合训练时长等） =====
        private RectTransform _trainingPanel;
        private Slider _compDurSlider;
        private Text _compDurLabel;
        private readonly System.Collections.Generic.List<Button> _hudToggleButtons = new System.Collections.Generic.List<Button>();
        // 2026-10-14：Tab 分页。_tabPages 是 4 个全屏页容器（与 Root 同锚点，控件原坐标不变）；
        // _tabButtons 是顶部 Tab 栏按钮；_activeTab 记录当前页，Rebuild 后据此恢复显示。
        private readonly System.Collections.Generic.List<RectTransform> _tabPages = new System.Collections.Generic.List<RectTransform>();
        private readonly System.Collections.Generic.List<Button> _tabButtons = new System.Collections.Generic.List<Button>();
        private int _activeTab;
        private Slider _hudOpacitySlider;
        private Text _hudOpacityLabel;
        // 生成方向预告开关（HUD 页）：靶生成瞬间屏幕边缘楔形闪光提示方位，可关（即时生效，同 HUD 组件开关口径）
        private Button _spawnHintButton;
        // 跳跃键（避开 W+Space 键盘冲突，可切换为鼠标中键等）
        private Button _meleeDashButton;
        private Button _jumpKeyButton;
        private int _jumpKeyIdx;
        private static readonly string[] JumpKeys = { "Space", "LeftShift", "LeftControl", "C", "MiddleMouse" };
        private static readonly string[] JumpKeyLabels = { "空格", "左Shift", "左Ctrl", "C键", "鼠标中键" };
        // 近战/滑铲触发键（默认右键；可切换为 PUBG 风格键盘键）
        private Button _meleeTriggerButton;
        private int _meleeTriggerIdx;
        private static readonly string[] MeleeTriggerKeys = { "RightMouse", "MiddleMouse", "V", "F", "C" };
        private static readonly string[] MeleeTriggerLabels = { "鼠标右键", "鼠标中键", "V键(类PUBG近战)", "F键", "C键" };
        // 蹲下/趴下键
        private Button _crouchKeyButton;
        private int _crouchKeyIdx;
        // 蹲/趴候选键统一：两套完全相同的选项，玩家可自由把 Z/C 分配给蹲或趴
        // （2026-10-14 默认改为 Z=蹲下、C=趴下；这里同时扩充 V/B/左Alt 等，兼容不同游戏）
        private static readonly string[] CrouchKeys = { "Z", "C", "LeftControl", "LeftShift", "X", "V", "B" };
        private static readonly string[] CrouchKeyLabels = { "Z键(默认·蹲)", "C键", "左Ctrl", "左Shift", "X键", "V键", "B键" };
        private Button _proneKeyButton;
        private int _proneKeyIdx;
        private static readonly string[] ProneKeys = { "C", "Z", "LeftControl", "X", "V", "B" };
        private static readonly string[] ProneKeyLabels = { "C键(默认·趴)", "Z键", "左Ctrl", "X键", "V键", "B键" };
        // 奔跑键（默认左Shift；可切左Ctrl/左Alt）
        private Button _sprintKeyButton;
        private int _sprintKeyIdx;
        private static readonly string[] SprintKeys = { "LeftShift", "LeftControl", "LeftAlt" };
        private static readonly string[] SprintKeyLabels = { "左Shift", "左Ctrl", "左Alt" };
        // 换弹键（默认 R；原先硬编码，现可自定义以兼容不同游戏）
        private Button _reloadKeyButton;
        private int _reloadKeyIdx;
        private static readonly string[] ReloadKeys = { "R", "F", "E", "G", "X" };
        private static readonly string[] ReloadKeyLabels = { "R键(默认)", "F键", "E键", "G键", "X键" };
        // 回切上一次武器键（默认 Q；原先硬编码，现可自定义）
        private Button _prevWeaponKeyButton;
        private int _prevWeaponKeyIdx;
        private static readonly string[] PrevWeaponKeys = { "Q", "E", "Tab", "X", "V", "F" };
        private static readonly string[] PrevWeaponKeyLabels = { "Q键(默认)", "E键", "Tab键", "X键", "V键", "F键" };
        // 槽位直选键方案（默认数字键 1-4）
        private Button _slotKeyButton;
        private int _slotKeyIdx;
        private static readonly string[] SlotKeySchemes = { "Alpha", "Function", "Numpad" };
        private static readonly string[] SlotKeySchemeLabels = { "数字键1-4(默认)", "F1-F4", "小键盘1-4" };
        // ===== 战术道具键位（2026-10-20）=====
        // 手雷键（默认 G；与换弹 R 分开避免误触，可切 H/T/Y/F/鼠标侧键）
        private Button _grenadeKeyButton;
        private int _grenadeKeyIdx;
        private static readonly string[] GrenadeKeys = { "G", "H", "T", "Y", "F", "Mouse3", "Mouse4" };
        private static readonly string[] GrenadeKeyLabels = { "G键(默认)", "H键", "T键", "Y键", "F键", "鼠标侧键3", "鼠标侧键4" };
        // 烟雾弹键（默认 H；可与手雷互换或改到鼠标侧键）
        private Button _smokeKeyButton;
        private int _smokeKeyIdx;
        private static readonly string[] SmokeKeys = { "H", "G", "T", "Y", "F", "Mouse3", "Mouse4" };
        private static readonly string[] SmokeKeyLabels = { "H键(默认)", "G键", "T键", "Y键", "F键", "鼠标侧键3", "鼠标侧键4" };
        // 血包使用键（默认 V；可与手雷/烟雾互换或改到鼠标侧键）
        private Button _healthPackKeyButton;
        private int _healthPackKeyIdx;
        // 血包键不含 B：B 已让位给背包栏折叠键（2026-10-22，Ctrl+3 组合键恒可用）
        private static readonly string[] HealthPackKeys = { "V", "X", "Mouse3", "Mouse4" };
        private static readonly string[] HealthPackKeyLabels = { "V键(默认)", "X键", "鼠标侧键3", "鼠标侧键4" };
        // 子弹盒使用键（默认 T；与手雷/烟雾/血包共用背包栏第四格，Ctrl+4 恒可用）
        private Button _ammoBoxKeyButton;
        private int _ammoBoxKeyIdx;
        private static readonly string[] AmmoBoxKeys = { "T", "G", "H", "Y", "F", "Mouse3", "Mouse4" };
        private static readonly string[] AmmoBoxKeyLabels = { "T键(默认)", "G键", "H键", "Y键", "F键", "鼠标侧键3", "鼠标侧键4" };
        // 手雷自伤开关（默认开；关后玩家手雷不再误伤自己）
        private Button _grenadeSelfDamageButton;

        // ===== 倍镜（背包镜头）子面板 =====
        private RectTransform _scopePanel;
        // 2026-10-15：预设扩为 8 档（1/2/3/4/6/8/10/12x），默认选中仍为 1x/3x/6x（来自 ScopeConfig 默认值），
        // 选中/未选中用 ButtonHighlight/ButtonBg 区分（RefreshScopeToggles）。
        private readonly float[] _scopePresetMags = { 1f, 2f, 3f, 4f, 6f, 8f, 10f, 12f };
        private readonly System.Collections.Generic.List<Button> _scopeToggleButtons = new System.Collections.Generic.List<Button>();
        private Slider _scopeSensSlider;
        private Text _scopeSensLabel;
        private Button _scopeVignetteButton;

        // 跨游戏灵敏度换算
        private ISensitivityConverter _converter;
        private readonly string[] _games = { "cs2", "valorant", "deltaforce", "apex" };
        private int _srcIdx;
        private int _dstIdx = 1;
        private Slider _convSensSlider;
        private Slider _convDpiSlider;
        private Slider _convSrcSlider;   // 源游戏滑条（与顶部源游戏按钮组共用 _srcIdx，需双向同步）
        private Text _srcGameLabel;
        private Text _dstGameLabel;
        private Text _convResultLabel;

        // ===== 准星定制（子面板，由"准星设置"按钮打开）=====
        private ICrosshair _crosshairSvc;
        private Text _statusText;
        private RectTransform _crosshairPanel;
        private Button _chDotButton;
        private Slider _chDotSizeSlider;
        private Text _chDotSizeLabel;
        private Slider _chLenSlider;
        private Text _chLenLabel;
        private Slider _chThSlider;
        private Text _chThLabel;
        private Slider _chGapSlider;
        private Text _chGapLabel;
        private Button _chOutlineButton;
        private Slider _chOutlineSizeSlider;
        private Text _chOutlineSizeLabel;
        // 色板色块（2026-10-15 色板直选取代"点击循环"按钮）：累积 Add 列表，
        // BuildCrosshairPanel 开头 Clear，语言切换 Rebuild 后不残留已销毁引用
        private readonly System.Collections.Generic.List<Button> _chColorSwatches = new System.Collections.Generic.List<Button>();
        private readonly System.Collections.Generic.List<Button> _chOutlineSwatches = new System.Collections.Generic.List<Button>();

        // 靶体外观（颜色 / 尺寸倍率）：与准星同属视觉定制，放在同一子面板右列
        private readonly System.Collections.Generic.List<Button> _tgColorSwatches = new System.Collections.Generic.List<Button>();
        private Slider _tgSizeSlider;
        private Text _tgSizeLabel;
        private static readonly string[] TargetColors =
            { "#FFFFFF", "#FF3B30", "#FFD60A", "#00E5FF", "#34C759", "#FF00FF" };

        // 灵敏度预设：以"目标 cm/360"为锚，按当前 DPI 反推 cs2 等效灵敏度（cs2 每 count ≈ 0.022°）
        private static readonly string[] SensPresetNames = { "低", "中", "高" };
        private static readonly float[] SensPresetCm = { 45f, 30f, 18f };

        // 准星主色/描边色/靶色预设（色板平铺，点击直选）
        private static readonly string[] CrosshairColors =
            { "#00FF00", "#FFFFFF", "#00E5FF", "#FF3B30", "#FFD60A", "#FF00FF" };
        private static readonly string[] OutlineColors = { "#000000", "#FFFFFF" };

        public event Action<GameSettings> OnSettingsChanged;
        public event Action OnBackRequested;

        /// <summary>切换 Tab 页：只显示对应页容器，并高亮对应 Tab 按钮（Rebuild 后按 _activeTab 恢复）。</summary>
        private void ShowTab(int idx)
        {
            _activeTab = idx;
            for (int i = 0; i < _tabPages.Count; i++)
                if (_tabPages[i] != null) _tabPages[i].gameObject.SetActive(i == idx);
            for (int i = 0; i < _tabButtons.Count; i++)
                if (_tabButtons[i] != null) ApplyToggleVisual(_tabButtons[i], i == idx, UITheme.ButtonHighlight, UITheme.ButtonBg);
        }

        protected override void BuildUI()
        {
            // 2026-10-14：Rebuild() 会销毁 Root 下全部子 GO 后重新 BuildUI，而下方 _setGameButtons /
            // _hudToggleButtons / _tabPages / _tabButtons 都是累积 Add 的，不清空会让已销毁的旧引用
            // 残留，遍历时 GetComponent 抛 MissingReferenceException（切换语言 / 导入触发 Rebuild 必现）。
            // 每次重建前清空。
            _setGameButtons.Clear();
            _hudToggleButtons.Clear();
            _tabPages.Clear();
            _tabButtons.Clear();
            _resOptionButtons.Clear();   // 分辨率下拉选项按钮同为累积 Add（Rebuild 后残留已销毁引用）
            // _scopeToggleButtons 同为累积 Add 列表（BuildScopePanel），漏清会在 Rebuild 后
            // 残留已销毁按钮；RefreshScopeToggles 再按 _scopePresetMags[i] 索引即越界崩溃。
            _scopeToggleButtons.Clear();
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            // 标题（上移给顶部 Tab 栏腾位）
            CreateText("Title", "设置", 48, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(300, 60), new Vector2(0, 370), UITheme.TitleFont);

            // ===== 顶部 Tab 栏（始终可见，挂 Root，不参与分页）=====
            string[] tabNames = { "画面与操作", "灵敏度换算", "显示设置", "高级系统" };
            float tabW = 150f, tabY = 320f, tabGap = 10f;
            float tabTotal = tabNames.Length * tabW + (tabNames.Length - 1) * tabGap;
            float tabStartX = -tabTotal / 2f + tabW / 2f;
            for (int i = 0; i < tabNames.Length; i++)
            {
                int ti = i;
                var tb = CreateButton("Tab_" + i, Localization.Tr(tabNames[i]), 20, Root, new Vector2(tabW, 44),
                    new Vector2(tabStartX + (tabW + tabGap) * i, tabY), () => ShowTab(ti));
                AddToggleOutline(tb, UITheme.Accent);
                _tabButtons.Add(tb);
            }
            // 返回（始终可见，置于右下角；应用设置仅首屏需要，放在「画面与操作」页内）
            CreateButton("BtnBack", "返回", 22, Root, new Vector2(120, 44),
                new Vector2(620f, -450f),
                () => { ApplySettings(); OnBackRequested?.Invoke(); });

            // ===== 4 个 Tab 页容器（全屏、与 Root 同锚点，控件原坐标无需改动）=====
            for (int i = 0; i < 4; i++)
            {
                var page = CreatePanel("TabPage_" + i, Vector2.zero, Vector2.one, Vector2.zero,
                    new Vector2(0.5f, 0.5f), null);
                page.gameObject.SetActive(false);
                _tabPages.Add(page);
            }
            var p0 = _tabPages[0]; // 画面与操作（首屏）
            var p1 = _tabPages[1]; // 灵敏度换算
            var p2 = _tabPages[2]; // 显示设置
            var p3 = _tabPages[3]; // 高级系统（最后）

            // 2026-10-15 字号规范（设置主面板与全部子面板统一，避免同层级元素字号跳变）：
            // L1 主标题 48 | L2 子面板标题 36 | L3 区块小标题 26 | L4 行标签 / 主操作按钮（应用·返回·重置）22 |
            // L5 行内值文本与行内切换·取值按钮 20 | L6 提示与状态文本 16 |
            // 例外：同排密集排布的小按钮组（≥3 个，宽度 ≤120）用 18，再大会挤爆按钮。
            // 2026-10-14：rowH 70（原 80 下行距过大导致底部入口点不到，改为 70）。
            float labelX = -200, sliderX = 80, startY = 180, rowH = 70;

            // ===== 页0 画面与操作（常用核心，放首屏）=====
            // 音量
            CreateText("LblVolume", "主音量", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY));
            _volumeLabel = CreateText("ValVolume", "100%", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY));
            _volumeSlider = CreateSlider("SliderVolume", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY), 0, 1, 1, v =>
                {
                    // 视图未初始化（_vm 未注入）时滑块延迟回调会经 Canvas 重建触发，
                    // 此处抛 NRE 会打断整轮 Canvas 重建 → 整页 UI 空白（2026-10-15 实测）
                    if (_current == null) return;
                    _current.MasterVolume = v;
                    if (_volumeLabel != null) _volumeLabel.text = $"{Mathf.RoundToInt(v * 100)}%";
                });

            // 灵敏度（X 轴）
            CreateText("LblSens", "鼠标灵敏度 X", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH));
            _sensitivityLabel = CreateText("ValSens", "1.00x", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY - rowH));
            _sensitivitySlider = CreateSlider("SliderSens", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY - rowH), 0.1f, 5f, 1f, v =>
                {
                    if (_current == null) return;   // 同上：防 Canvas 重建期延迟回调空引用
                    _current.MouseSensitivity = v;
                    if (_sensitivityLabel != null) _sensitivityLabel.text = $"{v:F2}x";
                });

            // 灵敏度（Y 轴，纵向分离）
            CreateText("LblSensY", "鼠标灵敏度 Y", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH * 2));
            _ySensitivityLabel = CreateText("ValSensY", "1.00x", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY - rowH * 2));
            _ySensitivitySlider = CreateSlider("SliderSensY", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY - rowH * 2), 0.1f, 5f, 1f, v =>
                {
                    if (_current == null) return;   // 同上：防 Canvas 重建期延迟回调空引用
                    _current.MouseSensitivityY = v;
                    if (_ySensitivityLabel != null) _ySensitivityLabel.text = $"{v:F2}x";
                });

            // 灵敏度预设（低/中/高）
            CreateText("LblSensPreset", "预设", 20, UITheme.TextSecondary, TextAnchor.MiddleRight,
                p0, new Vector2(80, 30), new Vector2(-350, startY - rowH * 0.5f));
            for (int i = 0; i < SensPresetNames.Length; i++)
            {
                var idx = i;
                CreateButton("BtnSensPreset_" + i, SensPresetNames[idx], 18, p0, new Vector2(70, 32),
                    new Vector2(-260 + 80 * idx, startY - rowH * 0.5f), () => ApplySensPreset(idx));
            }

            // FOV
            CreateText("LblFov", "视野 FOV", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH * 3));
            _fovLabel = CreateText("ValFov", "90°", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY - rowH * 3));
            _fovSlider = CreateSlider("SliderFov", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY - rowH * 3), 60, 120, 90, v =>
                {
                    if (_current == null) return;   // 同上：防 Canvas 重建期延迟回调空引用
                    _current.FOV = v;
                    if (_fovLabel != null) _fovLabel.text = $"{Mathf.RoundToInt(v)}°";
                });

            // 分辨率（下拉选择，2026-10-15：取代循环盲切换——点按钮展开全部预设，点选项直接应用）
            CreateText("LblRes", "分辨率", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH * 4));
            _resButton = CreateButton("BtnRes", "1920x1080", 20, p0, new Vector2(200, 40),
                new Vector2(sliderX + 20, startY - rowH * 4), ToggleResDropdown);
            _resolutionLabel = _resButton != null ? _resButton.GetComponentInChildren<Text>() : null;
            BuildResDropdown(p0);

            // W4（2026-10-21）：WebGL 下分辨率由浏览器窗口决定，Screen.SetResolution 只是缩放 canvas，
            // 这一行对玩家毫无意义（还容易被误认为"改了没反应"）→ 整行隐藏。
            // 判定用 Application.platform，与 W1 的 PlatformIsWebGL 同风格；
            // 全屏项保留（点击手势内可调 Screen.fullScreen，浏览器允许）。
            if (Application.platform == RuntimePlatform.WebGLPlayer)
            {
                var lblRes = p0.Find("LblRes");
                if (lblRes != null) lblRes.gameObject.SetActive(false);
                if (_resButton != null) _resButton.gameObject.SetActive(false);
                if (_resDropdown != null) _resDropdown.gameObject.SetActive(false);
            }

            // 全屏切换（点击立即生效，触发保存 + Screen.SetResolution）
            _fullscreenButton = CreateButton("BtnFullscreen", "全屏: 开", 20, p0, new Vector2(160, 40),
                new Vector2(sliderX, startY - rowH * 5), () =>
                {
                    _fullscreen = !_fullscreen;
                    _current.Fullscreen = _fullscreen;
                    if (_fullscreenLabel != null) _fullscreenLabel.text = _fullscreen ? Localization.Tr("全屏: 开") : Localization.Tr("全屏: 关");
                    ApplySettings();
                });
            _fullscreenLabel = _fullscreenButton != null ? _fullscreenButton.GetComponentInChildren<Text>() : null;

            // DPI（与新手引导共用同一数据源）
            CreateText("LblDpi", "鼠标 DPI", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH * 6));
            _dpiLabel = CreateText("ValDpi", "800", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY - rowH * 6));
            _dpiSlider = CreateSlider("SliderDpi", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY - rowH * 6), 400f, 3200f, 800f, v =>
                {
                    if (_current != null) _current.DPI = Mathf.RoundToInt(v);
                    if (_dpiLabel != null) _dpiLabel.text = $"{Mathf.RoundToInt(v)}";
                });

            // 鼠标平滑（RAW / 平滑 切换）
            _smoothingButton = CreateButton("BtnSmoothing", "平滑: 关", 20, p0, new Vector2(160, 40),
                new Vector2(sliderX, startY - rowH * 7), () =>
                {
                    _mouseSmoothing = !_mouseSmoothing;
                    _current.MouseSmoothing = _mouseSmoothing;
                    if (_smoothingLabel != null) _smoothingLabel.text = _mouseSmoothing ? Localization.Tr("平滑: 开") : Localization.Tr("平滑: 关");
                    ApplySettings();
                });
            _smoothingLabel = _smoothingButton != null ? _smoothingButton.GetComponentInChildren<Text>() : null;

            // 平滑强度（仅开启平滑时生效）
            CreateText("LblSmoothAmt", "平滑强度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p0, new Vector2(150, 36), new Vector2(labelX, startY - rowH * 8));
            _smoothAmountLabel = CreateText("ValSmoothAmt", "50%", 20, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, p0, new Vector2(80, 30), new Vector2(sliderX + 220, startY - rowH * 8));
            _smoothAmountSlider = CreateSlider("SliderSmoothAmt", p0, new Vector2(300, 30),
                new Vector2(sliderX, startY - rowH * 8), 0f, 1f, 0.5f, v =>
                {
                    if (_current == null) return;   // 同上：防 Canvas 重建期延迟回调空引用
                    _smoothAmount = v;
                    _current.MouseSmoothingAmount = v;
                    if (_smoothAmountLabel != null) _smoothAmountLabel.text = $"{Mathf.RoundToInt(v * 100)}%";
                });

            // 应用设置（仅首屏需要；返回已移至右下角常驻）
            CreateButton("BtnApply", "应用设置", 22, p0, new Vector2(180, 50),
                new Vector2(380f, startY - rowH * 9), ApplySettings);
            // 2026-10-15：画面页分区重置——音量/灵敏度X/Y/FOV/DPI/平滑/分辨率/全屏恢复默认，即时生效
            CreateButton("BtnDisplayReset", "重置默认", 22, p0, new Vector2(180, 50),
                new Vector2(-380f, startY - rowH * 9), ResetDisplayDefaults);

            BuildSensitivityAndAdvancedTabs(p1, p2, p3);   // 页1 灵敏度换算 / 页2 显示设置 / 页3 高级系统（已拆到 SettingsPanelView.Tabs.cs）
            // 2026-10-14 排版：状态提示从 p3 页内上移到 Root（Tab 栏下方），切到任何 Tab 都能看到导出/导入结果。
            _statusText = CreateText("SettingsStatus", "", 16, default(Color), TextAnchor.MiddleCenter, Root, new Vector2(620, 28),
                new Vector2(0, -500));
            _statusText.color = UITheme.Accent;

            BuildConfirmDialog();   // 2026-10-15：通用确认弹窗（最后创建，确保盖在所有页面之上）
            _statusText.alignment = TextAnchor.MiddleCenter;

            // 子面板（覆盖层，不受 Tab 影响）
            BuildCrosshairPanel();
            BuildTrainingPanel();
            BuildScopePanel();
            BuildCombatPanel();
            BuildRecoilPanel();
            BuildSkinPanel();
            BuildGamepadPanel();

            ShowTab(_activeTab);
        }



        /// <summary>把秒数格式化为"X分Y秒"（综合训练时长显示用）</summary>
        private static string FormatDuration(float sec)
        {
            int s = Mathf.RoundToInt(sec);
            int m = s / 60;
            int r = s % 60;
            return m > 0 ? Localization.Tr("{0}分{1}秒", m, r) : Localization.Tr("{0}秒", r);
        }



        /// <summary>把当前配置同步到控件；用 SetValueWithoutNotify 避免与 onValueChanged 递归</summary>
        public override void BindData(object data)
        {
            if (data is GameSettings s) BindSettings(s);
        }

        public void BindSettings(GameSettings settings)
        {
            _vm.Adopt(settings);
            _fullscreen = settings.Fullscreen;
            if (_volumeSlider != null) _volumeSlider.value = settings.MasterVolume;
            if (_sensitivitySlider != null) _sensitivitySlider.value = settings.MouseSensitivity;
            if (_fovSlider != null) _fovSlider.value = settings.FOV;
            if (_volumeLabel != null) _volumeLabel.text = $"{Mathf.RoundToInt(settings.MasterVolume * 100)}%";
            if (_sensitivityLabel != null) _sensitivityLabel.text = $"{settings.MouseSensitivity:F2}x";
            if (_ySensitivitySlider != null) _ySensitivitySlider.value = settings.MouseSensitivityY;
            if (_ySensitivityLabel != null) _ySensitivityLabel.text = $"{settings.MouseSensitivityY:F2}x";
            _mouseSmoothing = settings.MouseSmoothing;
            if (_smoothingLabel != null) _smoothingLabel.text = _mouseSmoothing ? Localization.Tr("平滑: 开") : Localization.Tr("平滑: 关");
            if (_smoothAmountSlider != null) _smoothAmountSlider.value = settings.MouseSmoothingAmount;
            if (_smoothAmountLabel != null) _smoothAmountLabel.text = $"{Mathf.RoundToInt(settings.MouseSmoothingAmount * 100)}%";
            if (_fovLabel != null) _fovLabel.text = $"{Mathf.RoundToInt(settings.FOV)}°";
            if (_resolutionLabel != null) _resolutionLabel.text = $"{settings.ResolutionX}x{settings.ResolutionY}";
            SyncResolutionIndex(settings);
            if (_fullscreenLabel != null) _fullscreenLabel.text = _fullscreen ? Localization.Tr("全屏: 开") : Localization.Tr("全屏: 关");
            SyncCombatPanel();   // 换弹时长 / 备弹
            SyncTrainingPanel(); // 综合训练时长

            if (_dpiSlider != null) _dpiSlider.value = settings.DPI;
            if (_dpiLabel != null) _dpiLabel.text = $"{settings.DPI}";
            int gi = 0;
            for (int i = 0; i < _games.Length; i++)
                if (_games[i] == settings.SensitivityGameId) gi = i;
            SelectSetGame(gi);

            RefreshHudToggles();
            SyncSpawnHintToggle();   // 生成方向预告开关随设置刷新（含全局恢复默认后重画）
            if (_hudOpacitySlider != null)
            {
                float op = 1f;
                if (settings.HudComponents != null && settings.HudComponents.Count > 0) op = settings.HudComponents[0].Opacity;
                _hudOpacitySlider.value = op;
                UpdateHudOpacityLabel(op);
            }
        }

        private void ApplySettings()
        {
            if (_current != null) OnSettingsChanged?.Invoke(_vm.Current);
        }

    }
}
