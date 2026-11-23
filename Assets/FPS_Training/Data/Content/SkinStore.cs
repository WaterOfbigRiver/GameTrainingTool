using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;
using UnityEngine.Networking;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 皮肤包加载器（皮肤换装系统，2026-10-20）。镜像 ContentStore，但仅处理 skins.json。
    ///
    /// 复用 T8 同一套：ContentScanner 扫描 → ContentParser.TryParseManifest 校验 provides 一致性
    /// → SkinParser 解析 skins.json → SkinRegistry 注册（覆盖链）。base 包只读、Mods 包覆盖。
    /// 与武器包完全独立：各自只认领本命名空间的 id。
    /// </summary>
    public static class SkinStore
    {
        private static SkinRegistry _default = new SkinRegistry();

        /// <summary>最近一次 LoadDefault 的结果（运行期读取皮肤走这里）。</summary>
        public static SkinRegistry Default => _default;

        /// <summary>同步加载（桌面/移动/编辑器；WebGL 在 StreamingAssets 可读时也可用）。</summary>
        public static SkinRegistry Load(string baseDir, string modsRoot, out List<string> errors)
        {
            errors = new List<string>();
            var registry = new SkinRegistry();

            var pkgs = new List<ContentScanner.PackageLocation>();
            ContentScanner.Scan(baseDir, modsRoot, pkgs);

            foreach (var pkg in pkgs)
            {
                var manifestPath = Path.Combine(pkg.Dir, "manifest.json");
                if (!File.Exists(manifestPath))
                {
                    errors.Add($"[Skin] 跳过包 {pkg.Dir}（无 manifest.json）");
                    continue;
                }

                if (!ContentParser.TryParseManifest(File.ReadAllText(manifestPath), out var mf, out var mfErr))
                {
                    errors.Add($"[Skin] 跳过包 {pkg.Dir}（manifest 解析失败: {mfErr}）");
                    continue;
                }

                var skinsPath = Path.Combine(pkg.Dir, "skins.json");
                if (!File.Exists(skinsPath))
                    continue; // 该包不含皮肤，正常跳过

                string json;
                try { json = File.ReadAllText(skinsPath); }
                catch (Exception ex)
                {
                    errors.Add($"[Skin] 读取 {skinsPath} 失败: {ex.Message}");
                    continue;
                }

                if (!SkinParser.TryParseSkins(json, out var skins, out var perr))
                {
                    foreach (var e in perr) errors.Add($"[Skin] {pkg.Dir}: {e}");
                    continue; // 整份回落（version 非法等）
                }
                foreach (var e in perr) errors.Add($"[Skin] {pkg.Dir}: {e}");

                // §9.6：皮肤 id 必须在 manifest.provides 中声明，否则跳过整包（与 T8 武器同严）
                var declared = ManifestProvides(mf);
                var packId = pkg.IsBase ? "base" : Path.GetFileName(pkg.Dir);
                var notDeclared = skins.Where(s => !declared.Contains(s.Id)).ToList();
                if (notDeclared.Count > 0)
                {
                    errors.Add($"[Skin] 跳过包 {pkg.Dir}（皮肤 id 未在 manifest.provides 声明: {string.Join(",", notDeclared.Select(s => s.Id))}）");
                    continue;
                }

                foreach (var s in skins)
                    registry.Register(s, packId);
            }

            return registry;
        }

        /// <summary>异步加载（WebGL：base 走 UnityWebRequest，Mods 走 System.IO）。</summary>
        public static async Task<SkinRegistry> LoadAsync(string baseDir, string modsRoot, Action<string> onError)
        {
            var registry = new SkinRegistry();
            var results = new List<ContentScanner.PackageLocation>();
            ContentScanner.Scan(baseDir, modsRoot, results);
            if (results.Count == 0)
                return registry;

            if (results[0].IsBase)
            {
                // 内置 base 在 WebGL 上 StreamingAssets 是 URL，必须用 WebRequest
                var manifestUrl = Path.Combine(results[0].Dir, "manifest.json");
                var manifestRaw = await GetRaw(manifestUrl, onError);
                if (manifestRaw == null || !ContentParser.TryParseManifest(manifestRaw, out var mf, out var mfErr))
                {
                    onError?.Invoke("[Skin] base 包 manifest 读取/解析失败");
                    return registry;
                }
                var skinsUrl = Path.Combine(results[0].Dir, "skins.json");
                var skinsRaw = await GetRaw(skinsUrl, onError);
                if (!string.IsNullOrEmpty(skinsRaw))
                    RegisterFromJson(registry, skinsRaw, "base", mf, onError);

                // Mods：persistentDataPath 在 WebGL 为 IndexedDB 虚拟 FS，System.IO 可用
                for (int i = 1; i < results.Count; i++)
                    await LoadModPackage(results[i], registry, onError);
            }
            else
            {
                foreach (var pkg in results)
                    await LoadModPackage(pkg, registry, onError);
            }

            return registry;
        }

        private static async Task LoadModPackage(ContentScanner.PackageLocation pkg, SkinRegistry registry, Action<string> onError)
        {
            var manifestPath = Path.Combine(pkg.Dir, "manifest.json");
            if (!File.Exists(manifestPath)) { onError?.Invoke($"[Skin] 跳过 Mod 包 {pkg.Dir}（无 manifest）"); return; }
            if (!ContentParser.TryParseManifest(File.ReadAllText(manifestPath), out var mf, out var mfErr)) { onError?.Invoke($"[Skin] 跳过 Mod 包 {pkg.Dir}（manifest 失败: {mfErr}）"); return; }
            var skinsPath = Path.Combine(pkg.Dir, "skins.json");
            if (!File.Exists(skinsPath)) return;
            RegisterFromJson(registry, File.ReadAllText(skinsPath), Path.GetFileName(pkg.Dir), mf, onError);
        }

        private static void RegisterFromJson(SkinRegistry registry, string json, string packId, ContentManifest mf, Action<string> onError)
        {
            if (!SkinParser.TryParseSkins(json, out var skins, out var perr))
            {
                foreach (var e in perr) onError?.Invoke($"[Skin] {packId}: {e}");
                return;
            }
            foreach (var e in perr) onError?.Invoke($"[Skin] {packId}: {e}");
            var declared = ManifestProvides(mf);
            var notDeclared = skins.Where(s => !declared.Contains(s.Id)).ToList();
            if (notDeclared.Count > 0)
            {
                onError?.Invoke($"[Skin] 跳过包 {packId}（皮肤 id 未声明: {string.Join(",", notDeclared.Select(s => s.Id))}）");
                return;
            }
            foreach (var s in skins) registry.Register(s, packId);
        }

        private static HashSet<string> ManifestProvides(ContentManifest mf)
        {
            var set = new HashSet<string>();
            if (mf != null && mf.provides != null)
                foreach (var id in mf.provides) if (!string.IsNullOrEmpty(id)) set.Add(id);
            return set;
        }

        // 2026-10-20 修复：Data asmdef 不可见 UnityEngine.Networking（UnityWebRequest），直接引用会 CS0103 整包编不过；
        // 按项目既定约定（见 StreamingAssetsReader 注释）经 StreamingAssetsReader.TryReadAsync 委托到默认程序集注入的
        // AsyncReader（那里才可见 UnityWebRequest），用临时协程宿主把协程结果桥接回 Task<string>。
        private static Task<string> GetRaw(string url, Action<string> onError)
        {
            var tcs = new TaskCompletionSource<string>();
            var host = new GameObject("SkinStoreCoroutineHost").AddComponent<CoroutineHost>();
            host.StartCoroutine(StreamingAssetsReader.TryReadAsync(url, (ok, text, err) =>
            {
                if (!ok)
                {
                    onError?.Invoke($"[Skin] 读取失败 {url}: {err}");
                    tcs.TrySetResult(null);
                }
                else
                {
                    tcs.TrySetResult(text);
                }
                UnityEngine.Object.Destroy(host.gameObject);
            }));
            return tcs.Task;
        }

        // 协程宿主：仅用于驱动 StreamingAssetsReader 的协程并把结果桥接回 Task（Data asmdef 无 UnityWebRequest 模块）。
        private sealed class CoroutineHost : MonoBehaviour { }

        // ===== 便捷入口（镜像 ContentStore.LoadDefault）=====

        public static SkinRegistry LoadDefault()
        {
            var baseDir = Path.Combine(Application.streamingAssetsPath, "Content", "base");
            var modsRoot = Path.Combine(Application.persistentDataPath, "Mods");
            _default = Load(baseDir, modsRoot, out var errors);
            foreach (var e in errors) Debug.LogWarning(e);
            return _default;
        }

        public static async Task<SkinRegistry> LoadDefaultAsync()
        {
            var baseDir = Path.Combine(Application.streamingAssetsPath, "Content", "base");
            var modsRoot = Path.Combine(Application.persistentDataPath, "Mods");
            _default = await LoadAsync(baseDir, modsRoot, e => Debug.LogWarning(e));
            return _default;
        }

        /// <summary>运行期按类别取全部可用皮肤（设置页列举用）。</summary>
        public static List<SkinDef> GetAvailable(SkinCategory category)
        {
            return _default != null ? _default.GetByCategory(category) : new List<SkinDef>();
        }
    }
}
