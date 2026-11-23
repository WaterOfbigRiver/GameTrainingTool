using UnityEngine;

namespace FPS_Training.Training.Pickups
{
    /// <summary>拾取物种类（玩家与敌人共用同一套，AI 只消费 Health）。</summary>
    public enum PickupKind
    {
        /// <summary>血包：按量回血</summary>
        Health = 0,
        /// <summary>手雷补给：+1 颗手雷</summary>
        Grenade = 1,
        /// <summary>烟雾补给：+1 颗烟雾弹</summary>
        Smoke = 2,
        /// <summary>子弹盒：拾取时入库 1 个，使用时为当前非近战武器补 N 发备弹。</summary>
        Ammo = 3
    }

    /// <summary>
    /// 拾取物档案（2026-10-20 战术对抗，设计文档 §4）。纯数据 struct + 纯函数判定。
    ///
    /// 拾取判定刻意用「距离 + 血量」的显式判定而不用 OnTriggerEnter：
    /// ① 项目零 Prefab，拾取物是运行时 CreatePrimitive，加碰撞体触发回调要引入额外层与物理开销；
    /// ② 距离判定与 GamePause 口径一致（由 PickupSystem.Tick 按 dt 驱动，暂停时不调用即冻结）；
    /// ③ 纯函数可 headless 单测，不必搭场景。
    /// </summary>
    public struct PickupDef
    {
        public PickupKind Kind;
        /// <summary>效果量：Health=回血量，Grenade/Smoke=补充个数，Ammo=使用时备弹量；拾取入库个数由 PickupSystem 结算。</summary>
        public float Amount;
        /// <summary>拾取半径 m（过大手感黏、过小容易踩空）。</summary>
        public float Radius;
        /// <summary>拾取后重生倒计时（秒）；0 = 不重生（一次性）。</summary>
        public float RespawnSec;
        /// <summary>敌人 AI 是否会使用（血包 = true，弹药补给 = false：不喂敌人手雷）。</summary>
        public bool EnemiesCanUse;

        /// <summary>结构合法性。</summary>
        public bool IsValid => Radius > 0f && Amount > 0f;

        // ===== 预设 =====

        /// <summary>血包：回 35 点，1.6m 内拾取，20s 重生。</summary>
        public static PickupDef HealthPack => new PickupDef
        {
            Kind = PickupKind.Health, Amount = 35f, Radius = 1.6f, RespawnSec = 20f, EnemiesCanUse = true
        };

        /// <summary>手雷补给：+1 颗，一次性不重生。</summary>
        public static PickupDef GrenadeCrate => new PickupDef
        {
            Kind = PickupKind.Grenade, Amount = 1f, Radius = 1.6f, RespawnSec = 0f, EnemiesCanUse = false
        };

        /// <summary>烟雾补给：+1 颗，一次性不重生。</summary>
        public static PickupDef SmokeCrate => new PickupDef
        {
            Kind = PickupKind.Smoke, Amount = 1f, Radius = 1.6f, RespawnSec = 0f, EnemiesCanUse = false
        };

        /// <summary>子弹盒：使用时为当前非近战武器补最多 30 发备弹，25s 重生（敌人不使用）。</summary>
        public static PickupDef AmmoBox => new PickupDef
        {
            Kind = PickupKind.Ammo, Amount = 30f, Radius = 1.6f, RespawnSec = 25f, EnemiesCanUse = false
        };

        // ===== 判定（纯函数） =====

        /// <summary>本次接触是否真的拾取（距离内 + 种类可用 + 血包不满血）。</summary>
        public static bool ShouldPickup(in PickupDef def, float distance, bool isEnemy, float hp, float maxHp)
        {
            if (!def.IsValid) return false;
            if (distance > def.Radius) return false;
            if (isEnemy && !def.EnemiesCanUse) return false;
            // 满血不浪费：仅敌人侧限制（敌人不会囤血包，满血还去抢血包是浪费）；
            // 玩家侧允许在任意血量拾入背包囤积，"满血时使用无效"的判定在 GadgetController.UseHealthPack
            // （拾取与使用解耦：玩家可先囤，用时才校验血量）。
            if (def.Kind == PickupKind.Health && isEnemy && hp >= maxHp - 0.01f) return false;
            return true;
        }

        /// <summary>实际回血量（钳到上限，避免溢出到 MaxHp 之上）。</summary>
        public static float HealAmount(in PickupDef def, float hp, float maxHp)
            => def.Kind != PickupKind.Health ? 0f : Mathf.Clamp(def.Amount, 0f, maxHp - hp);

        /// <summary>该拾取物是否需要重生（一次性补给不重生）。</summary>
        public static bool IsRespawnable(in PickupDef def) => def.RespawnSec > 0f;
    }
}
