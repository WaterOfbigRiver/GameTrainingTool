using System;
using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 训练 HUD 视图：计分、计时、结算面板
    ///
    /// T7 已把四组内聚块拆成 partial（公共 API 与 BuildUI 构建顺序均不变）：
    ///  - <c>TrainingHUDView.Pause.cs</c>：右上角暂停按钮 + 暂停菜单（含灵敏度快捷调节）
    ///  - <c>TrainingHUDView.Result.cs</c>：结算面板（成绩展示 + 上一局结果缓存）
    ///  - <c>TrainingHUDView.Damage.cs</c>：玩家血条 + 受击反馈（红屏 overlay / 四边 vignette / 掉血飘字）
    ///  - <c>TrainingHUDView.Scope.cs</c>：倍镜（镜内画面 + 遮罩纹理烘焙 + 分划布局）
    ///
    /// 2026-10-17 进一步把主文件里仍残留的三组职责拆到 partial（行为不变）：
    ///  - <c>TrainingHUDView.Weapon.cs</c>：底部武器栏（槽位构建 / 高亮切换 / 换枪键位提示）
    ///  - <c>TrainingHUDView.Ammo.cs</c>：弹药 / 换弹进度 / 近战冷却与连击
    ///  - <c>TrainingHUDView.Status.cs</c>：计分/剩余/连击/计时、姿态、目标进度、场景提示、HUD 配置、FPS
    ///
    /// 本文件保留主 HUD 骨架：字段、公共事件、BuildUI 编排顺序、顶栏与信息容器、弹药区、底部武器栏容器、
    /// 锚定助手（AnchorLeft/Right/TopLeft）、语言重建重放（Rebuild）与 AmmoInnerWidth 等布局常量。
    /// </summary>
    public partial class TrainingHUDView : ViewBase, ITrainingHUD
    {
        private Text _scoreText;
        private Text _accuracyText;
        private Text _shotsText;
        private Text _remainingText;
        private Text _comboText;
        private Text _timerText;
        private float _timerTotal;   // 本局总时长（秒）：>0 时计时显示为倒计时
        private Text _weaponText;
        private RectTransform _infoContainer;
        private Text _fpsText;
        private Text _promptText;
        // ===== 弹药 / 换弹（2026-10-10 新增）=====
        // 弹药区内部内容宽度（数字/标签/进度条共用）；面板宽 = 本值 + 左右各 20 边距。
        // 2026-10-14：黑底面板原 300 偏长，收到 230——面板锚右下角（pivot 右下），故是从左边收窄。
        // 进度条填充宽度也引用本常量，避免"面板收了但进度条还是旧的 260"导致溢出。
        private const float AmmoInnerWidth = 190f;
        private const float AmmoPanelWidth = AmmoInnerWidth + 40f;
        private RectTransform _ammoPanel;
        private Text _ammoText;
        private Text _ammoLabel;
        private RectTransform _reloadBar;
        private RectTransform _reloadBarFill;
        private bool _reloading;
        private int _meleeComboCur;   // 近战连击段数（供标签显示）
        // ===== 底部武器栏（背包方框，2026-10-10 新增）=====
        private RectTransform _weaponBar;
        private System.Collections.Generic.List<RectTransform> _weaponSlotRoots = new System.Collections.Generic.List<RectTransform>();
        private System.Collections.Generic.List<UnityEngine.UI.Image> _weaponSlotBgs = new System.Collections.Generic.List<UnityEngine.UI.Image>();
        private System.Collections.Generic.List<Text> _weaponSlotNames = new System.Collections.Generic.List<Text>();
        private System.Collections.Generic.List<Text> _weaponSlotKeys = new System.Collections.Generic.List<Text>();
        private FPS_Training.Data.Models.WeaponDef[] _weaponSlotDefs;
        private int _activeSlotIndex;
        private Text _weaponHintText;   // 底部武器栏旁的换枪键位提示（按当前设置动态生成）
        // ===== 语言重建重放（G1-B2）：一次性推入的动态状态，Rebuild 后重放 =====
        private string _lastWeaponName;
        private string _lastSwitchHint;
        private string _lastScenePrompt;
        private int _magSize = 1;
        private System.Collections.Generic.List<HudComponentConfig> _hudConfig;
        private float _fpsAccum;
        private int _fpsFrames;
        // 倍镜状态字段（_scopeText / _scopeRoot / 遮罩纹理 / 镜柱分划 / 上次宽高比）已拆到 TrainingHUDView.Scope.cs

        // ===== 姿态标识（2026-10-11 新增）：蹲/趴此前无任何视觉反馈，玩家只能靠猜当前状态 =====
        private Text _stanceText;
        // ===== 目标进度提示（2026-10-12 新增）：Goal 类模式显示"目标 击杀 12/30"，非目标类隐藏 =====
        private Text _goalText;

        public event Action OnResumeRequested;   // 暂停面板"继续训练"（暂停切换本体走 ESC，见 GameBootstrap.OnPausePressed）
        public event Action OnRestartRequested;
        public event Action OnFinishRequested;   // C9：主动结束本局并出结算
        public event Action OnQuitRequested;
        public event Action OnOpenStatsRequested;
        public event Action OnOpenBrowserRequested;
        public event Action<float> OnQuickSensitivityChanged;

        protected override void BuildUI()
        {
            // ===== 倍镜镜内画面（开镜放大时显示，置于最底层避免遮挡其它 HUD）=====
            BuildScopeOverlay();

            // 倍镜指示（底部中央，开镜时显示当前倍率）
            _scopeText = CreateText("ScopeText", "", 30, UITheme.Highlight,
                TextAnchor.MiddleCenter, Root, new Vector2(240, 44), new Vector2(0, 150));
            _scopeText.gameObject.SetActive(false);

            // 顶部信息栏
            var topBar = CreatePanel("TopBar", new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(0, 80), new Vector2(0.5f, 1), new Color(0f, 0f, 0f, 0.5f));
            topBar.anchorMin = new Vector2(0, 1);
            topBar.anchorMax = new Vector2(1, 1);
            topBar.pivot = new Vector2(0.5f, 1);
            topBar.sizeDelta = new Vector2(0, 80);
            topBar.anchoredPosition = Vector2.zero;

            // 信息容器（得分/命中率/射击/剩余靶/连击/武器/计时）：可被 HUD 配置整体开关，不影响右上角暂停/退出按钮
            _infoContainer = CreatePanel("InfoContainer", new Vector2(0, 0), new Vector2(1, 1),
                Vector2.zero, new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0f));
            _infoContainer.SetParent(topBar, false);

            // 2026-10-12 真机走查修复：原先所有项都按"相对容器中心的固定 x"摆放，
            // 右半边的武器文本（中心 +640）与锚定右边缘的计时（右-260）在非 1920 宽画布上必然后压字，
            // 真机表现为"武器: 00:00 叠在一起、顶栏一片堆积"。
            // 改为「左侧信息组锚左、右侧计时/武器锚右」，两者各自贴边、与画布宽度无关。
            _scoreText = CreateText("Score", "得分: 0", 26, UITheme.TextPrimary,
                TextAnchor.MiddleLeft, _infoContainer, new Vector2(230, 40), Vector2.zero);
            AnchorLeft(_scoreText.rectTransform, 24f, 0f);
            _accuracyText = CreateText("Accuracy", "命中率: 0%", 24, UITheme.Success,
                TextAnchor.MiddleLeft, _infoContainer, new Vector2(200, 36), Vector2.zero);
            AnchorLeft(_accuracyText.rectTransform, 262f, 0f);
            _shotsText = CreateText("Shots", $"{Localization.Tr("命中/射击")}: 0", 24, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, _infoContainer, new Vector2(230, 36), Vector2.zero);
            AnchorLeft(_shotsText.rectTransform, 470f, 0f);
            // 2026-10-18：自测局"剩余"显示 5/10（30_1）更宽，文本框 160→240，连击随右移避让
            _remainingText = CreateText("Remaining", "剩余: 0", 24, UITheme.Highlight,
                TextAnchor.MiddleLeft, _infoContainer, new Vector2(240, 36), Vector2.zero);
            AnchorLeft(_remainingText.rectTransform, 706f, 0f);
            _comboText = CreateText("Combo", "连击: 0", 24, UITheme.Accent,
                TextAnchor.MiddleLeft, _infoContainer, new Vector2(150, 36), Vector2.zero);
            AnchorLeft(_comboText.rectTransform, 952f, 0f);
            // 武器名靠计时左侧（底部武器栏已常驻显示，这里只作大字号提示）
            _weaponText = CreateText("Weapon", "武器: 手枪", 24, UITheme.Highlight,
                TextAnchor.MiddleRight, _infoContainer, new Vector2(220, 36), Vector2.zero);
            AnchorRight(_weaponText.rectTransform, -460f, 0f);
            // 2026-10-18：计时器改用正文字体（与得分/命中率等 HUD 文案统一；原 HUD 数字专用
            // 像素字体在像素套下过于突兀，按用户反馈移除专用角色）
            _timerText = CreateText("Timer", "00:00", 34, UITheme.Highlight,
                TextAnchor.MiddleRight, _infoContainer, new Vector2(180, 50), Vector2.zero);
            AnchorRight(_timerText.rectTransform, -250f, 0f);

            // 实时 FPS（HUD 组件，可开关）：锚左上，排在血条下方（原来是相对中心的固定偏移，
            // 高度一变就跑位，会和顶栏/血条抢位置）
            _fpsText = CreateText("Fps", "FPS: --", 18, UITheme.Highlight,
                TextAnchor.MiddleLeft, Root, new Vector2(160, 26), Vector2.zero);
            AnchorTopLeft(_fpsText.rectTransform, 24f, -130f);
            // 场景名称提示（HUD 组件，可开关）：贴顶居中、位于顶栏下方
            _promptText = CreateText("ScenePrompt", "", 22, UITheme.TextPrimary,
                TextAnchor.MiddleCenter, Root, new Vector2(520, 32), Vector2.zero);
            var promptRt = _promptText.rectTransform;
            promptRt.anchorMin = new Vector2(0.5f, 1f);
            promptRt.anchorMax = new Vector2(0.5f, 1f);
            promptRt.pivot = new Vector2(0.5f, 1f);
            promptRt.anchoredPosition = new Vector2(0f, -96f);

            // 目标进度提示（贴顶居中，排在场景提示下方；非 Goal 类模式由 SetGoalProgress 隐藏该行）
            _goalText = CreateText("GoalProgress", "", 20, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(520, 30), Vector2.zero);
            var goalRt = _goalText.rectTransform;
            goalRt.anchorMin = new Vector2(0.5f, 1f);
            goalRt.anchorMax = new Vector2(0.5f, 1f);
            goalRt.pivot = new Vector2(0.5f, 1f);
            goalRt.anchoredPosition = new Vector2(0f, -132f);
            _goalText.gameObject.SetActive(false);   // 默认隐藏：仅 Goal 类模式显示

            // 暂停提示 + 暂停菜单（T7 已拆到 TrainingHUDView.Pause.cs：提示/面板构建顺序不变）。
            // 2026-10-18：原「暂停」「退出」顶栏按钮移除——对局中鼠标锁定点不到，
            // ESC 即暂停开关，退出走暂停菜单（或结算面板）的"退出到主菜单"。
            BuildPauseMenu(topBar);

            // ===== 弹药区（右下角）：弹匣/备弹 + 换弹进度条 =====
            _ammoPanel = CreatePanel("AmmoPanel", new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(AmmoPanelWidth, 110), new Vector2(1, 0), new Color(0f, 0f, 0f, 0.35f));
            _ammoPanel.anchorMin = new Vector2(1, 0);
            _ammoPanel.anchorMax = new Vector2(1, 0);
            _ammoPanel.pivot = new Vector2(1, 0);
            _ammoPanel.anchoredPosition = new Vector2(-30, 40);

            _ammoText = CreateText("AmmoValue", "12 / 50", 40, UITheme.TextPrimary,
                TextAnchor.MiddleRight, _ammoPanel, new Vector2(AmmoInnerWidth, 50), new Vector2(-20, 15));
            _ammoLabel = CreateText("AmmoLabel", "弹匣 / 备弹", 16, UITheme.TextSecondary,
                TextAnchor.MiddleRight, _ammoPanel, new Vector2(AmmoInnerWidth, 26), new Vector2(-20, -18));

            // 换弹进度条（底衬 + 填充，横向从左往右）
            _reloadBar = CreatePanel("ReloadBar", new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(AmmoInnerWidth, 8), new Vector2(0, 0.5f), new Color(1f, 1f, 1f, 0.18f));
            _reloadBar.SetParent(_ammoPanel, false);
            _reloadBar.anchorMin = new Vector2(0, 0);
            _reloadBar.anchorMax = new Vector2(0, 0);
            _reloadBar.pivot = new Vector2(0, 0);
            _reloadBar.anchoredPosition = new Vector2(20, 18);
            _reloadBarFill = CreatePanel("ReloadBarFill", new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(AmmoInnerWidth, 8), new Vector2(0, 0.5f), UITheme.Highlight);
            _reloadBarFill.SetParent(_reloadBar, false);
            _reloadBarFill.anchorMin = new Vector2(0, 0);
            _reloadBarFill.anchorMax = new Vector2(0, 0);
            _reloadBarFill.pivot = new Vector2(0, 0);
            _reloadBarFill.anchoredPosition = Vector2.zero;
            SetReloadVisible(false);

            // 换弹快捷键说明：贴在右下角弹药区正上方（弹药面板高 110、底边 y=40 → 顶边 y=150）。
            //  "R 换弹"与弹匣/备弹数字在同一视觉区，玩家看子弹时自然看到换弹键。
            var reloadHint = CreateText("ReloadHint", "R 换弹", 15, UITheme.TextSecondary,
                TextAnchor.MiddleRight, Root, new Vector2(200, 26), new Vector2(-30, 154));
            var reloadHintRt = reloadHint.rectTransform;
            reloadHintRt.anchorMin = new Vector2(1f, 0f);
            reloadHintRt.anchorMax = new Vector2(1f, 0f);
            reloadHintRt.pivot = new Vector2(1f, 0f);
            reloadHintRt.anchoredPosition = new Vector2(-30f, 154f);

            // 底部常驻全局提示：只保留与具体 HUD 元素无关的全局键（暂停/全屏/倍镜）。
            // 2026-10-14：换枪、Z/C 姿态、R 换弹 已各自移到对应元素旁（背包栏/姿态标识/弹药区），
            // 避免所有说明挤在一条长文本里、玩家要在屏幕上"找对应关系"。
            var hint = CreateText("Hint", "Esc 暂停 · Alt+Enter 全屏 · 右键 倍镜(循环)", 16, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(480, 30), new Vector2(0, 24));
            var hintRt = hint.rectTransform;
            hintRt.anchorMin = new Vector2(0.5f, 0f);
            hintRt.anchorMax = new Vector2(0.5f, 0f);
            hintRt.pivot = new Vector2(0.5f, 0f);
            hintRt.anchoredPosition = new Vector2(0, 24);

            // 姿态标识：锚定左下角（底部居中会被武器栏/背包方框挡住），蹲/趴用强调色，一眼可分辨当前姿态。
            // 左对齐 + pivot(0,0)，anchoredPosition 即"距左边 24px、距底边 70px"。
            _stanceText = CreateText("StanceText", "姿态: 站", 24, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, Root, new Vector2(200, 36), new Vector2(24, 70));
            var stanceRt = _stanceText.rectTransform;
            stanceRt.anchorMin = new Vector2(0f, 0f);
            stanceRt.anchorMax = new Vector2(0f, 0f);
            stanceRt.pivot = new Vector2(0f, 0f);
            stanceRt.anchoredPosition = new Vector2(24f, 70f);

            // 姿态快捷键说明：紧跟姿态标识下方（同为左下角），玩家看到"姿态: 站"就知道按哪个键切换。
            // 默认绑定 C=蹲下 / Z=趴下（设置里可改绑，此处按默认值提示）。
            var stanceHint = CreateText("StanceHint", "Z 蹲下 · C 趴下", 15, UITheme.TextSecondary,
                TextAnchor.MiddleLeft, Root, new Vector2(220, 26), new Vector2(24, 44));
            var stanceHintRt = stanceHint.rectTransform;
            stanceHintRt.anchorMin = new Vector2(0f, 0f);
            stanceHintRt.anchorMax = new Vector2(0f, 0f);
            stanceHintRt.pivot = new Vector2(0f, 0f);
            stanceHintRt.anchoredPosition = new Vector2(24f, 44f);

            // ===== 底部武器栏（背包方框）：列出配装槽位 + 数字键，高亮当前武器 =====
            _weaponBar = CreatePanel("WeaponBar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(500, 60), new Vector2(0.5f, 0f), new Color(0f, 0f, 0f, 0f));
            _weaponBar.anchoredPosition = new Vector2(0f, 70f);
            // 语言切换重建后若已设置过配装，则重新铺槽位（BuildUI 会清空子节点）
            if (_weaponSlotDefs != null) RebuildWeaponBar();

            // 换枪快捷键说明：贴在底部武器栏（背包方框）正上方，与槽位数字键一一对应。
            //  weaponBar 高 60、底边 y=70 → 顶边 y=130，故提示放在 y=134（留 4px 间隙）。
            // 文案默认按"数字键 1-4 + Q"，随后由 WeaponSwitchController.PushSwitchKeyHint()
            // 按当前设置（槽位方案 / 回切键）覆盖，避免改了键位后提示对不上。
            _weaponHintText = CreateText("WeaponSwitchHint", "1/2 长枪 · 3 手枪 · 4 匕首 · Q 切换上一次", 15, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(460, 26), new Vector2(0, 134));
            var weaponHintRt = _weaponHintText.rectTransform;
            weaponHintRt.anchorMin = new Vector2(0.5f, 0f);
            weaponHintRt.anchorMax = new Vector2(0.5f, 0f);
            weaponHintRt.pivot = new Vector2(0.5f, 0f);
            weaponHintRt.anchoredPosition = new Vector2(0f, 134f);

            // 结算面板（T7 已拆到 TrainingHUDView.Result.cs：默认隐藏，构建顺序仍是 BuildUI 末尾）
            BuildResultPanel();
        }

        /// <summary>
        /// 把 RectTransform 锚定到父级右上角，pivot 也设为右上角，
        /// 再以 (offsetX, offsetY) 偏移（负 X 向左，负 Y 向下）。
        /// 用于把按钮固定到 topBar 右侧，避免默认左下角锚点导致位置错乱。
        /// </summary>
        private static void SetAnchorTopRight(RectTransform rt, float offsetX, float offsetY)
        {
            AnchorRight(rt, offsetX, offsetY);
        }

        /// <summary>锚定父级左侧（垂直居中），pivot 也在左侧，anchoredPosition.x 即"距左边像素"。</summary>
        private static void AnchorLeft(RectTransform rt, float offsetX, float offsetY)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(offsetX, offsetY);
        }

        /// <summary>锚定父级右侧（垂直居中），pivot 也在右侧，offsetX 取负值向左让位。</summary>
        private static void AnchorRight(RectTransform rt, float offsetX, float offsetY)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(offsetX, offsetY);
        }

        /// <summary>锚定父级左上角，pivot 在左上角，offsetY 取负值向下让位（顶栏之下）。</summary>
        private static void AnchorTopLeft(RectTransform rt, float offsetX, float offsetY)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(offsetX, offsetY);
        }

        /// <summary>
        /// 语言重建后重放一次性推入的动态状态（G1-B2）：
        /// 控制器都在 NavigateTo 之前推状态（StartTraining 的武器名/键位提示/场景提示、ApplyHudConfig），
        /// 而 Show() 时语言版本不一致会 Rebuild 重建全部子节点——不重放则回落 BuildUI 初始默认值
        /// （实测表现为"顶栏『武器： 手枪』、实弹却是冲锋枪"）。
        /// 每帧重推的计时/弹药/比分/目标进度无需处理；武器栏由 BuildUI 按
        /// _weaponSlotDefs/_activeSlotIndex 自动重建，同样无需处理。
        /// </summary>
        public override void Rebuild()
        {
            base.Rebuild();
            if (!string.IsNullOrEmpty(_lastWeaponName)) SetWeapon(_lastWeaponName);
            if (!string.IsNullOrEmpty(_lastSwitchHint)) SetWeaponSwitchHint(_lastSwitchHint);
            if (!string.IsNullOrEmpty(_lastScenePrompt)) SetScenePrompt(_lastScenePrompt);
            if (_hudConfig != null) ApplyHudConfig(_hudConfig);
        }
    }
}
