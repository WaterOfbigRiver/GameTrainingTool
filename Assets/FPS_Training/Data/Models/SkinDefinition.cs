using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 皮肤系统数据模型（皮肤换装系统，2026-10-20）。
    ///
    /// 设计铁律（见《皮肤换装系统设计文档》§9 强制契约）：
    ///  · 皮肤 JSON 只允许引用视觉资源（预制体/材质/贴图/颜色/尺寸），严禁触碰任何判定性字段；
    ///  · 换皮不改手感、不改判定、不改数值。
    ///
    /// 本文件包含：
    ///  · SkinCategory / AccessorySlot：封闭枚举（§9.3）；
    ///  · SkinDefinition：与 skins.json 一一对应的 JSON 反序列化 DTO；
    ///  · SkinDef：运行期皮肤定义（枚举已解析、参数已归一到默认值）；注册表与运行期读取都走它。
    /// </summary>

    /// <summary>皮肤类别（封闭集，§9.3）。非法值整条皮肤跳过 + 告警。</summary>
    public enum SkinCategory
    {
        Character,
        Weapon,
        Accessory
    }

    /// <summary>配件插槽（封闭集，§9.3）。</summary>
    public enum AccessorySlot
    {
        Headgear,
        Backpack,
        Muzzle,
        Scope
    }

    // ===== 以下 DTO 与 JSON 字段严格一一对应（字段名小写蛇形以匹配 JSON）=====

    [Serializable]
    public class CharacterSkinDto
    {
        public string headPrefab = "";
        public string torsoPrefab = "";
        public string limbPrefab = "";
        public string clothingMaterial = "";
        public string tint = "";
        public float sizeScale = 1.0f;
    }

    [Serializable]
    public class WeaponSkinDto
    {
        public string skinId = "default";
        public string viewModelPrefab = "";
        public string material = "";
    }

    [Serializable]
    public class AccessorySkinDto
    {
        public string slot = "";
        public string prefab = "";
    }

    [Serializable]
    public class SkinDefinition
    {
        public string id = "";
        public string category = "";
        public string displayName = "";
        public string author = "FPS_Training";
        public CharacterSkinDto character = null;
        public WeaponSkinDto weapon = null;
        public AccessorySkinDto accessory = null;
    }

    [Serializable]
    public class SkinPackDto
    {
        public int version = 1;
        public List<SkinDefinition> skins = new List<SkinDefinition>();
    }

    /// <summary>
    /// 运行期皮肤定义。由 SkinParser 从 SkinDefinition 校验归一后生成。
    /// 任何字段缺省即取 §9.2 默认值；枚举非法已在解析阶段拦截。
    /// </summary>
    public class SkinDef
    {
        public string Id;
        public SkinCategory Category;
        public string DisplayName;
        public string Author;

        // 人物皮肤（category==Character 时有意义）
        public string HeadPrefab = "";
        public string TorsoPrefab = "";
        public string LimbPrefab = "";
        public string ClothingMaterial = "";
        public Color Tint = Color.white;          // 未指定 tint 时为白色（表示"沿用设置页颜色"）
        public bool HasTint;                       // 是否显式指定了 tint
        public float SizeScale = 1.0f;

        // 武器皮肤（category==Weapon 时有意义）
        public string WeaponSkinId = "default";
        public string ViewModelPrefab = "";
        public string WeaponMaterial = "";

        // 配件皮肤（category==Accessory 时有意义）
        public AccessorySlot Slot = AccessorySlot.Headgear;
        public string AccessoryPrefab = "";

        public bool IsTemplate => Id != null && Id.EndsWith("_template");

        /// <summary>从 JSON DTO 校验并归一；返回 null 表示该条皮肤非法（应跳过 + 告警）。</summary>
        public static SkinDef From(SkinDefinition d, out string error)
        {
            error = null;
            if (d == null) { error = "皮肤条目为空"; return null; }

            if (string.IsNullOrEmpty(d.id))
            {
                error = "皮肤缺少 id";
                return null;
            }
            // §9.1：玩家/Mod 包不得声明 default（保留字）
            if (d.id == "default")
            {
                error = "皮肤 id='default' 为保留字，玩家/Mod 包不得声明";
                return null;
            }
            if (!System.Text.RegularExpressions.Regex.IsMatch(d.id, @"^[a-z][a-z0-9_]*$"))
            {
                error = $"皮肤 id='{d.id}' 不符合命名规范 ^[a-z][a-z0-9_]*$";
                return null;
            }

            var cat = ParseCategory(d.category, out bool catOk);
            if (!catOk)
            {
                error = $"皮肤 '{d.id}' 的 category='{d.category}' 非法（应为 character/weapon/accessory）";
                return null;
            }

            var def = new SkinDef
            {
                Id = d.id,
                Category = cat,
                DisplayName = string.IsNullOrEmpty(d.displayName) ? d.id : d.displayName,
                Author = string.IsNullOrEmpty(d.author) ? "FPS_Training" : d.author
            };

            switch (cat)
            {
                case SkinCategory.Character:
                    if (d.character != null)
                    {
                        def.HeadPrefab = d.character.headPrefab ?? "";
                        def.TorsoPrefab = d.character.torsoPrefab ?? "";
                        def.LimbPrefab = d.character.limbPrefab ?? "";
                        def.ClothingMaterial = d.character.clothingMaterial ?? "";
                        if (!string.IsNullOrEmpty(d.character.tint))
                        {
                            if (ColorUtility.TryParseHtmlString(d.character.tint, out var c))
                            {
                                def.Tint = c;
                                def.HasTint = true;
                            }
                            else
                            {
                                error = $"皮肤 '{d.id}' 的 tint='{d.character.tint}' 颜色解析失败，回落默认";
                                // 非致命：仅该字段回落，不整条丢弃
                                error = null;
                                def.HasTint = false;
                            }
                        }
                        def.SizeScale = Mathf.Clamp(d.character.sizeScale, 0.5f, 2.0f);
                    }
                    break;
                case SkinCategory.Weapon:
                    if (d.weapon != null)
                    {
                        def.WeaponSkinId = string.IsNullOrEmpty(d.weapon.skinId) ? "default" : d.weapon.skinId;
                        def.ViewModelPrefab = d.weapon.viewModelPrefab ?? "";
                        def.WeaponMaterial = d.weapon.material ?? "";
                    }
                    break;
                case SkinCategory.Accessory:
                    if (d.accessory != null)
                    {
                        def.Slot = ParseSlot(d.accessory.slot, out bool slotOk);
                        if (!slotOk)
                        {
                            error = $"皮肤 '{d.id}' 的 accessory.slot='{d.accessory.slot}' 非法";
                            return null;
                        }
                        def.AccessoryPrefab = d.accessory.prefab ?? "";
                    }
                    break;
            }

            return def;
        }

        private static SkinCategory ParseCategory(string s, out bool ok)
        {
            ok = true;
            switch ((s ?? "").ToLowerInvariant())
            {
                case "character": return SkinCategory.Character;
                case "weapon": return SkinCategory.Weapon;
                case "accessory": return SkinCategory.Accessory;
                default: ok = false; return SkinCategory.Character;
            }
        }

        private static AccessorySlot ParseSlot(string s, out bool ok)
        {
            ok = true;
            switch ((s ?? "").ToLowerInvariant())
            {
                case "headgear": return AccessorySlot.Headgear;
                case "backpack": return AccessorySlot.Backpack;
                case "muzzle": return AccessorySlot.Muzzle;
                case "scope": return AccessorySlot.Scope;
                default: ok = false; return AccessorySlot.Headgear;
            }
        }
    }
}
