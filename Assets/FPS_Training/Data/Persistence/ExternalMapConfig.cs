using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 地图库外置配置源（2026-10-19 自定义地图系统）。
    ///
    /// 数据文件：`StreamingAssets/config/maps.json`，带 `version` 字段；随包**不**发布该文件
    /// （内置表已含全部地图；用户创建 maps.json 即整体接管地图库），另发 `maps.template.json`
    /// 注释模板作为人工修改的复制源。
    /// 缺失 / 损坏 / 版本不符 → 由调用方回落 MapLibrary 内置表，绝不黑屏。
    /// 解析策略与 ExternalScenarioConfig 一致：整体结构错 → 拒绝；单条 prop 非法 → 跳过并告警。
    /// 解析为纯函数（不碰 IO），便于 EditMode 单测。
    /// </summary>
    public static class ExternalMapConfig
    {
        /// <summary>当前 schema 版本。v1 = 与 MapDefinition 字段一一对应；后续字段演进在本类追加迁移步骤。</summary>
        public const int CurrentVersion = 1;

        [Serializable]
        private class PropDto
        {
            public string kind;
            public string motion;
            public float speed;
            public float range;
            public float angle;
            public float dist;
            public bool faceCenter;
            public float[] size;
        }

        [Serializable]
        private class ScatterDto
        {
            public string kind;
            public float minDist;
            public float maxDist;
            public int count;
            public float[] size;
        }

        [Serializable]
        private class MapDto
        {
            public string id;
            public string displayName;
            public string description;
            public string author;
            public PropDto[] props;
            public ScatterDto[] scatter;
            // 2026-10-20 地图下拉：适用模式白名单（逗号分隔）；缺失 = 全模式通用（兼容旧 maps.json）
            public string modes;
        }

        [Serializable]
        private class RootDto
        {
            public int version;
            public MapDto[] maps;
        }

        /// <summary>
        /// 解析地图库 JSON。整体失败返回 false（调用方回落内置表）；
        /// 单条地图若 kind/motion/size 非法则跳过该条并 LogWarning（不整份作废）。
        /// </summary>
        public static bool TryParse(string json, out List<MapDefinition> maps, out string error)
        {
            maps = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            RootDto root;
            try { root = JsonUtility.FromJson<RootDto>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (root == null || root.maps == null || root.maps.Length == 0)
            { error = "结构不符或 maps 为空"; return false; }

            if (root.version != CurrentVersion)
            { error = $"version={root.version} 不受支持（当前支持 {CurrentVersion}）"; return false; }

            var seen = new HashSet<string>();
            var list = new List<MapDefinition>(root.maps.Length);
            foreach (var d in root.maps)
            {
                if (string.IsNullOrEmpty(d.id) || !seen.Add(d.id))
                { Debug.LogWarning($"[ExternalMapConfig] 跳过 id 缺失或重复的地图条目: {d.id}"); continue; }
                if ((d.props == null || d.props.Length == 0) && (d.scatter == null || d.scatter.Length == 0))
                { Debug.LogWarning($"[ExternalMapConfig] 跳过无 props/scatter 的空地图: {d.id}"); continue; }

                var def = new MapDefinition
                {
                    Id = d.id,
                    DisplayName = string.IsNullOrEmpty(d.displayName) ? d.id : d.displayName,
                    Description = d.description ?? "",
                    Author = string.IsNullOrEmpty(d.author) ? "FPS_Training Tool" : d.author,
                    // modes 缺失/空 = 通用（旧 maps.json 不含此字段时行为不变）
                    Modes = d.modes ?? "",
                };
                if (d.props != null)
                    foreach (var p in d.props) AddValidProp(def, p);
                if (d.scatter != null)
                    foreach (var s in d.scatter) AddValidScatter(def, s);
                list.Add(def);
            }
            if (list.Count == 0) { error = "所有地图条目均非法"; return false; }
            maps = list;
            return true;
        }

        private static void AddValidProp(MapDefinition def, PropDto p)
        {
            if (p == null || string.IsNullOrEmpty(p.kind)) { WarnSkip(def, "prop 缺 kind"); return; }
            if (p.size == null || p.size.Length != 3) { WarnSkip(def, $"prop {p.kind} size 须为 [x,y,z]"); return; }
            def.Props.Add(new MapProp
            {
                Kind = p.kind,
                Motion = string.IsNullOrEmpty(p.motion) ? "static" : p.motion,
                Speed = p.speed, Range = p.range, Angle = p.angle, Dist = p.dist,
                FaceCenter = p.faceCenter, Size = p.size,
            });
        }

        private static void AddValidScatter(MapDefinition def, ScatterDto s)
        {
            if (s == null || string.IsNullOrEmpty(s.kind)) { WarnSkip(def, "scatter 缺 kind"); return; }
            if (s.size == null || s.size.Length != 3) { WarnSkip(def, $"scatter {s.kind} size 须为 [x,y,z]"); return; }
            def.Scatter.Add(new MapScatter
            {
                Kind = s.kind, MinDist = s.minDist, MaxDist = s.maxDist,
                Count = s.count, Size = s.size,
            });
        }

        private static void WarnSkip(MapDefinition def, string reason) =>
            Debug.LogWarning($"[ExternalMapConfig] 地图「{def.Id}」跳过非法条目: {reason}");

        /// <summary>从 StreamingAssets/config/maps.json 读取并解析；文件不存在不算异常（正常走内置表）。</summary>
        public static bool TryLoadFromFile(out List<MapDefinition> maps, out string error)
        {
            maps = null;
            error = null;
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "config", "maps.json");
            if (!StreamingAssetsReader.TryReadSync(path, out var json, out error)) return false;
            return TryParse(json, out maps, out error);
        }
    }
}
