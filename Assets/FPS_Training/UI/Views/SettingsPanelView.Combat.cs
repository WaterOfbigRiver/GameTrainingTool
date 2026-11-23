using System;
using FPS_Training.Core;
using FPS_Training.Data.Models;
using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「弹药与换弹」子面板（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // 霰弹枪可调控件（2026-10-14）：弹匣容量与单发弹丸（碎片）数滑块
        private Slider _shotgunMagSlider;
        private Text _shotgunMagLabel;
        private Slider _shotgunPelletSlider;
        private Text _shotgunPelletLabel;
        // 自动换弹开关（2026-10-15）：关闭后弹匣打空不自动换弹，需手动按换弹键
        private Button _autoReloadButton;

        // 2026-10-15：子面板改为"草稿"语义——打开时快照本面板可改的全部字段，
        // 「应用」提交、「返回」还原快照。键位循环/匕首突进不再绕过「应用」即时提交。
        private struct CombatSettingsSnap
        {
            public float ReloadSecOverride, RecoilStrength;
            public int ReserveAmmoLongGun, ReserveAmmoSidearm, ShotgunMagSize, ShotgunPellets;
            public bool MeleeDashEnabled, AutoReload, GrenadeSelfDamage;
            public string JumpBinding, MeleeTriggerBinding, CrouchBinding, ProneBinding,
                SprintBinding, ReloadBinding, PrevWeaponBinding, SlotKeyScheme,
                GrenadeBinding, SmokeBinding, AmmoBoxBinding;
        }
        private CombatSettingsSnap _combatSnap;

        // ================= 弹药与换弹 =================

        /// <summary>
        /// 战斗子面板：换弹时长（全局覆盖，0=按武器自带）+ 长枪/手枪备弹。
        /// 设为覆盖层与准星面板同一套做法，避免主设置页继续往下溢出屏幕。
        /// </summary>
        private void BuildCombatPanel()
        {
            _combatPanel = CreatePanel("CombatPanel", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), UITheme.PanelBg);

            // 滚动容器：战斗面板控件较多（换弹/备弹/后坐/键位），小屏（如 720p）需可滚动避免裁切
            var scrollRt = CreatePanel("CombatScroll", new Vector2(0.06f, 0.07f), new Vector2(0.94f, 0.93f),
                new Vector2(0.5f, 0.5f), Vector2.zero, UITheme.PanelBg);
            scrollRt.transform.SetParent(_combatPanel, false);
            var scrollRect = scrollRt.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            // 默认滚轮灵敏度 1 在本机（Linux）几乎感知不到滚动，内容超高时滚不到底，
            // 与 ScenarioBrowserView 一致调到 45
            scrollRect.scrollSensitivity = 45f;

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(scrollRt, false);
            var vpRt = viewport.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero; vpRt.offsetMax = Vector2.zero;
            var vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0);
            // 用 RectMask2D（纯几何裁剪）而非 Mask（模板缓冲）：Linux/OpenGL 下 stencil 写入会失败，
            // 把其下所有子元素（标题/滑条/键位/按钮）整体裁掉，表现为「弹药与换弹」打开后整块空白。
            // 与 StatsPanelView 成绩列表的处理一致。
            viewport.AddComponent<RectMask2D>();
            scrollRect.viewport = vpRt;

            _combatContent = new GameObject("CombatContent", typeof(RectTransform)).GetComponent<RectTransform>();
            _combatContent.SetParent(vpRt, false);
            _combatContent.anchorMin = new Vector2(0.5f, 0.5f);
            _combatContent.anchorMax = new Vector2(0.5f, 0.5f);
            _combatContent.pivot = new Vector2(0.5f, 0.5f);
            // 高度 1340（半高 ±670）：全部控件整体上移 315px 后围绕中心对称（+640 标题顶 ~ -640 按钮底），
            // 上下各留 30px 边距——旧 2000 高度顶端留 ~675px 空白、底端仅 45px，滚轮推到顶先见一大片空白（不对称）
            _combatContent.sizeDelta = new Vector2(760f, 2010f);
            scrollRect.content = _combatContent;

            // 可见垂直滚动条：对称化后内容高 1340，仍高于视口（720p/1080p 下溢出数百像素），
            // 需滚动才能到底部的 趴下/奔跑/换弹键…与 重置/应用/返回
            var sbRt = new GameObject("CombatScrollbar", typeof(RectTransform)).GetComponent<RectTransform>();
            sbRt.transform.SetParent(scrollRt, false);
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.sizeDelta = new Vector2(12f, 0f);
            sbRt.anchoredPosition = new Vector2(-2f, 0f);
            var sbBg = sbRt.gameObject.AddComponent<Image>();
            sbBg.color = UITheme.SliderBg;
            var scrollbar = sbRt.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.value = 0.5f;   // 内容初始居中显示，滚动条同步停在中位

            var sbSlide = new GameObject("Sliding Area", typeof(RectTransform));
            sbSlide.transform.SetParent(sbRt, false);
            var sbSlideRt = sbSlide.GetComponent<RectTransform>();
            sbSlideRt.anchorMin = Vector2.zero;
            sbSlideRt.anchorMax = Vector2.one;
            sbSlideRt.offsetMin = new Vector2(2f, 2f);
            sbSlideRt.offsetMax = new Vector2(-2f, -2f);

            var sbHandle = new GameObject("Handle", typeof(RectTransform));
            sbHandle.transform.SetParent(sbSlideRt, false);
            var sbHandleRt = sbHandle.GetComponent<RectTransform>();
            sbHandleRt.anchorMin = Vector2.zero;
            sbHandleRt.anchorMax = Vector2.one;
            sbHandleRt.offsetMin = Vector2.zero;
            sbHandleRt.offsetMax = Vector2.zero;
            var sbHandleImg = sbHandle.AddComponent<Image>();
            sbHandleImg.color = new Color(1f, 1f, 1f, 0.45f);
            scrollbar.handleRect = sbHandleRt;
            scrollbar.targetGraphic = sbHandleImg;

            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scrollRect.verticalScrollbarSpacing = 0f;
            // 滚轮固定步长（每格 90px ≈ 一行控件）：scrollSensitivity 受平台滚轮 delta 影响体感不可控，
            // 本机表现为"滚好几次才动一点"；挂视口拦截滚轮后 ScrollRect 自带 OnScroll 不再触发
            var wheel = viewport.AddComponent<FixedStepWheelScroll>();
            wheel.Target = scrollRect;

            var p = _combatContent;

            CreateText("CbTitle", "弹药与换弹", 36, UITheme.Accent, TextAnchor.MiddleCenter,
                p, new Vector2(520, 50), new Vector2(0, 615));
            CreateText("CbTip", Localization.Tr("换弹时长 0.2~5 秒（默认 1 秒），对所有武器生效"), 16,
                UITheme.TextSecondary, TextAnchor.MiddleCenter, p, new Vector2(700, 28), new Vector2(0, 565));

            // 2026-10-14 排版：滑条行距 110→90、键位行距 45→55，消除"上疏下挤"的密度突变
            // 2026-10-15 二次排版：全部控件整体上移 315px（容器高度 2000→1340 对称化，消除顶端空白）
            const float lx = -230, sx = 60, vx = 300, dy = 90;
            float y = 475;

            CreateText("CbLblReload", "换弹时长", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _reloadLabel = CreateText("CbValReload", "1.0s", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            // 2026-10-15 二次调整：范围 0.2~5 秒、默认 1 秒（最初 0~10 且 0=按武器自带，语义含糊已移除）
            _reloadSlider = CreateSlider("CbReload", p, new Vector2(300, 30), new Vector2(sx, y), 0.2f, 5f, 1f, v =>
            {
                if (_current == null) return;
                _current.ReloadSecOverride = Mathf.Clamp(v, 0.2f, 5f);
                if (_reloadLabel != null)
                    _reloadLabel.text = Localization.Tr("{0:F1}s", _current.ReloadSecOverride);
            });

            // 自动换弹开关：关闭后弹匣打空不会自动换弹，必须手动按换弹键
            y -= dy;
            _autoReloadButton = CreateButton("CbAutoReload", Localization.Tr("自动换弹") + Localization.Tr(": 开"), 20, p,
                new Vector2(240, 40), new Vector2(sx, y), () =>
                {
                    if (_current == null) return;
                    _current.AutoReload = !_current.AutoReload;
                    SetToggleLabel(_autoReloadButton, "自动换弹", _current.AutoReload);
                    // 草稿语义：不再即时 ApplySettings，由「应用」统一提交
                });

            y -= dy;
            CreateText("CbLblLong", "长枪备弹", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _reserveLongLabel = CreateText("CbValLong", "250", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _reserveLongSlider = CreateSlider("CbReserveLong", p, new Vector2(300, 30), new Vector2(sx, y), 0f, 600f, 250f, v =>
            {
                if (_current == null) return;
                _current.ReserveAmmoLongGun = Mathf.RoundToInt(v);
                if (_reserveLongLabel != null) _reserveLongLabel.text = $"{_current.ReserveAmmoLongGun}";
            });

            y -= dy;
            CreateText("CbLblSide", "手枪备弹", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _reserveSidearmLabel = CreateText("CbValSide", "50", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _reserveSidearmSlider = CreateSlider("CbReserveSide", p, new Vector2(300, 30), new Vector2(sx, y), 0f, 300f, 50f, v =>
            {
                if (_current == null) return;
                _current.ReserveAmmoSidearm = Mathf.RoundToInt(v);
                if (_reserveSidearmLabel != null) _reserveSidearmLabel.text = $"{_current.ReserveAmmoSidearm}";
            });

            // ===== 霰弹枪可调（2026-10-14）：弹匣容量与单发弹丸（碎片）数 =====
            y -= dy;
            CreateText("CbLblSgMag", "霰弹弹匣", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _shotgunMagLabel = CreateText("CbValSgMag", "10", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _shotgunMagSlider = CreateSlider("CbSgMag", p, new Vector2(300, 30), new Vector2(sx, y), 1f, 60f, 10f, v =>
            {
                if (_current == null) return;
                _current.ShotgunMagSize = Mathf.RoundToInt(v);
                if (_shotgunMagLabel != null) _shotgunMagLabel.text = $"{_current.ShotgunMagSize}";
            });

            y -= dy;
            CreateText("CbLblSgPellet", "霰弹碎片数", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, y));
            _shotgunPelletLabel = CreateText("CbValSgPellet", "16", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, y));
            _shotgunPelletSlider = CreateSlider("CbSgPellet", p, new Vector2(300, 30), new Vector2(sx, y), 1f, 40f, 16f, v =>
            {
                if (_current == null) return;
                _current.ShotgunPellets = Mathf.RoundToInt(v);
                if (_shotgunPelletLabel != null) _shotgunPelletLabel.text = $"{_current.ShotgunPellets}";
            });

            // 后坐强度（0=无后坐，1=武器默认，2=双倍）
            CreateText("CbLblRecoil", "后坐强度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p, new Vector2(200, 36), new Vector2(lx, -65));
            _recoilLabel = CreateText("CbValRecoil", "1.0x", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p, new Vector2(120, 30), new Vector2(vx, -65));
            _recoilSlider = CreateSlider("CbRecoil", p, new Vector2(300, 30), new Vector2(sx, -65), 0f, 2f, 1f, v =>
            {
                if (_current == null) return;
                _current.RecoilStrength = v;
                if (_recoilLabel != null) _recoilLabel.text = $"{v:F1}x";
            });

            // 匕首突进开关（贴身肉搏时的冲刺位移；关闭=原地劈砍）
            _meleeDashButton = CreateButton("CbMeleeDash", Localization.Tr("匕首突进") + Localization.Tr(": 开"), 20, p, new Vector2(240, 40),
                new Vector2(sx, -115), () =>
                {
                    if (_current == null) return;
                    _current.MeleeDashEnabled = !_current.MeleeDashEnabled;
                    SetToggleLabel(_meleeDashButton, "匕首突进", _current.MeleeDashEnabled);
                    // 2026-10-15：草稿语义——不再即时 ApplySettings，由「应用」统一提交
                });
            // 近战/滑铲触发键（默认右键；可切换为 PUBG 风格键盘键 V/F/C）
            _meleeTriggerButton = CreateButton("CbMeleeTrigger", Localization.Tr("近战触发: {0}", Localization.Tr("鼠标右键")), 20, p, new Vector2(240, 40),
                new Vector2(sx, -170), CycleMeleeTrigger);
            // 跳跃键（避开 W+Space 键盘冲突：可切到鼠标中键 / 左Shift 等）
            _jumpKeyButton = CreateButton("CbJumpKey", Localization.Tr("跳跃键: {0}", Localization.Tr("空格")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -225), CycleJumpKey);
            // 蹲下键（默认 Z；可切 C/左Ctrl 等）
            _crouchKeyButton = CreateButton("CbCrouchKey", Localization.Tr("蹲下键: {0}", Localization.Tr("Z键(默认·蹲)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -280), CycleCrouchKey);
            // 趴下键（默认 C；可切 Z/左Ctrl 等）
            _proneKeyButton = CreateButton("CbProneKey", Localization.Tr("趴下键: {0}", Localization.Tr("C键(默认·趴)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -335), CycleProneKey);
            // 奔跑键（默认左Shift；按住冲刺，仅站姿前进时生效）
            _sprintKeyButton = CreateButton("CbSprintKey", Localization.Tr("奔跑键: {0}", Localization.Tr("左Shift")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -390), CycleSprintKey);
            // 换弹键（默认 R；原先硬编码，现可自定义以兼容不同游戏）
            _reloadKeyButton = CreateButton("CbReloadKey", Localization.Tr("换弹键: {0}", Localization.Tr("R键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -445), CycleReloadKey);
            // 回切上一次武器键（默认 Q；原先硬编码）
            _prevWeaponKeyButton = CreateButton("CbPrevWeaponKey", Localization.Tr("回切上一把: {0}", Localization.Tr("Q键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -500), CyclePrevWeaponKey);
            // 槽位直选键方案（默认数字键 1-4）
            _slotKeyButton = CreateButton("CbSlotKey", Localization.Tr("槽位直选键: {0}", Localization.Tr(SlotKeySchemeLabels[0])), 20, p, new Vector2(240, 44),
                new Vector2(sx, -555), CycleSlotKeyScheme);

            // ===== 战术道具键位（2026-10-20）：手雷/烟雾改键 + 手雷自伤开关 =====
            CreateText("CbLblTactical", "战术道具（手雷/烟雾）", 24, UITheme.Accent, TextAnchor.MiddleLeft,
                p, new Vector2(360, 34), new Vector2(lx, -610));
            // 手雷自伤开关（默认开；关后玩家手雷不再误伤自己，敌雷仍照常伤害）
            _grenadeSelfDamageButton = CreateButton("CbGrenadeSelfDmg", Localization.Tr("手雷自伤") + Localization.Tr(": 开"), 20, p,
                new Vector2(240, 40), new Vector2(sx, -665), () =>
                {
                    if (_current == null) return;
                    _current.GrenadeSelfDamage = !_current.GrenadeSelfDamage;
                    SetToggleLabel(_grenadeSelfDamageButton, "手雷自伤", _current.GrenadeSelfDamage);
                    // 草稿语义：由「应用」统一提交
                });
            // 手雷键（默认 G；可切 H/T/Y/F/鼠标侧键）
            _grenadeKeyButton = CreateButton("CbGrenadeKey", Localization.Tr("手雷键: {0}", Localization.Tr("G键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -720), CycleGrenadeKey);
            // 烟雾弹键（默认 H；可与手雷互换或改到鼠标侧键）
            _smokeKeyButton = CreateButton("CbSmokeKey", Localization.Tr("烟雾键: {0}", Localization.Tr("H键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -775), CycleSmokeKey);
            // 血包使用键（默认 B；可与手雷/烟雾互换或改到鼠标侧键）
            _healthPackKeyButton = CreateButton("CbHealthKey", Localization.Tr("血包键: {0}", Localization.Tr("B键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -830), CycleHealthPackKey);
            // 子弹盒使用键（默认 T；给当前武器补备弹，与手雷/烟雾/血包共用背包栏第四格）
            _ammoBoxKeyButton = CreateButton("CbAmmoBoxKey", Localization.Tr("子弹盒键: {0}", Localization.Tr("T键(默认)")), 20, p, new Vector2(240, 44),
                new Vector2(sx, -885), CycleAmmoBoxKey);

            // 2026-10-15：底部三按钮 重置 | 应用 | 返回（"重置"恢复本面板全部字段为出厂默认，草稿语义——
            // 只改草稿并刷新控件，不落盘；点"应用"才提交，"返回"仍可反悔）
            CreateButton("CbReset", "重置", 22, p, new Vector2(170, 50),
                new Vector2(-250, -955), ResetCombatDefaults);
            CreateButton("CbApply", "应用", 22, p, new Vector2(170, 50),
                new Vector2(0, -955), () => { ApplySettings(); CloseCombatPanel(); });
            CreateButton("CbBack", "返回", 22, p, new Vector2(170, 50),
                new Vector2(250, -955), () => { RevertCombatDraft(); CloseCombatPanel(); });

            _combatPanel.gameObject.SetActive(false);
        }

        private void OpenCombatPanel()
        {
            if (_combatPanel == null) return;
            if (_current != null)
            {
                _combatSnap = new CombatSettingsSnap
                {
                    ReloadSecOverride = _current.ReloadSecOverride,
                    ReserveAmmoLongGun = _current.ReserveAmmoLongGun,
                    ReserveAmmoSidearm = _current.ReserveAmmoSidearm,
                    ShotgunMagSize = _current.ShotgunMagSize,
                    ShotgunPellets = _current.ShotgunPellets,
                    RecoilStrength = _current.RecoilStrength,
                    MeleeDashEnabled = _current.MeleeDashEnabled,
                    AutoReload = _current.AutoReload,
                    JumpBinding = _current.JumpBinding,
                    MeleeTriggerBinding = _current.MeleeTriggerBinding,
                    CrouchBinding = _current.CrouchBinding,
                    ProneBinding = _current.ProneBinding,
                    SprintBinding = _current.SprintBinding,
                    ReloadBinding = _current.ReloadBinding,
                    PrevWeaponBinding = _current.PrevWeaponBinding,
                    SlotKeyScheme = _current.SlotKeyScheme,
                    GrenadeBinding = _current.GrenadeBinding,
                    SmokeBinding = _current.SmokeBinding,
                    AmmoBoxBinding = _current.AmmoBoxBinding,
                    GrenadeSelfDamage = _current.GrenadeSelfDamage
                };
            }
            SyncCombatPanel();
            _combatPanel.gameObject.SetActive(true);
        }

        private void CloseCombatPanel()
        {
            if (_combatPanel != null) _combatPanel.gameObject.SetActive(false);
        }

        /// <summary>「返回」= 放弃草稿：把打开面板时快照的已应用值还原回 _current 并重刷控件</summary>
        private void RevertCombatDraft()
        {
            if (_current == null) return;
            _current.ReloadSecOverride = _combatSnap.ReloadSecOverride;
            _current.ReserveAmmoLongGun = _combatSnap.ReserveAmmoLongGun;
            _current.ReserveAmmoSidearm = _combatSnap.ReserveAmmoSidearm;
            _current.ShotgunMagSize = _combatSnap.ShotgunMagSize;
            _current.ShotgunPellets = _combatSnap.ShotgunPellets;
            _current.RecoilStrength = _combatSnap.RecoilStrength;
            _current.MeleeDashEnabled = _combatSnap.MeleeDashEnabled;
            _current.AutoReload = _combatSnap.AutoReload;
            _current.JumpBinding = _combatSnap.JumpBinding;
            _current.MeleeTriggerBinding = _combatSnap.MeleeTriggerBinding;
            _current.CrouchBinding = _combatSnap.CrouchBinding;
            _current.ProneBinding = _combatSnap.ProneBinding;
            _current.SprintBinding = _combatSnap.SprintBinding;
            _current.ReloadBinding = _combatSnap.ReloadBinding;
            _current.PrevWeaponBinding = _combatSnap.PrevWeaponBinding;
            _current.SlotKeyScheme = _combatSnap.SlotKeyScheme;
            _current.GrenadeBinding = _combatSnap.GrenadeBinding;
            _current.SmokeBinding = _combatSnap.SmokeBinding;
            _current.AmmoBoxBinding = _combatSnap.AmmoBoxBinding;
            _current.GrenadeSelfDamage = _combatSnap.GrenadeSelfDamage;
            SyncCombatPanel();
        }

        /// <summary>重置本面板全部字段为出厂默认（2026-10-15）：new GameSettings() 字段默认值写回 _current，
        /// 草稿语义——只刷新控件不落盘，点「应用」才提交（提交前可「返回」放弃）。</summary>
        private void ResetCombatDefaults()
        {
            if (_current == null) return;
            var def = new GameSettings();
            _current.ReloadSecOverride = def.ReloadSecOverride;
            _current.ReserveAmmoLongGun = def.ReserveAmmoLongGun;
            _current.ReserveAmmoSidearm = def.ReserveAmmoSidearm;
            _current.RecoilStrength = def.RecoilStrength;
            _current.ShotgunMagSize = def.ShotgunMagSize;
            _current.ShotgunPellets = def.ShotgunPellets;
            _current.MeleeDashEnabled = def.MeleeDashEnabled;
            _current.AutoReload = def.AutoReload;
            _current.JumpBinding = def.JumpBinding;
            _current.MeleeTriggerBinding = def.MeleeTriggerBinding;
            _current.CrouchBinding = def.CrouchBinding;
            _current.ProneBinding = def.ProneBinding;
            _current.SprintBinding = def.SprintBinding;
            _current.ReloadBinding = def.ReloadBinding;
            _current.PrevWeaponBinding = def.PrevWeaponBinding;
            _current.SlotKeyScheme = def.SlotKeyScheme;
            _current.GrenadeBinding = def.GrenadeBinding;
            _current.SmokeBinding = def.SmokeBinding;
            _current.AmmoBoxBinding = def.AmmoBoxBinding;
            _current.GrenadeSelfDamage = def.GrenadeSelfDamage;
            SyncCombatPanel();
            ShowStatus(Localization.Tr("已重置（点应用生效）"));
        }

        /// <summary>打开/重开设置页时把当前设置同步到战斗面板控件</summary>
        private void SyncCombatPanel()
        {
            if (_current == null) return;
            if (_reloadSlider != null) _reloadSlider.value = Mathf.Clamp(_current.ReloadSecOverride, 0.2f, 5f);
            if (_reloadLabel != null)
                _reloadLabel.text = Localization.Tr("{0:F1}s", _current.ReloadSecOverride);
            if (_autoReloadButton != null) SetToggleLabel(_autoReloadButton, "自动换弹", _current.AutoReload);
            if (_reserveLongSlider != null) _reserveLongSlider.value = Mathf.Clamp(_current.ReserveAmmoLongGun, 0f, 600f);
            if (_reserveLongLabel != null) _reserveLongLabel.text = $"{_current.ReserveAmmoLongGun}";
            if (_reserveSidearmSlider != null) _reserveSidearmSlider.value = Mathf.Clamp(_current.ReserveAmmoSidearm, 0f, 300f);
            if (_reserveSidearmLabel != null) _reserveSidearmLabel.text = $"{_current.ReserveAmmoSidearm}";
            if (_recoilSlider != null) _recoilSlider.value = Mathf.Clamp(_current.RecoilStrength, 0f, 2f);
            if (_recoilLabel != null) _recoilLabel.text = $"{_current.RecoilStrength:F1}x";
            if (_shotgunMagSlider != null) _shotgunMagSlider.value = Mathf.Clamp(_current.ShotgunMagSize, 1f, 60f);
            if (_shotgunMagLabel != null) _shotgunMagLabel.text = $"{_current.ShotgunMagSize}";
            if (_shotgunPelletSlider != null) _shotgunPelletSlider.value = Mathf.Clamp(_current.ShotgunPellets, 1f, 40f);
            if (_shotgunPelletLabel != null) _shotgunPelletLabel.text = $"{_current.ShotgunPellets}";
            // 注：综合训练时长的同步归 SyncTrainingPanel（Training partial），此处不越界代管
            if (_meleeDashButton != null) SetToggleLabel(_meleeDashButton, "匕首突进", _current.MeleeDashEnabled);
            _jumpKeyIdx = Mathf.Max(0, System.Array.IndexOf(JumpKeys, _current.JumpBinding));
            if (_jumpKeyButton != null) SetButtonText(_jumpKeyButton, Localization.Tr("跳跃键: {0}", Localization.Tr(JumpKeyLabels[_jumpKeyIdx])));
            _meleeTriggerIdx = Mathf.Max(0, System.Array.IndexOf(MeleeTriggerKeys, _current.MeleeTriggerBinding));
            if (_meleeTriggerButton != null) SetButtonText(_meleeTriggerButton, Localization.Tr("近战触发: {0}", Localization.Tr(MeleeTriggerLabels[_meleeTriggerIdx])));
            _crouchKeyIdx = Mathf.Max(0, System.Array.IndexOf(CrouchKeys, _current.CrouchBinding));
            if (_crouchKeyButton != null) SetButtonText(_crouchKeyButton, Localization.Tr("蹲下键: {0}", Localization.Tr(CrouchKeyLabels[_crouchKeyIdx])));
            _proneKeyIdx = Mathf.Max(0, System.Array.IndexOf(ProneKeys, _current.ProneBinding));
            if (_proneKeyButton != null) SetButtonText(_proneKeyButton, Localization.Tr("趴下键: {0}", Localization.Tr(ProneKeyLabels[_proneKeyIdx])));
            _sprintKeyIdx = Mathf.Max(0, System.Array.IndexOf(SprintKeys, _current.SprintBinding));
            if (_sprintKeyButton != null) SetButtonText(_sprintKeyButton, Localization.Tr("奔跑键: {0}", Localization.Tr(SprintKeyLabels[_sprintKeyIdx])));
            _reloadKeyIdx = Mathf.Max(0, System.Array.IndexOf(ReloadKeys, _current.ReloadBinding));
            if (_reloadKeyButton != null) SetButtonText(_reloadKeyButton, Localization.Tr("换弹键: {0}", Localization.Tr(ReloadKeyLabels[_reloadKeyIdx])));
            _prevWeaponKeyIdx = Mathf.Max(0, System.Array.IndexOf(PrevWeaponKeys, _current.PrevWeaponBinding));
            if (_prevWeaponKeyButton != null) SetButtonText(_prevWeaponKeyButton, Localization.Tr("回切上一把: {0}", Localization.Tr(PrevWeaponKeyLabels[_prevWeaponKeyIdx])));
            _slotKeyIdx = Mathf.Max(0, System.Array.IndexOf(SlotKeySchemes, _current.SlotKeyScheme));
            if (_slotKeyButton != null) SetButtonText(_slotKeyButton, Localization.Tr("槽位直选键: {0}", Localization.Tr(SlotKeySchemeLabels[_slotKeyIdx])));
            // 战术道具键位（2026-10-20）：手雷/烟雾改键 + 手雷自伤开关
            if (_grenadeSelfDamageButton != null) SetToggleLabel(_grenadeSelfDamageButton, "手雷自伤", _current.GrenadeSelfDamage);
            _grenadeKeyIdx = Mathf.Max(0, System.Array.IndexOf(GrenadeKeys, _current.GrenadeBinding));
            if (_grenadeKeyButton != null) SetButtonText(_grenadeKeyButton, Localization.Tr("手雷键: {0}", Localization.Tr(GrenadeKeyLabels[_grenadeKeyIdx])));
            _smokeKeyIdx = Mathf.Max(0, System.Array.IndexOf(SmokeKeys, _current.SmokeBinding));
            if (_smokeKeyButton != null) SetButtonText(_smokeKeyButton, Localization.Tr("烟雾键: {0}", Localization.Tr(SmokeKeyLabels[_smokeKeyIdx])));
            _healthPackKeyIdx = Mathf.Max(0, System.Array.IndexOf(HealthPackKeys, _current.HealthPackBinding));
            if (_healthPackKeyButton != null) SetButtonText(_healthPackKeyButton, Localization.Tr("血包键: {0}", Localization.Tr(HealthPackKeyLabels[_healthPackKeyIdx])));
            _ammoBoxKeyIdx = Mathf.Max(0, System.Array.IndexOf(AmmoBoxKeys, _current.AmmoBoxBinding));
            if (_ammoBoxKeyButton != null) SetButtonText(_ammoBoxKeyButton, Localization.Tr("子弹盒键: {0}", Localization.Tr(AmmoBoxKeyLabels[_ammoBoxKeyIdx])));
            // 最后统一刷一遍：给与其它动作撞键的按钮追加"（与X冲突）"提示
            RefreshKeyConflictMarks();
        }
    }
}
