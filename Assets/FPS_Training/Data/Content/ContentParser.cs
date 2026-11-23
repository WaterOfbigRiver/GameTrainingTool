using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 内容包解析器（T8，2026-10-16）。解析实现为纯函数（不碰 IO），沿用 T4 范式：
    /// 版本门 + 必填校验 + 可读错误；任何失败返回 false，由调用方跳过该包 / 回落内置默认。
    /// </summary>
    public static class ContentParser
    {
        /// <summary>当前内容包 schema 版本。v1 = 清单与武器定义首版；字段演进先在此补迁移再放行。</summary>
        public const int CurrentSchema = 1;

        [Serializable]
        private class WeaponsRootDto
        {
            public int version;
            public WeaponDefinition[] weapons;
        }

        /// <summary>解析 manifest.json。任何失败返回 false 并给出 error（调用方跳过该包）。</summary>
        public static bool TryParseManifest(string json, out ContentManifest manifest, out string error)
        {
            manifest = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            ContentManifest mf;
            try { mf = JsonUtility.FromJson<ContentManifest>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (mf == null) { error = "结构不符"; return false; }

            if (string.IsNullOrEmpty(mf.id) || HasPathChars(mf.id))
            { error = $"包 id 非法: \"{mf.id}\"（需非空且不含路径符）"; return false; }
            if (string.IsNullOrEmpty(mf.version))
            { error = $"包 {mf.id} 缺 version"; return false; }
            // 版本门：当前仅 v1；未来 schema 先在此补迁移逻辑再放行
            if (mf.schema != CurrentSchema)
            { error = $"包 {mf.id} schema={mf.schema} 不受支持（当前支持 {CurrentSchema}）"; return false; }
            if (mf.dependencies == null) mf.dependencies = new string[0];
            if (mf.provides == null) mf.provides = new string[0];
            foreach (var dep in mf.dependencies)
                if (string.IsNullOrEmpty(dep)) { error = $"包 {mf.id} dependencies 存在空条目"; return false; }

            manifest = mf;
            return true;
        }

        /// <summary>解析 weapons.json。任何失败返回 false 并给出 error（调用方跳过该包）。</summary>
        public static bool TryParseWeapons(string json, out List<WeaponDefinition> weapons, out string error)
        {
            weapons = null;
            error = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "内容为空"; return false; }

            WeaponsRootDto root;
            try { root = JsonUtility.FromJson<WeaponsRootDto>(json); }
            catch (Exception ex) { error = "JSON 解析失败: " + ex.Message; return false; }
            if (root == null || root.weapons == null || root.weapons.Length == 0)
            { error = "结构不符或 weapons 为空"; return false; }
            if (root.version != CurrentSchema)
            { error = $"version={root.version} 不受支持（当前支持 {CurrentSchema}）"; return false; }

            var list = new List<WeaponDefinition>(root.weapons.Length);
            var seen = new HashSet<string>();
            foreach (var w in root.weapons)
            {
                if (w == null || string.IsNullOrEmpty(w.id) || HasPathChars(w.id))
                { error = "存在缺失 / 非法的武器 id"; return false; }
                if (!seen.Add(w.id))
                { error = $"武器 id 重复: {w.id}"; return false; }
                if (string.IsNullOrEmpty(w.category) || !Enum.TryParse(w.category, true, out WeaponCategory _))
                { error = $"武器 {w.id} category 非法: {w.category}"; return false; }
                if (!string.IsNullOrEmpty(w.mode) && !Enum.TryParse(w.mode, true, out FiringMode _))
                { error = $"武器 {w.id} mode 非法: {w.mode}"; return false; }
                if (w.ballistics != null && w.ballistics.fireRateRpm <= 0f)
                { error = $"武器 {w.id} fireRateRpm 必须大于 0（实际 {w.ballistics.fireRateRpm}）"; return false; }
                list.Add(w);
            }
            weapons = list;
            return true;
        }

        /// <summary>包 / 武器 id 用作覆盖键与日志标识，禁止路径分隔符等字符。</summary>
        private static bool HasPathChars(string id)
            => id.IndexOf('/') >= 0 || id.IndexOf('\\') >= 0 || id.Trim() != id;
    }
}
