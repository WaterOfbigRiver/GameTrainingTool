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
    /// SettingsPanelView 的 Tab 页构建（T4 大文件拆分，2026-10-21）。
    ///
    /// 承载「页1 灵敏度换算 / 页2 显示设置 / 页3 高级系统」三页的控件构建，从主文件
    /// BuildUI() 中原样搬出（纯搬家：坐标、字号、判据一律不变）。
    ///
    /// 可行性依据：三页块内部各自声明布局局部变量（如页1 的 cX / gx2），
    /// **不依赖** BuildUI 的 startY / rowH / labelX / sliderX，故只需传入三个页容器。
    /// </summary>
    public partial class SettingsPanelView
    {
        /// <summary>构建页1（灵敏度换算）/ 页2（显示设置）/ 页3（高级系统）三页控件。</summary>
        private void BuildSensitivityAndAdvancedTabs(RectTransform p1, RectTransform p2, RectTransform p3)
        {
            // ===== 页1 灵敏度换算 =====
            // 2026-10-14 排版：Tab 分页后本页独占整屏，cX 由 560 改 0 让内容水平居中
            //（旧坐标沿用单页布局时代"右半区"定位，左侧整块空白）。
            // 2026-10-14 二次修正：页容器创建在 Tab 按钮（Root，y∈[298,342]）之后、渲染在上层，
            // 旧按钮组 y=305 会盖住 Tab 文字；现整块下移（按钮组顶 265，距 Tab 栏底 33px），
            // 并拉开按钮组与标题的间距（原 305/250 存在 15px 隐性重叠）。
            float cX = 0f;
            CreateText("ConvTitle", "跨游戏灵敏度换算", 26, UITheme.Accent,
                TextAnchor.MiddleCenter, p1, new Vector2(380, 40), new Vector2(cX, 185));

            // 目标游戏选择（与新手引导共用 GameSettings.SensitivityGameId，并联动换算源）
            float gx2 = cX - 195f, gw2 = 120, gspacing2 = 130;
            for (int i = 0; i < _games.Length; i++)
            {
                var idx = i;
                var gbtn = CreateButton("SetGame_" + i, _games[i].ToUpper(), 18, p1, new Vector2(gw2, 40),
                    new Vector2(gx2 + gspacing2 * idx, 245), () => SelectSetGame(idx));
                _setGameButtons.Add(gbtn);
            }

            // 与"源灵敏度/DPI"行统一：左侧纯标题，右侧滑条旁显示值（游戏名）
            CreateText("ConvSrcLbl", "源", 20, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p1, new Vector2(150, 30), new Vector2(cX - 160, 110));
            _srcGameLabel = CreateText("ConvSrcVal", "CS2", 18, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p1, new Vector2(130, 30), new Vector2(cX + 235, 110));
            _convSrcSlider = CreateSlider("ConvSrc", p1, new Vector2(220, 30), new Vector2(cX + 40, 110), 0, 3, 0,
                v =>
                {
                    _srcIdx = Mathf.RoundToInt(v);
                    if (_srcGameLabel != null) _srcGameLabel.text = _games[_srcIdx].ToUpper();
                });

            CreateText("ConvDstLbl", "目标", 20, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p1, new Vector2(150, 30), new Vector2(cX - 160, 45));
            _dstGameLabel = CreateText("ConvDstVal", "VALORANT", 18, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p1, new Vector2(130, 30), new Vector2(cX + 235, 45));
            CreateSlider("ConvDst", p1, new Vector2(220, 30), new Vector2(cX + 40, 45), 0, 3, 1,
                v =>
                {
                    _dstIdx = Mathf.RoundToInt(v);
                    if (_dstGameLabel != null) _dstGameLabel.text = _games[_dstIdx].ToUpper();
                });

            CreateText("ConvSensLbl", "源灵敏度", 20, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p1, new Vector2(150, 30), new Vector2(cX - 160, -20));
            _convSensLabel = CreateText("ConvSensVal", "1.00", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p1, new Vector2(80, 30), new Vector2(cX + 195, -20));
            _convSensSlider = CreateSlider("ConvSens", p1, new Vector2(220, 30), new Vector2(cX + 40, -20), 0.1f, 10f, 1f,
                v =>
                {
                    if (_convSensLabel != null) _convSensLabel.text = v.ToString("F2");
                });

            CreateText("ConvDpiLbl", "DPI", 20, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p1, new Vector2(150, 30), new Vector2(cX - 160, -85));
            _convDpiLabel = CreateText("ConvDpiVal", "800", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p1, new Vector2(80, 30), new Vector2(cX + 195, -85));
            _convDpiSlider = CreateSlider("ConvDpi", p1, new Vector2(220, 30), new Vector2(cX + 40, -85), 400f, 3200f, 800f,
                v =>
                {
                    if (_convDpiLabel != null) _convDpiLabel.text = $"{Mathf.RoundToInt(v)}";
                });

            _convResultLabel = CreateText("ConvResult", "结果: -", 22, UITheme.Highlight,
                TextAnchor.MiddleCenter, p1, new Vector2(360, 36), new Vector2(cX, -155));

            CreateButton("BtnConvert", "换算", 22, p1, new Vector2(160, 44), new Vector2(cX, -260), ConvertSensitivity);

            // ===== 页2 显示设置 =====
            // 2026-10-14 排版：旧坐标（标题 y=-230、开关 -300~-520）沿用单页布局时代
            // "页面下半区"定位，Tab 化后整块缩在右下角；现整体居中为对称两列栅格。
            // 页内不再重复显示「HUD 组件」标题（顶部 Tab 栏「显示设置」已承载）。
            string[] hudLabels = { "状态栏", "FPS", "场景提示", "准星", "弹药" };
            float hx = -130f, hw = 240, hspacing = 260;
            for (int i = 0; i < _hudIds.Length; i++)
            {
                var idx = i;
                float bx = i == 4 ? hx : hx + hspacing * (i % 2);
                var btn = CreateButton("HudToggle_" + i, Localization.Tr(hudLabels[i]) + Localization.Tr(": 开"), 20, p2, new Vector2(hw, 44),
                    new Vector2(bx, 170 - 60 * (i / 2)), () => ToggleHud(idx));
                _hudToggleButtons.Add(btn);
            }
            CreateText("LblHudOpacity", "透明度", 22, UITheme.TextPrimary, TextAnchor.MiddleRight,
                p2, new Vector2(120, 32), new Vector2(-160, -30));
            _hudOpacitySlider = CreateSlider("HudOpacity", p2, new Vector2(220, 28),
                new Vector2(40, -30), 0.2f, 1f, 1f, v =>
                {
                    if (_current != null && _current.HudComponents != null)
                        foreach (var c in _current.HudComponents) c.Opacity = v;
                    UpdateHudOpacityLabel(v);
                    ApplySettings();
                });
            _hudOpacityLabel = CreateText("ValHudOpacity", "100%", 20, UITheme.TextSecondary, TextAnchor.MiddleLeft,
                p2, new Vector2(80, 30), new Vector2(195, -30));
            // 生成方向预告开关：靶生成瞬间屏幕边缘楔形闪光提示方位；参照"自动换弹"开关写法，
            // 与本页 HUD 组件开关同口径（点击即写 _current 并 ApplySettings 即时生效）
            _spawnHintButton = CreateButton("HudSpawnHint", "", 20, p2, new Vector2(240, 44),
                new Vector2(0, -85), ToggleSpawnHint);
            SyncSpawnHintToggle();
            CreateButton("BtnResetHud", "重置 HUD", 22, p2, new Vector2(200, 44),
                new Vector2(0, -140), ResetHud);

            // ===== 页3 高级系统（不常用，藏在最后；标题已由顶部 Tab 栏的「高级系统」承载，页内不再重复显示）=====
            // 2026-10-14 排版：全部入口收进左右两列，2026-10-15 修正整体居中——
            // 原列中心 -220/+60 的中点在 -80，整块偏左 80px，与居中的 Tab 栏错位（用户实测）；
            // 改为对称 ±140（200 宽按钮 + 80px 中缝），行距与"恢复默认设置"不动。
            CreateButton("BtnCrosshair", "准星设置", 22, p3, new Vector2(200, 50),
                new Vector2(-140, 180), OpenCrosshairPanel);
            CreateButton("BtnCombat", "弹药与换弹", 22, p3, new Vector2(200, 50),
                new Vector2(140, 180), OpenCombatPanel);
            CreateButton("BtnTraining", "训练设置", 22, p3, new Vector2(200, 50),
                new Vector2(-140, 110), OpenTrainingPanel);
            CreateButton("BtnScope", "倍镜设置", 22, p3, new Vector2(200, 50),
                new Vector2(140, 110), OpenScopePanel);
            // 2026-10-15：新增"后坐力与抖动"入口（原右列空槽位）：开火后坐强度 + 呼吸抖动/散布倍率
            CreateButton("BtnRecoil", "后坐力与抖动", 22, p3, new Vector2(200, 50),
                new Vector2(140, 40), OpenRecoilPanel);
            // 2026-10-15：本页按钮统一规格 200x50 / 字号 22（旧 18/16 混排视觉不齐）。
            // 同日精简：移除"导出/导入设置"按钮（配置已在本地存档持久化，整份备份场景低频），
            // 保留语言包导入导出（翻译模板工具）。
            CreateButton("BtnLanguage", LanguageButtonLabel(), 22, p3, new Vector2(200, 50),
                new Vector2(-140, 40), ToggleLanguageDropdown);
            BuildLanguageDropdown(p3);
            // 2026-10-17：UI 字体套选择（现代黑体/古典宋体/日式明朝），交互范式复刻语言下拉
            CreateButton("BtnFontPack", FontButtonLabel(), 22, p3, new Vector2(200, 50),
                new Vector2(-140, -85), ToggleFontDropdown);
            BuildFontDropdown(p3);
            CreateButton("BtnExportLang", "导出语言包", 22, p3, new Vector2(200, 50),
                new Vector2(-140, -20), ExportLangPack);
            CreateButton("BtnImportLang", "导入语言包", 22, p3, new Vector2(200, 50),
                new Vector2(140, -20), ImportLangPacks);
            // 2026-10-20：新增「皮肤」入口（人物/武器皮肤一键切换）
            CreateButton("BtnSkin", "皮肤", 22, p3, new Vector2(200, 50),
                new Vector2(140, -85), OpenSkinPanel);
            // 2026-10-21：新增「手柄」入口（输入模式 / 预设 / 灵敏度 / 死区）
            CreateButton("BtnGamepad", "手柄", 22, p3, new Vector2(200, 50),
                new Vector2(140, -145), OpenGamepadPanel);
            // 全局恢复默认：用字段默认值（new GameSettings()）整体替换当前设置，Rebuild 把键位/准星/倍镜/靶色/语言等
            // 一次性初始化的本地状态一并复位（参照导入设置的刷新范式）。2026-10-15：包确认弹窗防误触。
            CreateButton("BtnResetDefaults", "恢复默认设置", 22, p3, new Vector2(200, 50),
                new Vector2(0, -260), () => ShowConfirm(Localization.Tr("确认恢复全部默认设置？"), ResetAllSettings));
        }
    }
}
