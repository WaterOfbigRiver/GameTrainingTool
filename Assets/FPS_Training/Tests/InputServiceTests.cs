using UnityEngine.TestTools;
using FPS_Training.Core.Input;

namespace FPS_Training.Tests
{
    /// <summary>
    /// InputService 基础守护（T2，2026-10-21）：构造、默认锁定态、灵敏度设置、ForceUnlockFallback
    /// 读写。多为确定性、不依赖真实输入设备。
    /// </summary>
    [TestFixture]
    public class InputServiceTests
    {
        [Test]
        public void Ctor_Default_NotThrow()
        {
            Assert.DoesNotThrow(() => new InputService());
        }

        [Test]
        public void IsLocked_DefaultFalse()
        {
            var svc = new InputService();
            Assert.IsFalse(svc.IsLocked);
        }

        [Test]
        public void SetSensitivity_NotThrow()
        {
            var svc = new InputService();
            Assert.DoesNotThrow(() => svc.SetSensitivity(2f, 3f));
        }

        [Test]
        public void ForceUnlockFallback_SetGet()
        {
            var svc = new InputService();
            svc.ForceUnlockFallback = true;
            Assert.IsTrue(svc.ForceUnlockFallback);
            svc.ForceUnlockFallback = false;
            Assert.IsFalse(svc.ForceUnlockFallback);
        }
    }
}
