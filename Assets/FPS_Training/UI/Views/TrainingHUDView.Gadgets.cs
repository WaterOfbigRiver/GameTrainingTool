using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// TrainingHUDView 的「背包栏」子面板（2026-10-22 重构）：
    /// 右侧竖排四格（手雷 / 烟雾弹 / 血包 / 子弹盒）+ 单键 B 折叠收拢成贴边页签；
    /// 每格显示「实际单键绑定（G/H/V/T，设置页可改）+ 名称数量」；Ctrl+1/2/3/4 仍恒可用作备用组合键。
    /// 旧版为右下单行文本，与弹药计数（14发/270备）重叠遮挡，已整体移到右侧独立栏。
    ///
    /// UI 元素采用**懒创建**而不是在主 BuildUI 里加一行：
    /// 主文件 TrainingHUDView.cs 是被反复改动的高频文件，多一处改点就多一处冲突面；
    /// 而 ViewBase 在语言/字体切换时会整体 Rebuild（Root 下所有子物体销毁重建），
    /// 被销毁的 UnityEngine.Object 经 `== null` 判定为真（Unity 重载了 ==），
    /// 故这里每次调用先 Ensure 一次即可自愈，无需在 BuildUI 里插桩。
    /// </summary>
    public partial class TrainingHUDView
    {
        private RectTransform _backpackPanel;
        private Text _backpackGrenade;
        private Text _backpackSmoke;
        private Text _backpackHealth;
        private Text _backpackAmmo;
        private Text _backpackTab;
        private Text _gadgetAlert;
        private Text _pickupPrompt;
        private bool _backpackExpanded = true;
        // 实际单键绑定标签（由 GadgetController 从设置下发，覆盖旧版写死的 "Ctrl+N"）
        private string _gkGrenade = "G";
        private string _gkSmoke = "H";
        private string _gkHealth = "V";
        private string _gkAmmo = "T";

        public void SetGadgets(int grenades, int smokes, int healthPacks, int ammoBoxes)
        {
            EnsureGadgetUi();
            SetSlot(_backpackGrenade, _gkGrenade, "手雷 {0}", grenades);
            SetSlot(_backpackSmoke, _gkSmoke, "烟雾 {0}", smokes);
            SetSlot(_backpackHealth, _gkHealth, "血包 {0}", healthPacks);
            SetSlot(_backpackAmmo, _gkAmmo, "子弹盒 {0}", ammoBoxes);
        }

        /// <summary>下发实际单键绑定（手雷/烟雾/血包/子弹盒），替换旧版写死的 Ctrl+1/2/3/4 标签。</summary>
        public void SetGadgetKeys(string grenade, string smoke, string health, string ammo)
        {
            _gkGrenade = string.IsNullOrEmpty(grenade) ? "G" : grenade;
            _gkSmoke = string.IsNullOrEmpty(smoke) ? "H" : smoke;
            _gkHealth = string.IsNullOrEmpty(health) ? "V" : health;
            _gkAmmo = string.IsNullOrEmpty(ammo) ? "T" : ammo;
        }

        /// <summary>单格统一渲染：实际单键标签 + 名称数量；数量 0 转灰提示「没有可用道具」。</summary>
        private static void SetSlot(Text slot, string key, string formatKey, int count)
        {
            if (slot == null) return;
            slot.text = key + "  " + Localization.Tr(formatKey, Mathf.Max(0, count));
            slot.color = count > 0 ? UITheme.Highlight : UITheme.TextSecondary;
        }

        /// <summary>B 键切换折叠/展开（InputService.IsBackpackTogglePressed 边沿触发）。</summary>
        public void ToggleBackpack()
        {
            SetBackpackExpanded(!_backpackExpanded);
        }

        public void SetBackpackExpanded(bool expanded)
        {
            EnsureGadgetUi();
            _backpackExpanded = expanded;
            if (_backpackPanel != null) _backpackPanel.gameObject.SetActive(expanded);
            if (_backpackTab != null) _backpackTab.gameObject.SetActive(!expanded);
        }

        public void SetGadgetAlert(string text)
        {
            EnsureGadgetUi();
            if (_gadgetAlert == null) return;
            var show = !string.IsNullOrEmpty(text);
            _gadgetAlert.gameObject.SetActive(show);
            if (!show) return;
            _gadgetAlert.text = Localization.Tr(text);
            // 红色 = 危险类（手雷预警）；其余提示走强调色，避免"没有手雷了"也被当成致命警告
            _gadgetAlert.color = text.Contains("手雷！") ? Color.red : UITheme.Accent;
        }

        /// <summary>地面拾取提示（按 E 拾取 ×；null = 隐藏）。位于中央预警条上方。</summary>
        public void SetPickupPrompt(string text)
        {
            EnsureGadgetUi();
            if (_pickupPrompt == null) return;
            var show = !string.IsNullOrEmpty(text);
            _pickupPrompt.gameObject.SetActive(show);
            if (show) _pickupPrompt.text = Localization.Tr(text);
        }

        private void EnsureGadgetUi()
        {
            if (_backpackPanel != null && _backpackTab != null && _gadgetAlert != null && _backpackAmmo != null) return;
            if (Root == null) return;

            if (_backpackPanel == null)
            {
                // 背包栏：右缘垂直居中偏上（避开右下弹药计数与准星视线），黑底半透明与武器栏同风格；
                // 底部脚注常驻提示 B 折叠键（2026-10-22 用户反馈"背包的快捷键没显示"）
                _backpackPanel = CreatePanel("BackpackPanel",
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(188f, 224f), new Vector2(1f, 0.5f), new Color(0f, 0f, 0f, 0.55f));
                _backpackPanel.anchoredPosition = new Vector2(-14f, 64f);

                _backpackGrenade = CreateText("BackpackSlot1", "", 20, UITheme.Highlight,
                    TextAnchor.MiddleLeft, _backpackPanel, new Vector2(172f, 32f), new Vector2(0f, 66f));
                _backpackSmoke = CreateText("BackpackSlot2", "", 20, UITheme.Highlight,
                    TextAnchor.MiddleLeft, _backpackPanel, new Vector2(172f, 32f), new Vector2(0f, 22f));
                _backpackHealth = CreateText("BackpackSlot3", "", 20, UITheme.Highlight,
                    TextAnchor.MiddleLeft, _backpackPanel, new Vector2(172f, 32f), new Vector2(0f, -22f));
                _backpackAmmo = CreateText("BackpackSlot4", "", 20, UITheme.Highlight,
                    TextAnchor.MiddleLeft, _backpackPanel, new Vector2(172f, 32f), new Vector2(0f, -66f));
                // 底部脚注常驻提示 B 折叠键（2026-10-22 用户反馈"背包的快捷键没显示"）
                CreateText("BackpackFooter", Localization.Tr("B 收起"), 16, UITheme.TextSecondary,
                    TextAnchor.MiddleCenter, _backpackPanel, new Vector2(172f, 26f), new Vector2(0f, -100f));
            }

            if (_backpackTab == null)
            {
                // 折叠态：贴边小页签，保持入口可见（B 展开）
                var tab = CreatePanel("BackpackTab",
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(104f, 34f), new Vector2(1f, 0.5f), new Color(0f, 0f, 0f, 0.55f));
                tab.anchoredPosition = new Vector2(-6f, 64f);
                _backpackTab = CreateText("BackpackTabLabel", Localization.Tr("背包 (B)"), 18, UITheme.TextSecondary,
                    TextAnchor.MiddleCenter, tab, new Vector2(104f, 34f), Vector2.zero);
                tab.gameObject.SetActive(false);
            }

            if (_gadgetAlert == null)
            {
                // 提示条：屏幕正中偏下（敌雷预警必须挡在视野中央才来得及反应）
                _gadgetAlert = CreateText("GadgetAlert", "", 30, UITheme.Accent,
                    TextAnchor.MiddleCenter, Root, new Vector2(460, 48), Vector2.zero);
                var art = _gadgetAlert.rectTransform;
                art.anchorMin = new Vector2(0.5f, 0.5f);
                art.anchorMax = new Vector2(0.5f, 0.5f);
                art.pivot = new Vector2(0.5f, 0.5f);
                art.anchoredPosition = new Vector2(0f, -150f);
                _gadgetAlert.gameObject.SetActive(false);
            }

            if (_pickupPrompt == null)
            {
                // 拾取提示：预警条上方（走近地面道具时显示「按 E 拾取 ×」）
                _pickupPrompt = CreateText("PickupPrompt", "", 20, UITheme.Accent,
                    TextAnchor.MiddleCenter, Root, new Vector2(360, 30), Vector2.zero);
                var prt = _pickupPrompt.rectTransform;
                prt.anchorMin = new Vector2(0.5f, 0.5f);
                prt.anchorMax = new Vector2(0.5f, 0.5f);
                prt.pivot = new Vector2(0.5f, 0.5f);
                prt.anchoredPosition = new Vector2(0f, -108f);
                _pickupPrompt.gameObject.SetActive(false);
            }

            SetBackpackExpanded(_backpackExpanded);
        }
    }
}
