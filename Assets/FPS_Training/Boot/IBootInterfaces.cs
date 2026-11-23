using System;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 服务注册与解析接口（轻量 DI 容器）
    /// </summary>
    public interface IServiceRegistry
    {
        void RegisterInstance<TInterface>(TInterface instance);
        void RegisterFactory<TInterface>(Func<IServiceRegistry, TInterface> factory);
        TInterface Resolve<TInterface>();
        bool IsRegistered<TInterface>();
        /// <summary>
        /// T5（2026-10-21）：可选解析——未注册返回 false，不抛异常。
        /// 供"服务缺席属正常、有降级路径"的调用点使用，替代 try/catch
        /// 或 <c>IsRegistered + Resolve</c> 的两步写法。
        /// </summary>
        bool TryResolve<TInterface>(out TInterface instance);
    }

    /// <summary>
    /// 场景加载器接口
    /// </summary>
    public interface ISceneLoader
    {
        void LoadScene(string sceneName);
        void LoadSceneAsync(string sceneName, Action onComplete);
    }

    /// <summary>
    /// 游戏启动器接口
    /// </summary>
    public interface IGameBootstrap
    {
        void Initialize();
        T GetService<T>();
    }
}
