using System;
using FPS_Training.Boot;

namespace FPS_Training.Tests
{
    /// <summary>
    /// ServiceRegistry 门禁（T2 补测，并守护本轮 T5 改动，2026-10-21）。
    ///
    /// 背景：ServiceRegistry 是全局 DI 入口，此前零用例，而它的两个行为一旦被改坏
    /// 会表现为"整局启动失败"或"拿到错误实现"这类最难排查的故障：
    ///  · 单例语义（工厂只调用一次）——被破坏会让每次 Resolve 都产生新实例，状态各存一份；
    ///  · 重复注册"后注册者生效"——被破坏会静默换实现（T5 已补 WARN 让它可见）；
    ///  · 未注册 Resolve 抛异常——Boot 依赖此快速失败，若改成返回 null 会变成"跑了半程才崩"。
    /// 本 Fixture 把上述契约连同 T5 新增的 TryResolve 一并锁死。
    /// </summary>
    [TestFixture]
    public class ServiceRegistryTests
    {
        private interface IFoo { string Name { get; } }
        private sealed class FooA : IFoo { public string Name => "A"; }
        private sealed class FooB : IFoo { public string Name => "B"; }

        [Test]
        public void RegisterInstance_ResolveReturnsSameInstance()
        {
            var reg = new ServiceRegistry();
            var a = new FooA();
            reg.RegisterInstance<IFoo>(a);
            Assert.IsTrue(reg.IsRegistered<IFoo>(), "注册后 IsRegistered 应为 true");
            Assert.IsTrue(ReferenceEquals(reg.Resolve<IFoo>(), a), "RegisterInstance 应返回同一实例（单例语义）");
        }

        [Test]
        public void RegisterFactory_CreatedOnceAndCached()
        {
            var reg = new ServiceRegistry();
            int created = 0;
            reg.RegisterFactory<IFoo>(_ => { created++; return new FooA(); });
            var x = reg.Resolve<IFoo>();
            var y = reg.Resolve<IFoo>();
            Assert.AreEqual(1, created, "工厂应只被调用一次（单例缓存），否则各调用方拿到不同实例");
            Assert.IsTrue(ReferenceEquals(x, y), "两次 Resolve 应为同一实例");
        }

        [Test]
        public void RepeatedRegister_LastOneWins()
        {
            var reg = new ServiceRegistry();
            reg.RegisterInstance<IFoo>(new FooA());
            reg.RegisterInstance<IFoo>(new FooB());   // T5：此处应留一条 WARN（覆盖不再静默）
            Assert.AreEqual("B", reg.Resolve<IFoo>().Name, "重复注册时后注册者生效（既有行为；T5 仅增加告警）");
        }

        [Test]
        public void Resolve_Unregistered_ThrowsInvalidOperation()
        {
            var reg = new ServiceRegistry();
            bool threw = false;
            try { reg.Resolve<IFoo>(); }
            catch (InvalidOperationException) { threw = true; }
            Assert.IsTrue(threw, "未注册服务 Resolve 应抛 InvalidOperationException（Boot 依赖的快速失败契约）");
        }

        [Test]
        public void TryResolve_Unregistered_ReturnsFalse()
        {
            var reg = new ServiceRegistry();
            var ok = reg.TryResolve<IFoo>(out var foo);
            Assert.IsTrue(!ok, "T5：未注册时 TryResolve 应返回 false（不抛异常）");
            Assert.IsTrue(foo == null, "未注册时 out 应为默认值");
        }

        [Test]
        public void TryResolve_Registered_ReturnsInstance()
        {
            var reg = new ServiceRegistry();
            var a = new FooA();
            reg.RegisterInstance<IFoo>(a);
            Assert.IsTrue(reg.TryResolve<IFoo>(out var got), "已注册时 TryResolve 应返回 true");
            Assert.IsTrue(ReferenceEquals(got, a), "TryResolve 应返回注册的实例");
        }
    }
}
