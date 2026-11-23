using System;
using FPS_Training.Data;
using UnityEngine;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 关于页视图：项目信息 + 隐私声明 + 免责声明
    /// 设计文档要求独立视图，合规阶段必须
    /// </summary>
    public class AboutView : ViewBase, IAboutView
    {
        public event Action OnBackRequested;

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            // 标题
            CreateText("Title", "关于 FPS_Training", 48, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(500, 60), new Vector2(0, 280), UITheme.TitleFont);
            // 版本行（T1）：AppVersion 实时拼接，用占位符 key 走本地化（避免整串带版本号查不到 key）
            CreateText("Version", Localization.Tr("版本 {0} · Unity {1}", AppVersion.Display, Application.unityVersion), 20, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(500, 30), new Vector2(0, 230));

            // 项目简介（逐段走本地化，避免整段拼接串查不到 key）
            CreateText("Desc",
                Localization.Tr("FPS_Training 是一款面向 FPS 玩家的基本功训练工具，\n") +
                Localization.Tr("提供静态靶、Flick、跟枪、长距离跟枪四种训练模式，\n") +
                Localization.Tr("支持跨游戏灵敏度换算、训练计划串场、成绩统计与自测评估。"),
                20, UITheme.TextPrimary, TextAnchor.MiddleCenter, Root,
                new Vector2(700, 100), new Vector2(0, 140));

            // 隐私声明（绿底，正向告知）
            var privacyPanel = CreatePanel("Privacy", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(720, 100), new Vector2(0.5f, 0.5f), new Color(0.05f, 0.15f, 0.08f, 0.95f));
            privacyPanel.anchoredPosition = new Vector2(0, 20);
            CreateText("PrivacyTitle", "隐私声明", 22, UITheme.Success,
                TextAnchor.MiddleCenter, privacyPanel, new Vector2(300, 30), new Vector2(0, 30));
            CreateText("PrivacyBody",
                Localization.Tr("本工具完全本地运行：无任何网络请求、无数据上传、无账号系统。\n") +
                Localization.Tr("训练记录与设置仅保存在本机 Exports/ 与 settings.json，可随时手动删除。"),
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, privacyPanel,
                new Vector2(680, 50), new Vector2(0, -10));

            // 免责声明（红底警示）
            var disclaimerPanel = CreatePanel("Disclaimer", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(720, 100), new Vector2(0.5f, 0.5f), new Color(0.20f, 0.05f, 0.05f, 0.95f));
            disclaimerPanel.anchoredPosition = new Vector2(0, -110);
            CreateText("DisclaimerTitle", "免责声明", 22, UITheme.Danger,
                TextAnchor.MiddleCenter, disclaimerPanel, new Vector2(300, 30), new Vector2(0, 30));
            CreateText("DisclaimerBody",
                Localization.Tr("本工具仅供瞄准与反应训练辅助使用，不构成任何医疗、心理或职业电竞建议。\n") +
                Localization.Tr("自测评估结果基于本地模拟数据，不代表是否适合职业电竞，仅供训练参考。"),
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, disclaimerPanel,
                new Vector2(680, 50), new Vector2(0, -10));

            // 返回按钮
            CreateButton("BtnBack", "返回主菜单", 22, Root, new Vector2(220, 50),
                new Vector2(0, -240), () => OnBackRequested?.Invoke());
        }
    }
}
