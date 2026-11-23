using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 皮肤包解析器（皮肤换装系统，2026-10-20）。三层中的第二层，镜像 ContentParser.TryParseWeapons。
    ///
    /// 与 T8 同策略：
    ///  · 顶层 version 必须为 1（与 weapons schema 一致），否则整份回落；
    ///  · 单条皮肤非法（id/命名/category/slot 不合规）→ 仅跳过该条 + 记录 error，不整包作废；
    ///  · tint 颜色解析失败 → 仅该字段回落默认，不丢弃整条。
    /// </summary>
    public static class SkinParser
    {
        /// <summary>
        /// 解析 skins.json 文本为运行期 SkinDef 列表。
        /// </summary>
        /// <param name="json">skins.json 文本</param>
        /// <param name="skins">合法且已归一的皮肤（不含模板条目）</param>
        /// <param name="errors">逐条告警/错误（供上层记录 LogWarning）</param>
        /// <returns>结构是否解析成功（version 合法、JSON 可反序列化）。即便有单条被跳过仍返回 true。</returns>
        public static bool TryParseSkins(string json, out List<SkinDef> skins, out List<string> errors)
        {
            skins = new List<SkinDef>();
            errors = new List<string>();

            if (string.IsNullOrEmpty(json))
            {
                errors.Add("skins.json 为空");
                return false;
            }

            SkinPackDto pack;
            try
            {
                pack = JsonUtility.FromJson<SkinPackDto>(json);
            }
            catch (System.Exception ex)
            {
                errors.Add("skins.json 反序列化失败: " + ex.Message);
                return false;
            }

            if (pack == null)
            {
                errors.Add("skins.json 结构非法（根对象为空）");
                return false;
            }
            if (pack.version != 1)
            {
                errors.Add($"skins.json version={pack.version} 不被支持（仅支持 1），整份回落默认");
                return false;
            }
            if (pack.skins == null || pack.skins.Count == 0)
            {
                // 合法但为空：不报错，返回空列表（该包不含皮肤）
                return true;
            }

            foreach (var d in pack.skins)
            {
                var def = SkinDef.From(d, out string err);
                if (def == null)
                {
                    if (!string.IsNullOrEmpty(err)) errors.Add(err);
                    continue;
                }
                if (def.IsTemplate)
                    continue; // 模板条目不进注册表（§9.8）
                skins.Add(def);
            }

            return true;
        }

        /// <summary>仅校验 version（供上层在读取前快速判断是否需要回落）。</summary>
        public static bool IsSupportedVersion(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                var pack = JsonUtility.FromJson<SkinPackDto>(json);
                return pack != null && pack.version == 1;
            }
            catch
            {
                return false;
            }
        }
    }
}
