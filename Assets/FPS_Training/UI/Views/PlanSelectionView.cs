using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 训练计划选择视图：列出内置训练计划，点击开始串场训练
    /// </summary>
    public class PlanSelectionView : ViewBase, IPlanSelectionView
    {
        public event System.Action<string> OnSelectPlan;
        public event System.Action OnBackRequested;

        // 缓存最近一次绑定数据；Show() 时重画，覆盖 ViewBase 因切语言 Rebuild 后未重绑定的情况
        private IReadOnlyList<TrainingPlanDefinition> _plans;
        private string _recommendedPlanId = "";   // M2：推荐计划徽标（GameProfileApplier 套用预设时记录）
        private readonly List<GameObject> _planObjects = new List<GameObject>();

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            CreateText("Title", "选择训练计划", 48, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(400, 60), new Vector2(0, 320));

            CreateButton("BtnBack", "返回", 22, Root, new Vector2(160, 50),
                new Vector2(0, -360), () => OnBackRequested?.Invoke());
        }

        public void BindPlans(IReadOnlyList<TrainingPlanDefinition> plans)
        {
            _plans = plans;
            RenderPlans();
        }

        /// <summary>M2：绑定推荐训练计划 id（空 = 无推荐）；匹配的卡片在难度星左侧显示「推荐」徽标。</summary>
        public void BindRecommendedPlanId(string planId)
        {
            _recommendedPlanId = planId ?? "";
            RenderPlans();
        }

        /// <summary>
        /// 渲染计划卡片。先销毁上一次渲染的卡片，再重画——避免 ViewBase 因切语言 Rebuild
        /// （清空 Root 子节点）或重复 Show 导致卡片丢失 / 叠加。数据来自 <see cref="_plans"/>。
        /// </summary>
        private void RenderPlans()
        {
            if (_plans == null) return;
            foreach (var o in _planObjects) Object.Destroy(o);
            _planObjects.Clear();

            // 2026-10-12 排版优化：原卡片 520 宽、文字列仅 300 宽，描述在 300px 内断行成 3 行且垂直
            // 溢出被截。改为：① 卡片 520→720，文字列 300→460；② 名称行右端补难度星级；③ 按钮贴右缘。
            const float cardW = 720f, cardH = 112f, rowH = 132f, startY = 180f;
            const float textW = 460f;
            // 文字列中心 x：卡片左缘 + 24px 内边距 + 列宽一半
            const float textCx = -cardW / 2f + 24f + textW / 2f;
            int i = 0;
            foreach (var plan in _plans)
            {
                var p = plan;

                // 卡片背景（视觉成组，避免名称/描述/按钮散乱）
                var card = CreatePanel("Card_" + p.Id, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(cardW, cardH), new Vector2(0.5f, 0.5f), UITheme.ButtonBg);
                card.anchoredPosition = new Vector2(0, startY - rowH * i);

                // 卡片内：左列名称+描述，名称行右端难度星级，右侧按钮
                CreateText("PlanName_" + p.Id, p.Name, 26, UITheme.Accent,
                    TextAnchor.MiddleLeft, card, new Vector2(textW, 32), new Vector2(textCx, 28));
                CreateText("PlanDesc_" + p.Id, p.Description, 16, UITheme.TextSecondary,
                    TextAnchor.MiddleLeft, card, new Vector2(textW, 40), new Vector2(textCx, -18));
                CreateText("PlanDiff_" + p.Id, DifficultyStars(p.Difficulty), 18, new Color(1f, 0.78f, 0.3f),
                    TextAnchor.MiddleRight, card, new Vector2(160, 32),
                    new Vector2(textCx + textW / 2f - 80f, 28));
                // M2：目标游戏预设推荐的计划打「推荐」徽标（金黄，位于星级左侧，不与星标重叠）
                if (!string.IsNullOrEmpty(_recommendedPlanId) && p.Id == _recommendedPlanId)
                    CreateText("PlanRec_" + p.Id, "推荐", 18, UITheme.Highlight,
                        TextAnchor.MiddleRight, card, new Vector2(90, 28),
                        new Vector2(textCx + textW / 2f - 200f, 28));
                CreateButton("PlanBtn_" + p.Id, "开始训练", 20, card, new Vector2(140, 48),
                    new Vector2(cardW / 2f - 24f - 70f, 0), () => OnSelectPlan?.Invoke(p.Id));
                _planObjects.Add(card.gameObject);
                i++;
            }
        }

        public override void Show()
        {
            base.Show();
            // 重画卡片：覆盖切语言后 ViewBase.Rebuild 清空卡片、却未重新绑定的情况
            RenderPlans();
        }

        /// <summary>难度 1~5 → "★☆☆☆☆" 式星级串（超出范围收敛到 1~5）。</summary>
        private static string DifficultyStars(int difficulty)
        {
            int d = Mathf.Clamp(difficulty, 1, 5);
            return new string('★', d) + new string('☆', 5 - d);
        }
    }
}
