using System;
using FPS_Training.Data;
using UnityEngine;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 帮助 / FAQ 页：覆盖新手最常踩的四个误区（短板 #19 / 主线 B）。
    /// 与 AboutView 同构：独立视图 + 返回主菜单；切语言时由 ViewBase 懒重建刷新文案。
    /// 四条误区文案——① 鼠标转不动=点回 Game View 重聚焦；② 失焦暂停后需显式按 Esc/继续；
    /// ③「剩余 X/Y」=活靶/总靶额，打完即结算；④ 训练前背包「随模式」语义（2026-10-22 增补）。
    /// 注意：本页文案暂为硬编码中文；训练前背包的持久化与默认数量分别由
    /// GameSettings.ScenarioLoadouts / LoadoutDefaults 定义。
    /// </summary>
    public class HelpView : ViewBase
    {
        public event Action OnBackRequested;

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            // 标题
            CreateText("Title", "帮助与常见问题", 44, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(800, 60), new Vector2(0, 440), UITheme.TitleFont);

            // 引导语
            CreateText("Intro",
                "以下为新手最常遇到的四个误区，遇到对应现象可先对照排查：",
                20, UITheme.TextSecondary, TextAnchor.MiddleCenter, Root,
                new Vector2(1100, 36), new Vector2(0, 380));

            // 四条误区纵向排布：标题 30h + 正文 100h，标题间步进 170，间隙约 30
            // （2026-10-22 由三条扩为四条并整体重排：318/148/-22/-192，返回键上方留 89 安全距）
            CreateText("M1Title", "误区一 · 鼠标转不动", 24, UITheme.Danger,
                TextAnchor.MiddleCenter, Root, new Vector2(1100, 30), new Vector2(0, 318));
            CreateText("M1Body",
                "在 Unity 编辑器中，如果把焦点切到了 Console、层级面板或其它页签，Game View 会失焦，此时 Unity 完全不派发鼠标键盘事件（Play Mode 仍在跑，但点击全部落空）。解决：点回 Game View（建议勾 Maximize on Play）即可恢复。Linux 下指针锁偶尔释放也会表现为“转不动”，同理点回窗口重聚焦。",
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, Root,
                new Vector2(1100, 100), new Vector2(0, 244));

            CreateText("M2Title", "误区二 · 失焦暂停后无反应", 24, UITheme.Danger,
                TextAnchor.MiddleCenter, Root, new Vector2(1100, 30), new Vector2(0, 148));
            CreateText("M2Body",
                "对局中把鼠标移出游戏窗口会触发自动暂停。回来后不会自动恢复——必须按 Esc 或点「继续」才会重新锁定鼠标、显示准星并恢复视角转动。部分窗口管理器可能吞掉暂停后的第一击，最坏情况多点一次即可。",
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, Root,
                new Vector2(1100, 100), new Vector2(0, 74));

            CreateText("M3Title", "误区三 · 剩余靶数含义", 24, UITheme.Danger,
                TextAnchor.MiddleCenter, Root, new Vector2(1100, 30), new Vector2(0, -22));
            CreateText("M3Body",
                "HUD 右下「剩余 X / Y」中，X = 当前场上活靶数，Y = 本局总靶额。把总靶额打完且清场后，训练会立即弹出结算，不再空场挂机等倒计时。补靶机制保证场上始终有靶可打。",
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, Root,
                new Vector2(1100, 100), new Vector2(0, -96));

            CreateText("M4Title", "误区四 · 训练前背包「随模式」", 24, UITheme.Danger,
                TextAnchor.MiddleCenter, Root, new Vector2(1100, 30), new Vector2(0, -192));
            CreateText("M4Body",
                "训练库右侧「训练前背包」中，手雷/烟雾弹/血包默认显示为「随模式」：不指定数量时由模式决定——乱斗自带手雷 3、烟雾弹 2，其余纯枪法模式一律不带；按 −/+ 指定具体数字后，所有模式都按你带的数量执行，该设置会自动保存。",
                18, UITheme.TextPrimary, TextAnchor.MiddleCenter, Root,
                new Vector2(1100, 100), new Vector2(0, -266));

            // 返回按钮
            CreateButton("BtnBack", "返回主菜单", 22, Root, new Vector2(240, 50),
                new Vector2(0, -430), () => OnBackRequested?.Invoke());
        }
    }
}
