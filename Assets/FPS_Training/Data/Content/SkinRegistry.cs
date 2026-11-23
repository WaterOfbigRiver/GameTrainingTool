using System.Collections.Generic;
using System.Linq;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 皮肤注册表（皮肤换装系统，2026-10-20）。三层中的第三层，镜像 ContentRegistry。
    ///
    /// 负责 id → SkinDef 的去重与覆盖链记录：玩家包（mod）覆盖内置包（base），
    /// Provenance(id) 可追溯覆盖链（base → mod_x）。仅存已通过 SkinParser 校验的合法皮肤。
    /// </summary>
    public class SkinRegistry
    {
        private readonly Dictionary<string, SkinDef> _defs = new Dictionary<string, SkinDef>();
        private readonly Dictionary<string, string> _provider = new Dictionary<string, string>();
        private readonly Dictionary<string, List<string>> _chain = new Dictionary<string, List<string>>();

        public void Clear()
        {
            _defs.Clear();
            _provider.Clear();
            _chain.Clear();
        }

        public void Register(SkinDef def, string packId)
        {
            if (def == null) return;
            if (_defs.TryGetValue(def.Id, out var existing))
            {
                if (_chain.TryGetValue(def.Id, out var ch))
                    ch.Add(packId);
                else
                    _chain[def.Id] = new List<string> { _provider.GetValueOrDefault(def.Id, "base"), packId };
            }
            else
            {
                _chain[def.Id] = new List<string> { packId };
            }
            _defs[def.Id] = def;
            _provider[def.Id] = packId;
        }

        public bool TryGet(string id, out SkinDef def) => _defs.TryGetValue(id, out def);
        public SkinDef GetOrDefault(string id) => _defs.TryGetValue(id, out var d) ? d : null;
        public bool Has(string id) => _defs.ContainsKey(id);

        /// <summary>全部已注册皮肤（供设置页"皮肤"子面板列举）。</summary>
        public IEnumerable<SkinDef> All => _defs.Values;

        /// <summary>按类别筛选（设置页分别列出人物/武器/配件皮肤）。</summary>
        public List<SkinDef> GetByCategory(SkinCategory category) =>
            _defs.Values.Where(d => d.Category == category).ToList();

        public string Provenance(string id)
        {
            if (_chain.TryGetValue(id, out var ch))
                return string.Join(" → ", ch);
            return _provider.GetValueOrDefault(id, "?");
        }
    }
}
