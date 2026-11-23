using FPS_Training.Data;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// SettingsPanelView 的「UI 字体」方法组：字体套选择下拉（高级系统页）。
    /// 交互范式与语言下拉完全同构：按钮展开 + 全屏遮罩点空白关闭 + 选中即切换持久化重建。
    /// </summary>
    public partial class SettingsPanelView
    {
        private RectTransform _fontDropdown;   // 字体套下拉列表容器（点按钮展开）
        private GameObject _fontBlocker;       // 全屏透明遮罩：点空白关闭下拉

        private static string FontButtonLabel()
        {
            var pack = FPS_Training.UI.UITheme.FontPacks[0];
            foreach (var p in FPS_Training.UI.UITheme.FontPacks)
                if (p.Id == FPS_Training.UI.UITheme.PackId) { pack = p; break; }
            return Localization.Tr("UI 字体") + ": " + Localization.Tr(pack.NameKey);
        }

        /// <summary>构建字体套下拉列表（默认隐藏）：全屏遮罩 + 纵向排布的全部套按钮，当前套高亮</summary>
        private void BuildFontDropdown(RectTransform parent)
        {
            // 透明遮罩：覆盖整页，点击任意空白处关闭下拉（置于下拉之下）
            _fontBlocker = new GameObject("FontBlocker", typeof(RectTransform));
            _fontBlocker.transform.SetParent(parent, false);
            var brt = _fontBlocker.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var bImg = _fontBlocker.AddComponent<Image>();
            bImg.color = new Color(0, 0, 0, 0);   // 全透明但可接收射线
            bImg.raycastTarget = true;
            var bBtn = _fontBlocker.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            var fontClose = UiClickLog.Wrap("SettingsPanelView", "FontBlocker", "点击空白关闭字体下拉", CloseFontDropdown);
            bBtn.onClick.AddListener(() => fontClose());

            // 下拉容器：纵向布局 + 内容自适应高度
            _fontDropdown = new GameObject("FontDropdown", typeof(RectTransform)).GetComponent<RectTransform>();
            _fontDropdown.SetParent(parent, false);
            _fontDropdown.anchorMin = new Vector2(0.5f, 0.5f);
            _fontDropdown.anchorMax = new Vector2(0.5f, 0.5f);
            _fontDropdown.pivot = new Vector2(0.5f, 1f);                  // 顶部居中，向下展开
            _fontDropdown.anchoredPosition = new Vector2(-140, -85 - 22); // 紧贴「UI 字体」按钮下方
            _fontDropdown.sizeDelta = new Vector2(220, 0);
            var dImg = _fontDropdown.gameObject.AddComponent<Image>();
            dImg.color = UITheme.PanelBg;
            dImg.raycastTarget = true;
            var vlg = _fontDropdown.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = _fontDropdown.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var packs = FPS_Training.UI.UITheme.FontPacks;
            foreach (var pack in packs)
            {
                var packId = pack.Id;
                var btn = CreateButton("FontOpt_" + packId, Localization.Tr(pack.NameKey), 16,
                    _fontDropdown, new Vector2(200, 30), Vector2.zero, () => SelectFontPack(packId));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 30;
                le.flexibleWidth = 1;
                if (packId == FPS_Training.UI.UITheme.PackId)
                    ApplyToggleVisual(btn, true, UITheme.Accent, UITheme.ButtonBg);
            }

            _fontDropdown.gameObject.SetActive(false);
            _fontBlocker.gameObject.SetActive(false);
        }

        /// <summary>点击「UI 字体」按钮：展开/收起下拉列表</summary>
        private void ToggleFontDropdown()
        {
            if (_fontDropdown == null || _fontBlocker == null) return;
            bool open = !_fontDropdown.gameObject.activeSelf;
            _fontDropdown.gameObject.SetActive(open);
            _fontBlocker.gameObject.SetActive(open);
            if (open)
            {
                _fontBlocker.transform.SetAsLastSibling();
                _fontDropdown.transform.SetAsLastSibling();   // 下拉置于遮罩之上
            }
        }

        /// <summary>关闭下拉列表（点空白或选中后调用）</summary>
        private void CloseFontDropdown()
        {
            if (_fontDropdown != null) _fontDropdown.gameObject.SetActive(false);
            if (_fontBlocker != null) _fontBlocker.gameObject.SetActive(false);
        }

        /// <summary>从下拉列表选中某字体套：立即切换、持久化、重建本页，并关闭下拉。
        /// 切套自增 UITheme.Version → 其它视图在 Show 时懒重建（与语言切换同机制）。</summary>
        private void SelectFontPack(string packId)
        {
            if (_current == null) return;
            _current.UiFontPackId = packId;
            // 立即应用（OnSettingsChanged 里也会同步设置，这里先行保证 Rebuild 时缓存已是新套）
            FPS_Training.UI.UITheme.PackId = packId;
            // 立即持久化（GameBootstrap 的 OnSettingsChanged 会 SaveSettings + 再次应用字体套）
            ApplySettings();
            CloseFontDropdown();
            // 重建本页以即时刷新字体与按钮态（其它页在 Show 时懒重建）
            Rebuild();
            BindSettings(_current);
            BindCrosshair(_crosshairSvc);
        }
    }
}
