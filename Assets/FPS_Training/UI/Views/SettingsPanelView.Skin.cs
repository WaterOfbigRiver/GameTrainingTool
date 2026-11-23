using FPS_Training.Data.Content;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.UI;
using UnityEngine;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 设置页「皮肤」子面板（皮肤换装系统，2026-10-20）。
    ///
    /// 列出 SkinStore.Default 中可用的「人物皮肤（靶体人形）」与「武器皮肤（第一人称视图模型）」，
    /// 点击即写入 GameSettings.ActiveXxxSkinId 并 ApplySettings()（触发 OnSettingsChanged 即时下发到生成器/武器，下一局/即时生效）。
    /// 视觉白名单约束：仅切换视觉资源，不动任何判定性字段。
    /// </summary>
    public partial class SettingsPanelView
    {
        private RectTransform _skinPanel;

        private void BuildSkinPanel()
        {
            _skinPanel = CreatePanel("SkinPanel", new Vector2(0.16f, 0.10f), new Vector2(0.84f, 0.90f),
                Vector2.zero, new Vector2(0.5f, 0.5f), UITheme.PanelBg);

            CreateText("SkinTitle", "皮肤", 24, UITheme.TextPrimary, TextAnchor.MiddleCenter,
                _skinPanel, new Vector2(420, 40), new Vector2(0, 210));

            CreateText("SkinCharLbl", "人物皮肤（靶体人形外观）", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _skinPanel, new Vector2(380, 30), new Vector2(-170, 160));

            float y = 120f;
            CreateButton("SkinCharDefault", "默认（程序化外观）", 20, _skinPanel, new Vector2(380, 44),
                new Vector2(0, y), () => SelectCharacterSkin("default"));
            y -= 52f;
            foreach (var s in SkinStore.Default.GetByCategory(SkinCategory.Character))
            {
                CreateButton("SkinChar_" + s.Id, s.DisplayName, 20, _skinPanel, new Vector2(380, 44),
                    new Vector2(0, y), () => SelectCharacterSkin(s.Id));
                y -= 52f;
            }

            y -= 24f;
            CreateText("SkinWpnLbl", "武器皮肤（第一人称枪模）", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                _skinPanel, new Vector2(380, 30), new Vector2(-170, y));
            y -= 40f;
            CreateButton("SkinWpnDefault", "默认（占位枪模）", 20, _skinPanel, new Vector2(380, 44),
                new Vector2(0, y), () => SelectWeaponSkin("default"));
            y -= 52f;
            foreach (var s in SkinStore.Default.GetByCategory(SkinCategory.Weapon))
            {
                CreateButton("SkinWpn_" + s.Id, s.DisplayName, 20, _skinPanel, new Vector2(380, 44),
                    new Vector2(0, y), () => SelectWeaponSkin(s.Id));
                y -= 52f;
            }

            CreateButton("SkinBack", "返回", 22, _skinPanel, new Vector2(180, 50),
                new Vector2(0, y - 24f), CloseSkinPanel);

            _skinPanel.gameObject.SetActive(false);
            GameDebugger.Event("Skin", $"皮肤子面板构建完成：人物 {SkinStore.Default.GetByCategory(SkinCategory.Character).Count} / 武器 {SkinStore.Default.GetByCategory(SkinCategory.Weapon).Count}");
        }

        private void SelectCharacterSkin(string id)
        {
            if (_current == null) return;
            _current.ActiveCharacterSkinId = id;
            ApplySettings();   // 触发 OnSettingsChanged → 生成器下一局生效
        }

        private void SelectWeaponSkin(string id)
        {
            if (_current == null) return;
            _current.ActiveWeaponSkinId = id;
            ApplySettings();   // 触发 OnSettingsChanged → 武器视图模型即时换肤
        }

        private void OpenSkinPanel()
        {
            if (_skinPanel != null) _skinPanel.gameObject.SetActive(true);
        }

        private void CloseSkinPanel()
        {
            if (_skinPanel != null) _skinPanel.gameObject.SetActive(false);
        }
    }
}
