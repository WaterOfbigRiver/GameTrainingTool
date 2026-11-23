using System;
using System.Collections;
using System.Collections.Generic;
using FPS_Training.Data.Content;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 异步平台外置配置预载器（2026-10-20，配合 <see cref="StreamingAssetsReader"/> / <see cref="ExternalConfigCache"/>）。
    ///
    /// 仅 WebGL / Android 需要：Boot 在 <c>Initialize()</c> 之前跑本协程，把 maps / scenarios /
    /// gameprofiles / plans 四份 JSON 以及内容包（base 包 + Mods）经 UnityWebRequest 读入并解析，
    /// 结果写入 <see cref="ExternalConfigCache"/>；任何一份缺失/损坏 → 留空（调用方回落内置表，绝不黑屏）。
    /// 桌面/编辑器走同步读，不经过本预载器。
    /// </summary>
    public static class ExternalConfigPreloader
    {
        public static IEnumerator Preload()
        {
            yield return Load("config/maps.json", (ok, text, err) =>
            {
                if (ok && ExternalMapConfig.TryParse(text, out var maps, out _))
                    ExternalConfigCache.Maps = maps;
                else
                    Debug.LogWarning($"[ExternalConfigPreloader] maps.json 不可用，回落内置表: {err}");
            });

            yield return Load("config/scenarios.json", (ok, text, err) =>
            {
                if (ok && ExternalScenarioConfig.TryParse(text, out var scenarios, out _))
                    ExternalConfigCache.Scenarios = scenarios;
                else
                    Debug.LogWarning($"[ExternalConfigPreloader] scenarios.json 不可用，回落内置表: {err}");
            });

            yield return Load("config/gameprofiles.json", (ok, text, err) =>
            {
                if (ok && ExternalGameProfileConfig.TryParse(text, out var profiles, out _))
                    ExternalConfigCache.GameProfiles = profiles;
                else
                    Debug.LogWarning($"[ExternalConfigPreloader] gameprofiles.json 不可用，回落内置表: {err}");
            });

            yield return Load("config/plans.json", (ok, text, err) =>
            {
                if (ok && ExternalPlanConfig.TryParse(text, out var plans, out _))
                    ExternalConfigCache.Plans = plans;
                else
                    Debug.LogWarning($"[ExternalConfigPreloader] plans.json 不可用，回落内置表: {err}");
            });

            // 内容包：base 走 StreamingAssetsReader 异步读，Mods 仍走 File 扫描（persistentDataPath 可用）
            ContentRegistry contentReg = null;
            List<string> contentErrs = null;
            yield return ContentStore.LoadDefaultAsync((reg, errs) =>
            {
                contentReg = reg;
                contentErrs = errs;
            });
            ExternalConfigCache.Content = contentReg;
            if (contentErrs != null && contentErrs.Count > 0)
                Debug.LogWarning($"[ExternalConfigPreloader] 内容包预载有误（已回落内置武器）: {string.Join("；", contentErrs)}");
        }

        private static IEnumerator Load(string relativePath, Action<bool, string, string> onResolved)
        {
            var full = System.IO.Path.Combine(Application.streamingAssetsPath, relativePath);
            return StreamingAssetsReader.TryReadAsync(full, onResolved);
        }
    }
}
