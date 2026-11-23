using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 主菜单视图：标题 + 7 个功能按钮 + 目标游戏选择器（M2 按游戏预设联动）。
    /// UI 结构为静态搭建（BuildUI 一次性生成），事件经 UIRegistrationController 接到控制器。
    /// M2 Rebuild 安全：选择器状态（候选列表/选中 id）全部来自持久层注入的实例字段
    /// （BindGameProfile ← GameSettings.TargetGameProfileId），BuildUI 重建时从字段回读，
    /// 不依赖控件存活；控件引用（label/blocker/feedback）在 BuildUI 开头清空重建（历史 3 次同坑）。
    /// </summary>
    public class MainMenuView : ViewBase, IMainMenuView
    {
        public event Action OnStartTraining;
        public event Action OnOpenPlans;
        public event Action OnOpenStats;
        public event Action OnOpenSettings;
        public event Action OnOpenAbout;
        public event Action OnOpenLoadout;
        public event Action OnQuit;
        /// <summary>打开帮助 / FAQ 页（右上角独立按钮，短板 #19 / 主线 B）</summary>
        public event Action OnOpenHelp;

        // ===== M2 按游戏预设联动：选择器状态与事件 =====
        public event Action<string> OnGameProfileSelected;
        public event Action OnApplyGameProfile;

        private IReadOnlyList<GameProfile> _gpProfiles;   // BindGameProfile 注入的候选（库内全部预设）
        private string _gpSelectedId = "";                // 当前选中 id（"" = 不联动）；持久层回读，不存 UI 字段
        private Text _gpLabel;                            // 下拉按钮上的当前选择文案
        private RectTransform _gpBlocker;                 // 下拉展开时的全屏遮罩（点外部收起）
        private Text _feedbackText;                       // 套用反馈 toast
        private Coroutine _feedbackCoroutine;

        protected override void BuildUI()
        {
            // 背景与标题
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);
            CreateText("Title", "FPS_Training", 64, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(600, 100), new Vector2(0, 280), UITheme.TitleFont);
            CreateText("Subtitle", "FPS 基本功训练工具", 28, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(400, 40), new Vector2(0, 210));

            // 按钮（7 个，等距居中排布）。step 统一取行距，避免逐行手算系数再出"跳行"错位。
            float btnWidth = 300, btnHeight = 52, spacing = 16;
            float startY = 150, step = btnHeight + spacing;
            CreateButton("BtnStart", "开始训练", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 0), () => OnStartTraining?.Invoke());
            CreateButton("BtnPlans", "训练计划", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 1), () => OnOpenPlans?.Invoke());
            CreateButton("BtnStats", "成绩统计", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 2), () => OnOpenStats?.Invoke());
            // 2026-10-14 修复：原系数为 *4（应为 *3），与上一行多空出一整行，导致菜单中部出现一段异常大间隙。
            CreateButton("BtnLoadout", "配装（背包）", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 3), () => OnOpenLoadout?.Invoke());
            CreateButton("BtnSettings", "设置", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 4), () => OnOpenSettings?.Invoke());
            CreateButton("BtnAbout", "关于", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 5), () => OnOpenAbout?.Invoke());
            CreateButton("BtnQuit", "退出", 24, Root, new Vector2(btnWidth, btnHeight),
                new Vector2(0, startY - step * 6), () => OnQuit?.Invoke());

            // 帮助 / FAQ 入口（右上角独立按钮，不挤占主按钮列；短板 #19 / 主线 B）
            CreateButton("BtnHelp", "帮助", 22, Root, new Vector2(170, 46),
                new Vector2(700, 200), () => OnOpenHelp?.Invoke());

            // ===== M2 目标游戏选择器（退出按钮下方一行；标题与七按钮带不动） =====
            // Rebuild 安全：控件引用一律清空重建；旧 toast 协程一并停掉（其回调对已销毁控件判空安全）。
            StopAllCoroutines();
            _feedbackCoroutine = null;
            _gpLabel = null;
            _gpBlocker = null;
            _feedbackText = null;
            float selY = -330f;
            CreateText("GpLabel", "目标游戏", 20, UITheme.TextSecondary, TextAnchor.MiddleRight,
                Root, new Vector2(130, 36), new Vector2(-235, selY));
            var ddBtn = CreateButton("BtnGameProfile", "", 20, Root, new Vector2(210, 40),
                new Vector2(-55, selY), ToggleGameProfileDropdown);
            _gpLabel = ddBtn.GetComponentInChildren<Text>();
            CreateButton("BtnApplyProfile", "一键套用", 20, Root, new Vector2(130, 40),
                new Vector2(110, selY), () => OnApplyGameProfile?.Invoke());
            _feedbackText = CreateText("GpFeedback", "", 18, UITheme.Success, TextAnchor.MiddleCenter,
                Root, new Vector2(640, 30), new Vector2(0, -395));
            _feedbackText.gameObject.SetActive(false);
            RefreshGameProfileLabel();
        }

        // ===== M2：IMainMenuView 实现 =====

        /// <summary>绑定候选（库内全部预设）与当前选中 id；Root 已建时立即刷新按钮文案。</summary>
        public void BindGameProfile(IReadOnlyList<GameProfile> profiles, string selectedId)
        {
            _gpProfiles = profiles;
            _gpSelectedId = selectedId ?? "";
            if (_gpLabel != null) RefreshGameProfileLabel();
        }

        /// <summary>套用反馈 toast：显示接线层生成的本地化文案，3 秒后自动清空。</summary>
        public void ShowApplyFeedback(string message)
        {
            if (_feedbackText == null) return;
            if (_feedbackCoroutine != null) StopCoroutine(_feedbackCoroutine);
            _feedbackText.text = message ?? "";
            _feedbackText.gameObject.SetActive(true);
            _feedbackCoroutine = StartCoroutine(HideFeedbackLater());
        }

        private System.Collections.IEnumerator HideFeedbackLater()
        {
            yield return new WaitForSeconds(3f);
            _feedbackCoroutine = null;
            // Rebuild 后字段被清 null（或指向新控件），旧协程回调不得触碰已销毁对象
            if (_feedbackText != null)
            {
                _feedbackText.text = "";
                _feedbackText.gameObject.SetActive(false);
            }
        }

        private void RefreshGameProfileLabel()
        {
            if (_gpLabel != null) _gpLabel.text = CurrentSelectionLabel();
        }

        private string CurrentSelectionLabel()
        {
            // 手动 .text 赋值不经过 ViewBase 的自动本地化，需显式 Tr（缺译回落中文源）
            if (string.IsNullOrEmpty(_gpSelectedId)) return Localization.Tr("不联动");
            if (_gpProfiles != null)
                foreach (var p in _gpProfiles)
                    if (string.Equals(p.GameId, _gpSelectedId, StringComparison.Ordinal))
                        return Localization.Tr(p.DisplayName);
            return _gpSelectedId;
        }

        // ===== M2：下拉展开/收起（遮罩 + 垂直列表，点击任意处收起） =====

        private void ToggleGameProfileDropdown()
        {
            if (_gpBlocker != null) { CloseGameProfileDropdown(); return; }

            // 全屏半透明遮罩：吃掉外部点击，点任意处收起（列表为遮罩子节点，同销毁）
            var blockerGo = new GameObject("GpDropdownBlocker", typeof(RectTransform), typeof(Image), typeof(Button));
            var blockerRect = blockerGo.GetComponent<RectTransform>();
            blockerRect.SetParent(Root, false);
            blockerRect.anchorMin = Vector2.zero;
            blockerRect.anchorMax = Vector2.one;
            blockerRect.offsetMin = Vector2.zero;
            blockerRect.offsetMax = Vector2.zero;
            blockerGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);
            blockerGo.GetComponent<Image>().raycastTarget = true;
            _gpBlocker = blockerRect;
            blockerGo.GetComponent<Button>().onClick.AddListener(CloseGameProfileDropdown);

            // 选项列表面板：手动布局（固定尺寸 + 显式 anchoredPosition）。
            // 不用 VerticalLayoutGroup+ContentSizeFitter：走查实测首帧布局在玩家包下不刷新，
            // 列表整块不可见（2026-10-17 M2 走查发现）；候选仅 5 项，手动布局完全确定。
            int optH = 40, gap = 4, pad = 6;
            int count = 1 + (_gpProfiles?.Count ?? 0);
            float panelH = pad * 2 + count * optH + (count - 1) * gap;
            var panelGo = new GameObject("GpDropdownPanel", typeof(RectTransform), typeof(Image));
            var panelRect = panelGo.GetComponent<RectTransform>();
            panelRect.SetParent(_gpBlocker, false);
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0f);   // 底边中心，自选择器行向上弹出（行贴近屏底，向下会出屏）
            panelRect.anchoredPosition = new Vector2(-55f, -306f);
            panelRect.sizeDelta = new Vector2(210f, panelH);
            panelGo.GetComponent<Image>().color = UITheme.PanelBg;

            float centerFromTop = pad + optH / 2f;
            AddDropdownOption(panelRect, Localization.Tr("不联动"), "",
                centerFromTop - panelH / 2f);
            if (_gpProfiles != null)
            {
                int i = 1;
                foreach (var p in _gpProfiles)
                {
                    AddDropdownOption(panelRect, Localization.Tr(p.DisplayName), p.GameId,
                        centerFromTop + i * (optH + gap) - panelH / 2f);
                    i++;
                }
            }
            panelGo.transform.SetAsLastSibling();
        }

        private void AddDropdownOption(RectTransform parent, string labelKey, string gameId, float yFromCenter)
        {
            var captured = gameId;
            var b = CreateButton("GpOption", labelKey, 20, parent, new Vector2(194, 40),
                new Vector2(0, yFromCenter), () => SelectGameProfile(captured));
            b.transform.SetAsLastSibling();
        }

        private void SelectGameProfile(string gameId)
        {
            _gpSelectedId = gameId ?? "";
            RefreshGameProfileLabel();
            CloseGameProfileDropdown();
            OnGameProfileSelected?.Invoke(_gpSelectedId);
        }

        private void CloseGameProfileDropdown()
        {
            if (_gpBlocker == null) return;
            Destroy(_gpBlocker.gameObject);
            _gpBlocker = null;
        }
    }
}
