namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 武器大类
    /// </summary>
    public enum WeaponCategory
    {
        Pistol,        // 手枪
        Smg,           // 冲锋枪
        AssaultRifle,  // 突击步枪
        MachineGun,    // 机枪
        Sniper,        // 狙击枪
        Shotgun,       // 霰弹枪
        Knife          // 匕首（近战，无弹药）
    }

    /// <summary>
    /// 开火模式
    /// </summary>
    public enum FiringMode
    {
        Semi,  // 半自动（每次扣扳机一发）
        Auto,  // 全自动（按住连发）
        Burst  // 点射（每次扣扳机连发 BurstCount 发，中途松手即中断）
    }

    /// <summary>
    /// 武器配方（纯数据，无 Unity 依赖，可被序列化/配置驱动）
    ///
    /// 设计要点：
    /// - 攻击力 = <see cref="BaseDamage"/>，作用于靶体血量。
    /// - 速度   = <see cref="FireRateRpm"/>（每分钟射速）。
    /// - 后座力 = <see cref="RecoilPitchDeg"/>（每发抬枪角度）+ <see cref="RecoilYawDeg"/>（水平随机偏移）。
    /// - 抖动稳定性 = 由 <see cref="Stability"/>（0~1，越大越稳）换算的呼吸/手抖幅度 <see cref="SwayAmplitudeDeg"/>。
    /// - 弹道扩散 = <see cref="SpreadDeg"/>（基础腰射锥角，连射时随后座叠加）。
    /// - 部位伤害倍率：击中不同身体部位的最终伤害 = BaseDamage × 对应倍率。
    /// </summary>
    public class WeaponDef
    {
        public string WeaponId;
        public string DisplayName;
        public WeaponCategory Category;
        public FiringMode Mode = FiringMode.Semi;

        public float FireRateRpm = 600f;   // 射速（发/分）
        public float BaseDamage = 25f;     // 单发基础伤害

        public float RecoilPitchDeg = 1.0f; // 每发垂直后座（度）
        public float RecoilYawDeg = 0.3f;   // 每发水平随机后座（度）
        /// <summary>
        /// 后坐模型开关：
        /// - false（默认）= 确定性上爬后坐：_recoil 每发累加、纯垂直上飘（压枪训练核心，手枪/步枪/冲锋枪等）。
        /// - true = 围绕准星的随机后坐分布：每发垂直取 ±RecoilPitchDeg、水平取 ±RecoilYawDeg 的独立随机值，
        ///   不累积上爬，弹着形成"周围分布"的云团而非向上的竖线。纵向:横向由 RecoilPitchDeg:RecoilYawDeg 体现
        ///   （如机枪 1.5:1.0 ≈ 60%:40%）。机枪等"泼水/散布"型武器用此模式。
        /// </summary>
        public bool RandomRecoil = false;
        public float RecoilRecoverPerSec = 6f; // 后座每秒回复（度）
        public float MaxRecoilDeg = 12f;    // 后座累积上限（度）

        public float Stability = 0.7f;     // 稳定性 0~1（越大越不抖）
        public float SwayAmplitudeDeg = 0.6f; // 抖动幅度（度），由 Stability 推导
        public float SwayFrequency = 1.5f; // 抖动频率（Hz）

        public float SpreadDeg = 0.4f;     // 基础弹道扩散（度，锥半角）
        /// <summary>
        /// 霰弹枪专用：单发内"弹丸锥形散布"的垂直半角（度）。0 = 不启用（非霰弹武器恒为 0）。
        /// 与连发枪的抖动逻辑解耦——不受 JitterSpreadScale（0.6 全局缩小）和三环分布影响，
        /// 是"一颗子弹里碎片弹丸散开多大"的唯一旋钮。横向半角 = 本值 × PelletHorizRatio。
        /// </summary>
        public float PelletSpreadDeg = 0f;
        public float EffectiveRange = 100f;// 有效射程（米）

        public int MagSize = 12;           // 弹匣容量
        public float ReloadSec = 1.5f;      // 换弹时间（秒；设置里 ReloadSecOverride>0 时以设置为准）
        public int BurstCount = 3;         // 点射（FiringMode.Burst）每次扣扳机的连发数

        // ===== 近战（匕首）=====
        public bool IsMelee;               // true=近战武器（不消耗弹药、走近战判定）
        public float MeleeRange = 2.5f;    // 近战有效距离（米）
        public float MeleeCooldownSec = 0.6f; // 近战攻击间隔（秒，每次挥砍后进入冷却）
        // 突进：挥砍瞬间朝视线方向快速逼近目标（被墙/靶挡则自然停下），让"近战"真正能贴上去打
        public float MeleeLungeDistance = 2.0f; // 突进距离（米）
        public float MeleeLungeSec = 0.12f;     // 突进耗时（秒，越短越"窜"）
        // 三连击：衔接窗口内连点累加段数，末段为重击（更高伤害倍率）
        public int MeleeComboCount = 3;          // 连击段数（达到即重击）
        public float MeleeComboWindowSec = 0.5f; // 连击衔接窗口（秒，超时重置为第 1 段）
        public float MeleeComboHeavyMultiplier = 1.6f; // 重击（末段）伤害倍率

        // 部位伤害倍率（最终伤害 = BaseDamage × 倍率）
        public float HeadMultiplier = 2.5f;
        public float TorsoMultiplier = 1.0f;
        public float LimbMultiplier = 0.6f;

        // 部位伤害绝对覆盖（默认 0 = 不覆盖，走上面的 BaseDamage × 倍率体系）。
        // 一旦 >0 即以该绝对值为该部位单发伤害，用于需要精确设定某部位伤害的场景
        // （如狙击枪的腹/臂/腿固定值），与倍率体系互斥。
        public float AbdomenDamageOverride = 0f;
        public float ArmDamageOverride = 0f;
        public float LegDamageOverride = 0f;

        // ===== T8 内容包参数模板新增（2026-10-16；默认值 = 旧行为恒等，JSON 模板映射见 Data/Content/WeaponDefinition.cs）=====
        public float MovementInaccuracy = 1f;     // 参考文档 movement_inaccuracy：移动散布倍率（>1 移动更散；占位，接线随移动射击专项落地）
        public float AdsScale = 1f;               // 参考文档 ads_scale：开镜收束系数，乘进 magK（1 = 与旧行为一致；已接线 WeaponService）
        public float DamageFalloffStartM = 0f;    // 参考文档 damage_falloff：衰减起始距离（0 = 无衰减；占位）
        public float DamageFalloffMinRatio = 1f;  // 伤害衰减下限比例（占位）
        public bool AllowMovingShoot = true;      // 参考文档 allow_moving_shoot：是否允许移动射击（占位，默认不限制）
        public float ArmorPenetration = 0f;       // 参考文档 armor_penetration：穿甲 0~1（暂无护甲体系，占位）

        /// <summary>
        /// 由稳定性推导抖动幅度：越稳抖动越小。
        /// </summary>
        public static float DeriveSway(float stability)
        {
            var s = UnityEngine.Mathf.Clamp01(stability);
            // stability=1 -> 0.15°，stability=0 -> 2.5°
            return UnityEngine.Mathf.Lerp(2.5f, 0.15f, s);
        }
    }
}
