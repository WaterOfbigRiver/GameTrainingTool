using System.Reflection;
using UnityEngine.TestTools;
using FPS_Training.Training.Environment;

namespace FPS_Training.Tests
{
    /// <summary>
    /// EnvironmentField 守护（T2，2026-10-21）：构造、BuildArena（标准/综合）不抛。
    /// BuildArena 会创建挂 SceneProp 的图元；因本 asmdef 不提供 [TearDown]，每个测试末尾手动 Immediate 销毁残留，避免污染场景。
    /// </summary>
    [TestFixture]
    public class EnvironmentFieldTests
    {
        private EnvironmentField _field;

        private static void CleanupProps()
        {
            // BuildArena 创建的图元都挂了 SceneProp 组件；EditMode 下 Immediate 销毁，避免跨测试污染
            foreach (var sp in UnityEngine.Object.FindObjectsOfType<SceneProp>())
                if (sp != null && sp.gameObject != null) UnityEngine.Object.DestroyImmediate(sp.gameObject);
        }

        [Test]
        public void Ctor_Default_NotThrow()
        {
            Assert.DoesNotThrow(() => _field = new EnvironmentField());
            CleanupProps();
        }

        [Test]
        public void Clear_AfterBuild_NotThrow()
        {
            _field = new EnvironmentField();
            Assert.DoesNotThrow(() => _field.BuildArena(UnityEngine.Vector3.zero, 0f));
            Assert.DoesNotThrow(() => _field.Clear());
            CleanupProps();
        }

        [Test]
        public void BuildArena_Standard_NotThrow()
        {
            _field = new EnvironmentField();
            Assert.DoesNotThrow(() => _field.BuildArena(UnityEngine.Vector3.zero, 0f, false));
            CleanupProps();
        }

        [Test]
        public void BuildArena_Comprehensive_NotThrow()
        {
            _field = new EnvironmentField();
            Assert.DoesNotThrow(() => _field.BuildArena(UnityEngine.Vector3.zero, 0f, true));
            CleanupProps();
        }
    }
}
