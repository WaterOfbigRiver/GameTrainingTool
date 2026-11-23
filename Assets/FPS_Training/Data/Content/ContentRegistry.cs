using System.Collections.Generic;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 内容注册表（T8，2026-10-16）：扫描器 → 解析器 → 注册表三层中的第三层。
    ///
    /// 消费层仅通过内容 ID 查询（不依赖文件路径）。加载顺序 base 先注册 → mods 按依赖拓扑，
    /// 同 ID 后注册者覆盖前者，并记录覆盖链日志（如 base → mod_x → mod_y），保证可追溯。
    /// </summary>
    public class ContentRegistry
    {
        private readonly List<WeaponDef> _order = new List<WeaponDef>();          // 注册顺序（覆盖时原位替换）
        private readonly Dictionary<string, WeaponDef> _byId = new Dictionary<string, WeaponDef>();
        private readonly Dictionary<string, string> _chains = new Dictionary<string, string>(); // id → 覆盖链

        /// <summary>已注册武器数（去重后）。</summary>
        public int Count => _byId.Count;

        /// <summary>全部已注册武器（注册顺序；同 ID 覆盖保持原位置）。</summary>
        public IReadOnlyList<WeaponDef> Weapons => _order;

        public bool TryGetWeapon(string id, out WeaponDef def) => _byId.TryGetValue(id, out def);

        /// <summary>覆盖链（如 "base → mod_x"），未注册返回 null。供成绩追溯与诊断。</summary>
        public string Provenance(string id) => _chains.TryGetValue(id, out var chain) ? chain : null;

        /// <summary>按包注册武器；同 ID 覆盖既有注册并记录覆盖链。</summary>
        public void RegisterWeapons(string packageId, IReadOnlyList<WeaponDef> defs)
        {
            if (defs == null) return;
            foreach (var def in defs)
            {
                if (string.IsNullOrEmpty(def?.WeaponId))
                {
                    Debug.LogWarning($"[Content] 包 {packageId} 存在空武器 ID，跳过该条");
                    continue;
                }
                if (_byId.TryGetValue(def.WeaponId, out _))
                {
                    _chains[def.WeaponId] = _chains[def.WeaponId] + " → " + packageId;
                    Debug.Log($"[Content] 武器 '{def.WeaponId}' 被包 '{packageId}' 覆盖（覆盖链: {_chains[def.WeaponId]}）");
                    int idx = _order.FindIndex(w => w.WeaponId == def.WeaponId);
                    _order[idx] = def;
                }
                else
                {
                    _chains[def.WeaponId] = packageId;
                    _order.Add(def);
                }
                _byId[def.WeaponId] = def;
            }
        }
    }
}
