using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 配装（背包）界面：开局前选择 2 把长枪；手枪与匕首为固定槽位（展示用）。
    /// 只有配装里的槽位能在训练中用数字键切换（1/2 长枪、3 手枪、4 匕首）。
    /// </summary>
    public class LoadoutView : ViewBase, ILoadoutView
    {
        /// <summary>当前装备武器的强调色（配描边，与暗底对比明显）。</summary>
        private static readonly Color SelectedBlue = new Color(0.20f, 0.45f, 0.70f, 1f);

        /// <summary>候选武器按钮引用：选中态要同时改底色/文字色/描边。</summary>
        private class PickRef
        {
            public int Slot;
            public string WeaponId;
            public Button Btn;
            public Text Label;
        }

        private LoadoutConfig _loadout;
        private TrainingScenario _scenario;
        private readonly List<PickRef> _picks = new List<PickRef>();
        private Text _summaryText;
        // 固定槽（手枪/匕首）速览文本：换弹时长随设置变化时也要跟着刷（武器卡不能显示过期的换弹秒数）
        private readonly List<KeyValuePair<WeaponDef, Text>> _fixedStats = new List<KeyValuePair<WeaponDef, Text>>();
        // 换弹时长覆盖值（设置 ReloadSecOverride）：>0 用它，<=0 用武器自带 ReloadSec
        private float _reloadOverrideSec = 3f;

        public event Action<int, string> OnSlotChanged;
        public event Action<TrainingScenario> OnConfirm;
        public event Action OnBackRequested;

        protected override void BuildUI()
        {
            // 累积 Add 列表先清空：Rebuild（语言切换）后残留已销毁引用，
            // Bind → Refresh → ApplyPickVisuals 遍历 _picks 即崩（同 2026-10-14 教训）
            _picks.Clear();
            _fixedStats.Clear();
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            CreateText("Title", "配装（背包）", 44, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(600, 60), new Vector2(0, 430));
            CreateText("SubTitle", "选择开局的 2 把长枪；手枪与匕首为固定槽位", 20, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(700, 30), new Vector2(0, 380));

            // 两个长枪槽
            BuildSlot(0, "长枪槽 1（键 1）", new Vector2(-420, 120));
            BuildSlot(1, "长枪槽 2（键 2）", new Vector2(420, 120));

            // 固定槽位展示
            BuildFixedSlot("手枪槽（键 3）", "pistol", new Vector2(-420, -140));
            BuildFixedSlot("匕首槽（键 4）", "knife", new Vector2(420, -140));

            _summaryText = CreateText("Summary", "", 18, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(900, 30), new Vector2(0, -280));

            CreateButton("BtnConfirm", "确定并开始", 26, Root, new Vector2(260, 60),
                new Vector2(120, -360), () => OnConfirm?.Invoke(_scenario));
            CreateButton("BtnBack", "返回", 22, Root, new Vector2(200, 56),
                new Vector2(-180, -360), () => OnBackRequested?.Invoke());
        }

        /// <summary>长枪槽：点一下即在长枪池内循环切换</summary>
        private void BuildSlot(int slotIndex, string title, Vector2 pos)
        {
            var box = CreatePanel("SlotBox_" + slotIndex, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(760, 400), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
            box.anchoredPosition = pos;

            CreateText("SlotTitle_" + slotIndex, title, 26, UITheme.Accent,
                TextAnchor.MiddleCenter, box, new Vector2(700, 40), new Vector2(0, 165));

            var nameText = CreateText("SlotName_" + slotIndex, "-", 34, UITheme.TextPrimary,
                TextAnchor.MiddleCenter, box, new Vector2(700, 50), new Vector2(0, 110));
            var statText = CreateText("SlotStat_" + slotIndex, "", 18, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, box, new Vector2(700, 26), new Vector2(0, 60));

            // 候选列表：长枪池每个一把，点击即装入该槽
            var pool = WeaponCatalog.LongGuns();
            float startY = 10, stepY = -46;
            for (int i = 0; i < pool.Count; i++)
            {
                var w = pool[i];
                var btn = CreateButton("SlotPick_" + slotIndex + "_" + w.WeaponId, w.DisplayName, 18, box,
                    new Vector2(340, 38), new Vector2(i % 2 == 0 ? -185 : 185, startY + stepY * (i / 2)),
                    () => OnSlotChanged?.Invoke(slotIndex, w.WeaponId));
                AddToggleOutline(btn, UITheme.Accent);
                _picks.Add(new PickRef
                {
                    Slot = slotIndex,
                    WeaponId = w.WeaponId,
                    Btn = btn,
                    Label = btn != null ? btn.GetComponentInChildren<Text>() : null
                });
            }

            // 记录文本引用，Bind 时刷新
            if (slotIndex == 0) { _slot0Name = nameText; _slot0Stat = statText; }
            else { _slot1Name = nameText; _slot1Stat = statText; }
        }

        private Text _slot0Name;
        private Text _slot0Stat;
        private Text _slot1Name;
        private Text _slot1Stat;

        private void BuildFixedSlot(string title, string weaponId, Vector2 pos)
        {
            var box = CreatePanel("FixedBox_" + weaponId, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(760, 200), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
            box.anchoredPosition = pos;
            CreateText("FixedTitle_" + weaponId, title, 22, UITheme.Accent,
                TextAnchor.MiddleCenter, box, new Vector2(700, 36), new Vector2(0, 60));
            var w = WeaponCatalog.Get(weaponId);
            CreateText("FixedName_" + weaponId, w != null ? w.DisplayName : weaponId, 30, UITheme.TextPrimary,
                TextAnchor.MiddleCenter, box, new Vector2(700, 44), new Vector2(0, 10));
            var statText = CreateText("FixedStat_" + weaponId, Describe(w), 16, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, box, new Vector2(700, 24), new Vector2(0, -40));
            if (w != null && statText != null) _fixedStats.Add(new KeyValuePair<WeaponDef, Text>(w, statText));
        }

        /// <summary>下发设置里的换弹时长（>0 覆盖武器自带），随后刷新所有武器卡速览</summary>
        public void SetReloadDuration(float overrideSec)
        {
            _reloadOverrideSec = overrideSec;
            Refresh();
        }

        public void Bind(LoadoutConfig loadout, TrainingScenario scenario)
        {
            _loadout = loadout ?? LoadoutConfig.Default;
            _scenario = scenario;
            Refresh();
        }

        /// <summary>语言重建后重放已绑定配装（G1-B3）：配装页是"先 Bind 再 NavigateTo"，
        /// Show() 时语言版本不一致会 Rebuild 重建全部子节点——不重刷则槽位名回落初始"-"。</summary>
        public override void Rebuild()
        {
            base.Rebuild();
            Refresh();   // _loadout/_scenario 已缓存；未 Bind 过时 Refresh 对 null 早退
        }

        private void Refresh()
        {
            if (_loadout == null) return;
            var slots = _loadout.Slots();
            if (_slot0Name != null) _slot0Name.text = slots[0] != null ? Localization.Tr(slots[0].DisplayName) : "-";
            if (_slot0Stat != null) _slot0Stat.text = Describe(slots[0]);
            if (_slot1Name != null) _slot1Name.text = slots[1] != null ? Localization.Tr(slots[1].DisplayName) : "-";
            if (_slot1Stat != null) _slot1Stat.text = Describe(slots[1]);
            if (_slot0Name != null) _slot0Name.color = slots[0] != null ? UITheme.Highlight : UITheme.TextPrimary;
            if (_slot1Name != null) _slot1Name.color = slots[1] != null ? UITheme.Highlight : UITheme.TextPrimary;
            foreach (var kv in _fixedStats)
                if (kv.Value != null) kv.Value.text = Describe(kv.Key);
            ApplyPickVisuals(slots);
            if (_summaryText != null)
                _summaryText.text = _scenario != null
                    ? Localization.Tr("即将开始：{0} · 换弹与备弹可在设置页调整", Localization.Tr(_scenario.DisplayName))
                    : Localization.Tr("换弹与备弹可在设置页调整");
        }

        /// <summary>
        /// 标出"该槽当前装备的武器"：高亮底色 + 描边 + 文字转强调色。
        /// 旧实现只把槽位名写在上面，候选按钮本身完全没有选中态，玩家看不出当前选的是哪把
        /// （2026-10-12 真机走查反馈：选中颜色太浅、和背景差不多）。
        /// </summary>
        private void ApplyPickVisuals(WeaponDef[] slots)
        {
            foreach (var p in _picks)
            {
                bool selected = slots != null && p.Slot >= 0 && p.Slot < slots.Length
                    && slots[p.Slot] != null && slots[p.Slot].WeaponId == p.WeaponId;
                ApplyToggleVisual(p.Btn, selected, SelectedBlue, UITheme.ButtonBg);
                if (p.Label != null) p.Label.color = selected ? UITheme.Highlight : UITheme.TextPrimary;
            }
        }

        /// <summary>武器一行速览：射速 / 发射模式 / 弹匣 / 换弹（换弹取"设置覆盖后的生效值"）</summary>
        private string Describe(WeaponDef w)
        {
            if (w == null) return "-";
            // 2026-10-12：玩家原话"匕首攻击取消冷却"——MeleeCooldownSec=0 时改显示"无冷却"
            // 而非"间隔 0.0s"，文案更清晰
            if (w.IsMelee)
            {
                string cdText = w.MeleeCooldownSec > 0f
                    ? Localization.Tr("· 间隔 {0:F1}s", w.MeleeCooldownSec)
                    : Localization.Tr("· 无冷却");
                return Localization.Tr("近战 · 范围 {0:F1}m {1} · 无弹药", w.MeleeRange, cdText);
            }
            string mode;
            switch (w.Mode)
            {
                case FiringMode.Auto: mode = Localization.Tr("全自动"); break;
                case FiringMode.Burst: mode = Localization.Tr("{0} 连发", Mathf.Max(1, w.BurstCount)); break;
                default: mode = Localization.Tr("半自动"); break;
            }
            // 换弹显示"生效值"：设置 ReloadSecOverride>0 时全局覆盖，卡片必须与实战一致
            // （旧实现恒显示武器自带 ReloadSec：卡上写 1.2s、实战却是设置里的 3s）
            float reloadSec = _reloadOverrideSec > 0f ? _reloadOverrideSec : w.ReloadSec;
            return Localization.Tr("{0:F0} rpm · {1} · 弹匣 {2} · 换弹 {3:F1}s", w.FireRateRpm, mode, w.MagSize, reloadSec);
        }
    }
}
