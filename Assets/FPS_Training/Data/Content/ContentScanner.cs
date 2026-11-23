using System.Collections.Generic;
using System.IO;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 内容包扫描器（T8，2026-10-16）：扫描器 → 解析器 → 注册表三层中的第一层。
    ///
    /// 双目录约定：
    ///  · base：StreamingAssets/Content/base（内置基线包，只读）；
    ///  · Mods：persistentDataPath/Mods/&lt;包目录&gt;/（玩家包，更新永不覆盖）。
    /// 扫描只找「含 manifest.json 的候选目录」，不解析内容（解析归 ContentParser）。
    /// 目录缺失 / WebGL 读不到 base 时自然产出空结果，由上层回落内置默认。
    /// </summary>
    public static class ContentScanner
    {
        public sealed class PackageLocation
        {
            public string Dir;      // 包目录绝对路径
            public bool IsBase;     // true = 内置基线包（注册顺序恒最先）
        }

        /// <summary>收集候选内容包目录（base 优先，Mods 子目录按名排序保证确定性）。结果追加进 results。</summary>
        public static void Scan(string baseDir, string modsRoot, List<PackageLocation> results)
        {
            var baseManifest = Path.Combine(baseDir, "manifest.json");
            if (File.Exists(baseManifest))
                results.Add(new PackageLocation { Dir = baseDir, IsBase = true });

            ScanMods(modsRoot, results);
        }

        /// <summary>
        /// 仅扫描 Mods 目录（不含 base）。供异步平台单独调用，避免触碰 StreamingAssets 的 URL/jar 路径
        /// （WebGL 上 File.Exists(URL) 可能抛异常，不能放进 Scan 的同步分支）。
        /// Mods 位于 persistentDataPath，在 WebGL（IndexedDB 虚拟 FS）/ Android（真实路径）下 System.IO 可用。
        /// </summary>
        public static void ScanMods(string modsRoot, List<PackageLocation> results)
        {
            if (!string.IsNullOrEmpty(modsRoot) && Directory.Exists(modsRoot))
            {
                foreach (var dir in Directory.GetDirectories(modsRoot))
                {
                    if (File.Exists(Path.Combine(dir, "manifest.json")))
                        results.Add(new PackageLocation { Dir = dir, IsBase = false });
                }
                // GetDirectories 已按名排序（NTFS/FAT/ext4 上默认序可能不同），显式排序保证加载顺序确定性
                results.Sort((a, b) =>
                    a.IsBase == b.IsBase ? string.CompareOrdinal(a.Dir, b.Dir)
                                         : a.IsBase ? -1 : 1);
            }
        }
    }
}
