using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 内容包装载编排（T8，2026-10-16 / 2026-10-20 四端适配）。
    ///
    /// 加载顺序：base 恒最先 → 玩家 Mods 按 dependencies 拓扑（依赖先注册）→ 同 ID 后者覆盖并记链。
    /// 失败策略按包隔离（fail-closed）：清单/武器 JSON 损坏、依赖缺失、依赖环、provides 失实
    /// 都只跳过该包并记错误，不影响其余包；全部失败时上层回落内置默认。
    ///
    /// 四端适配（见待修复清单 P2）：WebGL / Android 的 StreamingAssets 无法用 File 同步读、也无法枚举目录；
    /// 但 base 包结构固定（已知 manifest.json + weapons.json 两份文件），故异步平台改由
    /// <see cref="StreamingAssetsReader"/> 经 UnityWebRequest 逐个读取，再由本类解析注册；
    /// Mods 在 persistentDataPath（WebGL 走 IndexedDB 虚拟 FS、Android 为真实路径，System.IO 可用），
    /// 仍走原 File 扫描。桌面/编辑器/iOS 全部走同步 <see cref="Load"/>（行为不变，单测覆盖）。
    /// 运行时入口：同步 <see cref="LoadDefault"/>（桌面）/ 异步 <see cref="LoadDefaultAsync"/>（WebGL/Android）。
    /// </summary>
    public static class ContentStore
    {
        /// <summary>运行时路径：base = StreamingAssets/Content/base，Mods = persistentDataPath/Mods。</summary>
        public static ContentRegistry LoadDefault(out List<string> errors)
            => Load(
                Path.Combine(Application.streamingAssetsPath, "Content", "base"),
                Path.Combine(Application.persistentDataPath, "Mods"),
                out errors);

        public static ContentRegistry Load(string baseDir, string modsRoot, out List<string> errors)
        {
            errors = new List<string>();
            var registry = new ContentRegistry();

            // 1) 扫描候选包目录（base + Mods）
            var locations = new List<ContentScanner.PackageLocation>();
            try { ContentScanner.Scan(baseDir, modsRoot, locations); }
            catch (Exception ex) { errors.Add("扫描内容目录失败: " + ex.Message); return registry; }

            // 2) 解析各包清单（损坏包跳过）
            var packages = new List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)>();
            foreach (var loc in locations)
            {
                if (!TryAcquireSync(loc, out var mJson, out var wJson, out var err))
                { errors.Add(err); continue; }
                if (TryLoadManifest(mJson, loc.IsBase, out var mf, out var e2))
                {
                    // 包 id 全局唯一：目录重名 / base 与 mods 同 id 会制造混乱的覆盖链，直接拒绝后者
                    if (packages.FindIndex(p => p.Manifest.id == mf.id) >= 0)
                    { errors.Add($"包 id 重复: {mf.id}（目录 {loc.Dir}，后者拒绝）"); continue; }
                    packages.Add((loc, mf, wJson));
                }
                else errors.Add(e2);
            }
            if (packages.Count == 0)
            {
                errors.Add("未发现可用的内容包（base 缺失或全部清单损坏）");
                return registry;
            }

            // 3) 依赖拓扑排序：base 恒最先；mods 依赖先注册；缺依赖 / 成环者拒绝
            var ordered = TopologicalSort(packages, errors);

            // 4) 逐包注册武器
            foreach (var (loc, mf, wJson) in ordered)
                LoadWeapons(wJson, loc, mf, registry, errors);

            Debug.Log($"[Content] 内容包装载完成: 包 {ordered.Count}/{packages.Count} 武器 {registry.Count} 条 错误 {errors.Count} 项" +
                      (errors.Count > 0 ? "｜" + string.Join("；", errors) : ""));
            return registry;
        }

        /// <summary>异步装载入口（WebGL/Android）：base 经 StreamingAssetsReader 异步读，Mods 仍走 File 扫描。</summary>
        public static IEnumerator LoadDefaultAsync(Action<ContentRegistry, List<string>> onDone)
        {
            var baseDir = Path.Combine(Application.streamingAssetsPath, "Content", "base");
            var modsRoot = Path.Combine(Application.persistentDataPath, "Mods");
            yield return LoadAsync(baseDir, modsRoot, onDone);
        }

        private static IEnumerator LoadAsync(string baseDir, string modsRoot, Action<ContentRegistry, List<string>> onDone)
        {
            var errors = new List<string>();
            var registry = new ContentRegistry();
            var packages = new List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)>();

            // base 包：异步平台无法枚举 / 同步读 StreamingAssets，但结构固定，逐文件经 UnityWebRequest 读
            if (StreamingAssetsReader.IsAsyncPlatform)
            {
                bool okM = false; string mJson = null; string mErr = null;
                ContentManifest mf = null; string e2 = null;
                yield return StreamingAssetsReader.TryReadAsync(Path.Combine(baseDir, "manifest.json"),
                    (ok, text, err) => { okM = ok; mJson = text; mErr = err; });
                if (okM && TryLoadManifest(mJson, true, out mf, out e2))
                {
                    bool okW = false; string wJson = null;
                    yield return StreamingAssetsReader.TryReadAsync(Path.Combine(baseDir, "weapons.json"),
                        (ok, text, err) => { okW = ok; wJson = text; });
                    packages.Add((new ContentScanner.PackageLocation { Dir = baseDir, IsBase = true }, mf, okW ? wJson : null));
                }
                else if (!okM) { /* base 缺失，留空由上层回落 */ }
                else errors.Add(mErr ?? e2);

                // Mods：persistentDataPath 在 WebGL/Android 可用 System.IO，单独扫描（不触碰 StreamingAssets URL）
                var modLocs = new List<ContentScanner.PackageLocation>();
                try { ContentScanner.ScanMods(modsRoot, modLocs); }
                catch (Exception ex) { errors.Add("扫描 Mods 失败: " + ex.Message); }
                foreach (var loc in modLocs)
                {
                    if (!TryAcquireSync(loc, out var lmJson, out var lwJson, out var err))
                    { errors.Add(err); continue; }
                    if (TryLoadManifest(lmJson, loc.IsBase, out var mf2, out var e2b))
                    {
                        if (packages.FindIndex(p => p.Manifest.id == mf2.id) >= 0)
                        { errors.Add($"包 id 重复: {mf2.id}"); continue; }
                        packages.Add((loc, mf2, lwJson));
                    }
                    else errors.Add(e2b);
                }
            }
            else
            {
                // 桌面/编辑器：与 Load 同口径（保留以防直接调用 LoadAsync；运行时走 LoadDefault）
                var locations = new List<ContentScanner.PackageLocation>();
                try { ContentScanner.Scan(baseDir, modsRoot, locations); }
                catch (Exception ex) { errors.Add("扫描内容目录失败: " + ex.Message); onDone(registry, errors); yield break; }
                foreach (var loc in locations)
                {
                    if (!TryAcquireSync(loc, out var mJson, out var wJson, out var err))
                    { errors.Add(err); continue; }
                    if (TryLoadManifest(mJson, loc.IsBase, out var mf, out var e2))
                    {
                        if (packages.FindIndex(p => p.Manifest.id == mf.id) >= 0)
                        { errors.Add($"包 id 重复: {mf.id}"); continue; }
                        packages.Add((loc, mf, wJson));
                    }
                    else errors.Add(e2);
                }
            }

            if (packages.Count == 0)
            {
                errors.Add("未发现可用的内容包（base 缺失或全部清单损坏）");
                onDone(registry, errors); yield break;
            }
            var ordered = TopologicalSort(packages, errors);
            foreach (var (loc, mf, wJson) in ordered)
                LoadWeapons(wJson, loc, mf, registry, errors);

            Debug.Log($"[Content] 内容包装载完成(异步): 包 {ordered.Count}/{packages.Count} 武器 {registry.Count} 条 错误 {errors.Count} 项" +
                      (errors.Count > 0 ? "｜" + string.Join("；", errors) : ""));
            onDone(registry, errors);
        }

        /// <summary>同步读取某包的两份 JSON（manifest 必读，weapons 可选）。WebGL/Android 仅用于 persistentDataPath 的 Mods。</summary>
        private static bool TryAcquireSync(ContentScanner.PackageLocation loc, out string manifestJson, out string weaponsJson, out string error)
        {
            manifestJson = null;
            weaponsJson = null;
            error = null;
            try
            {
                var mPath = Path.Combine(loc.Dir, "manifest.json");
                if (!File.Exists(mPath)) { error = "manifest.json 不存在: " + mPath; return false; }
                manifestJson = File.ReadAllText(mPath);
                var wPath = Path.Combine(loc.Dir, "weapons.json");
                if (File.Exists(wPath)) weaponsJson = File.ReadAllText(wPath);
                return true;
            }
            catch (Exception ex)
            {
                error = "读取失败: " + ex.Message;
                return false;
            }
        }

        private static bool TryLoadManifest(string json, bool isBase, out ContentManifest mf, out string error)
        {
            mf = null;
            error = null;
            if (!ContentParser.TryParseManifest(json, out mf, out error)) return false;
            if (isBase && mf.id != "base")
            { error = $"基线包 id 必须为 base（实际 {mf.id}）"; mf = null; return false; }
            return true;
        }

        private static List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)> TopologicalSort(
            List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)> manifests,
            List<string> errors)
        {
            var result = new List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)>();
            var pending = new List<(ContentScanner.PackageLocation Loc, ContentManifest Manifest, string WeaponsJson)>();
            // Z2（2026-10-21）：known 的语义必须是「**已就绪**（已排入 result）的包 id」。
            // 旧实现在这里就把**全部**包 id 装进 known，于是下方「依赖是否 known」判断恒真，
            // 依赖缺失检测形同虚设（只有成环会因"一轮无进展"被顺带检出）。
            // 修复后：依赖指向不存在的包 → 该包永远不就绪 → 被拒绝并给出明确错误。
            var known = new HashSet<string>();
            foreach (var entry in manifests)
            {
                if (entry.Loc.IsBase)
                {
                    result.Add(entry);                 // base 恒最先，天然就绪
                    known.Add(entry.Manifest.id);
                }
                else pending.Add(entry);
            }

            // Kahn 变体：反复装载「依赖全部就绪」的包；一轮无进展即剩环/缺依赖，全部拒绝
            while (pending.Count > 0)
            {
                var ready = new List<int>();
                for (int i = 0; i < pending.Count; i++)
                {
                    var deps = pending[i].Manifest.dependencies;
                    bool ok = true;
                    if (deps != null)   // 未声明依赖 = 无依赖（dependencies 为 null 的合法情况）
                        foreach (var dep in deps)
                            if (!known.Contains(dep)) { ok = false; break; }
                    if (ok) ready.Add(i);
                }
                if (ready.Count == 0)
                {
                    foreach (var entry in pending)
                        errors.Add($"包 {entry.Manifest.id} 被拒绝（依赖缺失或成环: {JoinDeps(entry.Manifest.dependencies)}）");
                    break;
                }
                foreach (var idx in ready)
                {
                    known.Add(pending[idx].Manifest.id);
                    result.Add(pending[idx]);
                }
                for (int i = ready.Count - 1; i >= 0; i--) pending.RemoveAt(ready[i]);
            }
            return result;
        }

        private static void LoadWeapons(
            string weaponsJson, ContentScanner.PackageLocation loc, ContentManifest mf,
            ContentRegistry registry, List<string> errors)
        {
            try
            {
                if (string.IsNullOrEmpty(weaponsJson)) return;   // 本包不提供武器（未来皮肤/地图包），清单仍有效
                if (!ContentParser.TryParseWeapons(weaponsJson, out var defs, out var err))
                { errors.Add($"包 {mf.id} weapons.json 被拒: {err}"); return; }

                // provides 一致性门：weapons.json 出现未声明的 ID = 清单失实，整包拒绝
                foreach (var def in defs)
                {
                    if (Array.IndexOf(mf.provides, def.id) >= 0) continue;
                    errors.Add($"包 {mf.id} weapons.json 含未在 provides 声明的武器 '{def.id}'（清单失实，整包拒绝）");
                    return;
                }

                var converted = new List<WeaponDef>(defs.Count);
                foreach (var def in defs) converted.Add(def.ToWeaponDef());
                registry.RegisterWeapons(mf.id, converted);
            }
            catch (Exception ex)
            {
                errors.Add($"包 {mf.id} 武器装载异常: {ex.Message}");
            }
        }

        private static string JoinDeps(string[] deps)
            => deps == null || deps.Length == 0 ? "（无依赖声明）" : string.Join(", ", deps);
    }
}
