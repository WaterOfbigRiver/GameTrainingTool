using System.Reflection;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 视图语言重建状态重放回归（G1 走查 B2/B3）：
    /// ViewBase.Show() 在语言版本不一致时 Rebuild() 重建全部子节点，而控制器都在
    /// NavigateTo 之前推状态（StartTraining 推武器名/提示/场景提示；配装先 Bind 再导航），
    /// 重建把一次性推入的动态状态清回 BuildUI 初始默认值——
    /// 实测表现为"HUD 顶栏显示初始『武器： 手枪』、实弹却是冲锋枪；配装长枪槽显示『-』"。
    /// 本测试锁死：Rebuild 后一次性推入的状态必须保留（重放）。
    /// </summary>
    [TestFixture]
    public class ViewRebuildStateTests
    {
        private GameObject _viewGo;

        private static object FieldOf(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? obj.GetType().BaseType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(obj) : null;
        }

        /// <summary>EditMode 命令行下 Awake 不自动执行（见 ViewBase 注释），
        /// 反射调用幂等的 EnsureInitialized 强制构建 UI（先例：BootSmokeTests 显式补 Initialize）。</summary>
        private static void EnsureBuilt(ViewBase view)
        {
            var mi = typeof(ViewBase).GetMethod("EnsureInitialized", BindingFlags.NonPublic | BindingFlags.Instance);
            mi?.Invoke(view, null);
        }

        private static void DestroyView(ViewBase view)
        {
            // 只清理测试自建的实例：视图 Root（挂 UIRoot 画布下）+ 组件宿主 GO
            var root = FieldOf(view, "Root") as RectTransform;
            if (root != null) Object.DestroyImmediate(root.gameObject);
            Object.DestroyImmediate(view);
        }

        [Test]
        public void LoadoutView_Rebuild_KeepsBoundSlots()
        {
            _viewGo = new GameObject("LoadoutViewTest");
            var view = _viewGo.AddComponent<LoadoutView>();
            try
            {
                EnsureBuilt(view);
                var loadout = new LoadoutConfig();   // 默认 PrimaryId="rifle"
                view.Bind(loadout, null);
                var before = FieldOf(view, "_slot0Name") as UnityEngine.UI.Text;
                Assert.IsTrue(before != null, "Bind 后应能取到槽位 0 名称文本");
                IsSlotNameRebound(before.text, "Rebuild 前");

                view.Rebuild();   // 模拟 Show() 时的语言版本重建

                var after = FieldOf(view, "_slot0Name") as UnityEngine.UI.Text;
                Assert.IsTrue(after != null, "Rebuild 后应能重新取到槽位 0 名称文本");
                IsSlotNameRebound(after.text, "Rebuild 后");
            }
            finally
            {
                DestroyView(view);
                Object.DestroyImmediate(_viewGo);
                _viewGo = null;
            }
        }

        private static void IsSlotNameRebound(string text, string stage)
        {
            var expected = Localization.Tr(WeaponCatalog.Get("rifle").DisplayName);
            Assert.IsTrue(text != "-", $"{stage}槽位 0 仍显示初始占位\"-\"（Bind 状态被语言重建清空，B3）");
            Assert.AreEqual(expected, text, $"{stage}槽位 0 名称应重放已绑定配装（B3）");
        }

        [Test]
        public void TrainingHUDView_Rebuild_KeepsPushedState()
        {
            _viewGo = new GameObject("TrainingHUDViewTest");
            var view = _viewGo.AddComponent<TrainingHUDView>();
            try
            {
                EnsureBuilt(view);
                view.SetWeapon("冲锋枪");
                view.SetWeaponSwitchHint("提示X");
                view.SetScenePrompt("场景X");

                view.Rebuild();   // 模拟 Show() 时的语言版本重建（B2 现场：推入在 NavigateTo 之前）

                var weapon = FieldOf(view, "_weaponText") as UnityEngine.UI.Text;
                Assert.IsTrue(weapon != null, "Rebuild 后应能取到武器名文本");
                // SetWeapon 现按当前语言翻译 DisplayName（zh-CN 源语言下无变化，故用 Tr 计算期望值）
                Assert.IsTrue(weapon.text.Contains(Localization.Tr("冲锋枪")),
                    $"Rebuild 后武器名回落初始默认\"{weapon.text}\"（一次性推送状态被清空，B2）");
                var hint = FieldOf(view, "_weaponHintText") as UnityEngine.UI.Text;
                Assert.IsTrue(hint != null && hint.text == "提示X", "Rebuild 后换枪键位提示应重放");
                var prompt = FieldOf(view, "_promptText") as UnityEngine.UI.Text;
                Assert.IsTrue(prompt != null && prompt.text == "场景X", "Rebuild 后场景提示应重放");
            }
            finally
            {
                DestroyView(view);
                Object.DestroyImmediate(_viewGo);
                _viewGo = null;
            }
        }

        [Test]
        public void CountdownView_Rebuild_KeepsTaskName()
        {
            _viewGo = new GameObject("CountdownViewTest");
            var view = _viewGo.AddComponent<CountdownView>();
            try
            {
                EnsureBuilt(view);
                var scenario = new TrainingScenario { DisplayName = "三连闪现" };
                view.Begin(scenario);

                var before = FieldOf(view, "_nameText") as UnityEngine.UI.Text;
                Assert.IsTrue(before != null && before.text == Localization.Tr("三连闪现"),
                    "Begin 后应显示任务名");

                view.Rebuild();   // 模拟语言/字体切换重建（F4 现场：任务名只在 Begin 一次性推入）

                var after = FieldOf(view, "_nameText") as UnityEngine.UI.Text;
                Assert.IsTrue(after != null, "Rebuild 后应能重新取到任务名文本");
                Assert.IsTrue(after.text == Localization.Tr("三连闪现"),
                    $"Rebuild 后任务名不应变空（F4：语言/字体重建清空任务名）");
            }
            finally
            {
                DestroyView(view);
                Object.DestroyImmediate(_viewGo);
                _viewGo = null;
            }
        }
    }
}
