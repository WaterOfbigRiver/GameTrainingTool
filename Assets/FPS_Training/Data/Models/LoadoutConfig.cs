using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 开局配装（背包）：2 把长枪 + 1 把手枪 + 1 把匕首。
    /// 只有配装里的槽位能在训练中用数字键切换（这就是"背包"的约束意义）。
    /// </summary>
    [Serializable]
    public class LoadoutConfig
    {
        public string PrimaryId = "rifle";    // 长枪槽 1（数字键 1）
        public string SecondaryId = "smg";    // 长枪槽 2（数字键 2）
        public string PistolId = "pistol";    // 手枪槽（数字键 3）
        public string KnifeId = "knife";      // 匕首槽（数字键 4，固定）

        /// <summary>按槽位顺序取武器定义（0=长枪1, 1=长枪2, 2=手枪, 3=匕首）</summary>
        public WeaponDef[] Slots()
        {
            return new[]
            {
                WeaponCatalog.Get(PrimaryId),
                WeaponCatalog.Get(SecondaryId),
                WeaponCatalog.Get(PistolId),
                WeaponCatalog.Get(KnifeId)
            };
        }

        /// <summary>索引越界或空槽时返回 null</summary>
        public WeaponDef SlotAt(int index)
        {
            var slots = Slots();
            return index >= 0 && index < slots.Length ? slots[index] : null;
        }

        /// <summary>
        /// 校验与净化：槽位 id 非法（库里没有 / 类别不符）时回退到该槽位默认武器，
        /// 避免 settings.json 被手改后出现"配装里是不存在的枪"。
        /// </summary>
        public void Sanitize()
        {
            PrimaryId = NormalizeSlot(PrimaryId, WeaponSlotKind.LongGun, "rifle");
            SecondaryId = NormalizeSlot(SecondaryId, WeaponSlotKind.LongGun, "smg");
            PistolId = NormalizeSlot(PistolId, WeaponSlotKind.Sidearm, "pistol");
            KnifeId = NormalizeSlot(KnifeId, WeaponSlotKind.Melee, "knife");
        }

        private static string NormalizeSlot(string id, WeaponSlotKind kind, string fallback)
        {
            var def = WeaponCatalog.Get(id);
            if (def == null || def.WeaponId != id) return fallback;
            switch (kind)
            {
                case WeaponSlotKind.LongGun: return WeaponCatalog.IsLongGun(def) ? id : fallback;
                case WeaponSlotKind.Sidearm: return def.Category == WeaponCategory.Pistol ? id : fallback;
                case WeaponSlotKind.Melee: return def.IsMelee ? id : fallback;
                default: return id;
            }
        }

        private enum WeaponSlotKind { LongGun, Sidearm, Melee }

        public static LoadoutConfig Default => new LoadoutConfig();
    }
}
