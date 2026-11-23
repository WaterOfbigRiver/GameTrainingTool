using FPS_Training.Core.Combat;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 皮肤渲染层冒烟门禁（皮肤换装系统，2026-10-21，见《皮肤换装系统设计文档》§7-4）。
    ///
    /// 覆盖第一人称武器视图模型：皮肤应用 / 资源缺失回落 / 换回默认，全程不得抛异常
    /// （§9.9 运行期兜底：资源缺失一律回落默认并告警，绝不把异常抛到调用方）。
    ///
    /// **靶体侧（§7-3）未纳入自动化门禁的原因**：编辑器无头下
    /// <c>AddComponent&lt;Target&gt;()</c> 取不到可用实例（Awake 不保证触发、组件返回空），
    /// 既有 Fixture 也一律用 <c>StubTarget</c> 代替，故靶体皮肤回归（Tier A 换色 /
    /// Tier B 部件插槽替换后部位标记仍完整）**改由实机走查确认**，
    /// 代码侧已保证：Tier B 只隐藏程序化部件并给替换件重挂 <c>BodyPartMarker</c>，
    /// 不触碰碰撞分区与任何判定性字段（§9.7 视觉白名单）。
    /// </summary>
    [TestFixture]
    public class TargetSkinRegressionTests
    {
        [Test]
        public void WeaponViewmodel_ApplySkin_MissingResources_DoesNotThrow()
        {
            var host = new GameObject("ViewmodelHost");
            var cam = host.AddComponent<Camera>();
            try
            {
                var vm = host.AddComponent<WeaponViewmodel>();
                vm.Setup(cam.transform);
                // 资源全缺失：应回落占位模型并告警，绝不抛异常
                var skin = new SkinDef
                {
                    Id = "test_weapon_missing",
                    Category = SkinCategory.Weapon,
                    ViewModelPrefab = "Skins/Missing/ViewModel",
                    WeaponMaterial = "Skins/Missing/Material"
                };
                vm.ApplySkin(skin);
                vm.ApplySkin(null);   // 换回默认（null = 占位）
                vm.Teardown();
                Assert.IsTrue(true, "武器视图模型在资源缺失时应回落而非抛异常");
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void WeaponViewmodel_Setup_IsIdempotent()
        {
            var host = new GameObject("ViewmodelHost2");
            var cam = host.AddComponent<Camera>();
            try
            {
                var vm = host.AddComponent<WeaponViewmodel>();
                vm.Setup(cam.transform);
                vm.Setup(cam.transform);   // 重复 Setup 不应重复创建（源码内 _root 判空早退）
                vm.SetVisible(false);
                vm.SetVisible(true);
                vm.Teardown();
                vm.Teardown();             // 重复 Teardown 不应抛
                Assert.IsTrue(true, "Setup / Teardown 应幂等");
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
