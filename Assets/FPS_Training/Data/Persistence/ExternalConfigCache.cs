using System.Collections.Generic;
using FPS_Training.Data.Content;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 异步平台（WebGL/Android）外置配置预载缓存（2026-10-20，见 <see cref="StreamingAssetsReader"/>）。
    ///
    /// 这些平台无法在 Boot 同步阶段用 File 读 StreamingAssets，必须由
    /// <see cref="ExternalConfigPreloader"/> 在协程里异步预载并写入本缓存；
    /// 随后各 Library / ConfigLoader / WeaponCatalog 在初始化时优先读本缓存（见其 IsAsyncPlatform 分支）。
    /// 桌面/编辑器不预载，本缓存保持 null，各 Library 走各自同步读（行为不变）。
    /// </summary>
    public static class ExternalConfigCache
    {
        public static List<MapDefinition> Maps;
        public static List<TrainingScenario> Scenarios;
        public static List<GameProfile> GameProfiles;
        public static Dictionary<string, TrainingPlanDefinition> Plans;
        // 内容包（base 包 + Mods）解析后的注册表；异步平台由预载写入，WeaponCatalog 优先读取
        public static ContentRegistry Content;
    }
}
