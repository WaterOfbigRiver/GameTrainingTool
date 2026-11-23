using System;
using System.Collections.Generic;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 轻量依赖注入容器
    /// 支持：类型映射、单例实例、工厂函数
    /// </summary>
    public class ServiceRegistry : IServiceRegistry
    {
        private readonly Dictionary<Type, Func<IServiceRegistry, object>> _factories = new Dictionary<Type, Func<IServiceRegistry, object>>();
        private readonly Dictionary<Type, object> _instances = new Dictionary<Type, object>();

        public void RegisterInstance<TInterface>(TInterface instance)
        {
            var iface = typeof(TInterface);
            WarnIfOverwriting(iface);
            _instances[iface] = instance;
            _factories[iface] = _ => instance;
        }

        public void RegisterFactory<TInterface>(Func<IServiceRegistry, TInterface> factory)
        {
            var iface = typeof(TInterface);
            WarnIfOverwriting(iface);
            _factories[iface] = registry => factory(registry);
        }

        /// <summary>
        /// T5（2026-10-21）：重复注册此前**静默覆盖**——后注册者悄悄顶掉前一个，
        /// 排查"明明注册了 A 却拿到 B"时毫无痕迹。这里留一条 WARN 让覆盖可见。
        /// 注意：启动期的"按需重注册"属合法用法，仅提示、不阻断。
        /// </summary>
        private void WarnIfOverwriting(Type iface)
        {
            if (!_factories.ContainsKey(iface)) return;
            UnityEngine.Debug.LogWarning($"[ServiceRegistry] 重复注册被覆盖: {iface.Name}"
                + "（后注册者生效；若非预期请检查注册顺序）");
        }

        public TInterface Resolve<TInterface>()
        {
            var iface = typeof(TInterface);
            if (_instances.TryGetValue(iface, out var inst))
                return (TInterface)inst;

            if (_factories.TryGetValue(iface, out var factory))
            {
                var created = factory(this);
                _instances[iface] = created; // 单例缓存
                return (TInterface)created;
            }

            throw new InvalidOperationException($"未注册服务: {iface.Name}");
        }

        public bool IsRegistered<TInterface>()
        {
            return _factories.ContainsKey(typeof(TInterface));
        }

        /// <summary>T5（2026-10-21）：未注册返回 false 而不抛异常（见接口注释）。</summary>
        public bool TryResolve<TInterface>(out TInterface instance)
        {
            var iface = typeof(TInterface);
            if (_instances.TryGetValue(iface, out var inst))
            {
                instance = (TInterface)inst;
                return true;
            }
            if (_factories.TryGetValue(iface, out var factory))
            {
                var created = factory(this);
                _instances[iface] = created; // 单例缓存，与 Resolve 同口径
                instance = (TInterface)created;
                return true;
            }
            instance = default;
            return false;
        }
    }
}
