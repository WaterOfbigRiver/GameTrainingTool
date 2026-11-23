using System;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 武器内容定义（T8 枪械参数外置的 JSON DTO，2026-10-16）。
    ///
    /// 对应参考文档参数模板的分组映射（snake_case 模板名 → 本工程 camelCase JSON 键）：
    ///  · movement_inaccuracy   → ballistics.movementInaccuracy（移动散布倍率；T8 骨架期占位，默认 1 = 与旧行为一致，运行时接线随移动射击专项落地）
    ///  · recoil_pattern        → ballistics.recoilPattern（"climb" 确定性上爬 / "random" 随机云团，映射 WeaponDef.RandomRecoil）
    ///  · ads_scale             → ballistics.adsScale（开镜收束系数，乘进 magK；默认 1 = 与旧行为一致，已接线）
    ///  · damage_falloff        → ballistics.damageFalloffStartM / damageFalloffMinRatio（占位，默认 0/1 = 无衰减）
    ///  · headshot_multiplier   → ballistics.headshotMultiplier（→ WeaponDef.HeadMultiplier）
    ///  · allow_moving_shoot    → ballistics.allowMovingShoot（占位，默认 true = 不限制）
    ///  · armor_penetration     → ballistics.armorPenetration（占位，暂无护甲体系）
    ///
    /// 弹道（ballistics / melee）与外观（appearance）分组：换枪模（appearance）不得改弹道——
    /// 皮肤模块只消费 appearance 白名单字段，禁止触碰 ballistics。
    /// </summary>
    [Serializable]
    public class WeaponDefinition
    {
        [Serializable]
        public class BallisticsDto
        {
            public float fireRateRpm = 600f;
            public float baseDamage = 25f;
            public string recoilPattern = "climb";   // climb=确定性上爬；random=围绕准星随机云团
            public float recoilPitchDeg = 1.0f;
            public float recoilYawDeg = 0.3f;
            public float recoilRecoverPerSec = 6f;
            public float maxRecoilDeg = 12f;
            public float stability = 0.7f;
            public float swayAmplitudeDeg = -1f;     // -1 = 缺省，由 DeriveSway(stability) 推导；显式给值（含 0）则原样生效（匕首 0 抖动）
            public float swayFrequency = 1.5f;
            public float spreadDeg = 0.4f;
            public float pelletSpreadDeg = 0f;       // 霰弹弹丸锥角（垂直半角）；0=非霰弹
            public float effectiveRange = 100f;
            public int magSize = 12;
            public float reloadSec = 1.5f;

            // 部位伤害（模板：headshot_multiplier）
            public float headshotMultiplier = 1.5f;
            public float torsoMultiplier = 1.0f;
            public float limbMultiplier = 0.6f;
            public float abdomenDamageOverride = 0f; // >0 覆盖倍率体系（狙击枪腹/臂/腿固定伤害）
            public float armDamageOverride = 0f;
            public float legDamageOverride = 0f;

            // 参考文档参数模板新增旋钮（见类注释；默认值 = 旧行为恒等）
            public float movementInaccuracy = 1f;
            public float adsScale = 1f;
            public float damageFalloffStartM = 0f;
            public float damageFalloffMinRatio = 1f;
            public bool allowMovingShoot = true;
            public float armorPenetration = 0f;
        }

        [Serializable]
        public class MeleeDto
        {
            public bool enabled = false;             // 近战武器（匕首）
            public float range = 2.5f;
            public float cooldownSec = 0.6f;
            public float lungeDistance = 2.0f;
            public float lungeSec = 0.12f;
            public int comboCount = 3;
            public float comboWindowSec = 0.5f;
            public float comboHeavyMultiplier = 1.6f;
        }

        [Serializable]
        public class AppearanceDto
        {
            public string displayName;               // HUD 显示名（外观组，不改弹道）
            public string skinId = "default";        // 皮肤模块（T8 之后）只允许消费的视觉字段
        }

        public string id;
        public string category;                      // WeaponCategory 枚举名
        public string mode = "Semi";                 // FiringMode 枚举名
        public int burstCount = 3;                   // 点射连发数（仅 mode=Burst）

        public BallisticsDto ballistics;
        public MeleeDto melee;
        public AppearanceDto appearance;

        /// <summary>
        /// 转运行时武器配方（纯函数）。枚举非法由解析器先行拒绝；此处只做映射与兜底
        /// （sway 未显式给值（-1）时按 stability 推导，与内置调参口径一致；显式 0 生效为 0）。
        /// </summary>
        public WeaponDef ToWeaponDef()
        {
            var b = ballistics ?? new BallisticsDto();
            var m = melee ?? new MeleeDto();
            var sway = b.swayAmplitudeDeg >= 0f ? b.swayAmplitudeDeg
                : b.stability > 0f ? WeaponDef.DeriveSway(b.stability) : 0f;
            return new WeaponDef
            {
                WeaponId = id,
                DisplayName = appearance != null && !string.IsNullOrEmpty(appearance.displayName)
                    ? appearance.displayName : id,
                Category = Enum.TryParse(category, true, out WeaponCategory cat) ? cat : default,
                Mode = Enum.TryParse(mode, true, out FiringMode md) ? md : FiringMode.Semi,
                FireRateRpm = b.fireRateRpm,
                BaseDamage = b.baseDamage,
                RecoilPitchDeg = b.recoilPitchDeg,
                RecoilYawDeg = b.recoilYawDeg,
                RandomRecoil = string.Equals(b.recoilPattern, "random", StringComparison.OrdinalIgnoreCase),
                RecoilRecoverPerSec = b.recoilRecoverPerSec,
                MaxRecoilDeg = b.maxRecoilDeg,
                Stability = b.stability,
                SwayAmplitudeDeg = sway,
                SwayFrequency = b.swayFrequency,
                SpreadDeg = b.spreadDeg,
                PelletSpreadDeg = b.pelletSpreadDeg,
                EffectiveRange = b.effectiveRange,
                MagSize = b.magSize,
                ReloadSec = b.reloadSec,
                BurstCount = burstCount,
                HeadMultiplier = b.headshotMultiplier,
                TorsoMultiplier = b.torsoMultiplier,
                LimbMultiplier = b.limbMultiplier,
                AbdomenDamageOverride = b.abdomenDamageOverride,
                ArmDamageOverride = b.armDamageOverride,
                LegDamageOverride = b.legDamageOverride,
                MovementInaccuracy = b.movementInaccuracy,
                AdsScale = b.adsScale,
                DamageFalloffStartM = b.damageFalloffStartM,
                DamageFalloffMinRatio = b.damageFalloffMinRatio,
                AllowMovingShoot = b.allowMovingShoot,
                ArmorPenetration = b.armorPenetration,
                IsMelee = m.enabled,
                MeleeRange = m.range,
                MeleeCooldownSec = m.cooldownSec,
                MeleeLungeDistance = m.lungeDistance,
                MeleeLungeSec = m.lungeSec,
                MeleeComboCount = m.comboCount,
                MeleeComboWindowSec = m.comboWindowSec,
                MeleeComboHeavyMultiplier = m.comboHeavyMultiplier,
            };
        }
    }
}
