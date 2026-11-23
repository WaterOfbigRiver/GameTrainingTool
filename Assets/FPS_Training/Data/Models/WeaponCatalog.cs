using System.Collections.Generic;
using FPS_Training.Data.Content;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 武器预设库（数据驱动，可按需扩展更多枪型）。
    /// 每种枪的速度/攻击力/后座力/抖动稳定性差异明显，覆盖用户要求的：
    /// 手枪、机枪、狙击枪，并补充冲锋枪/步枪/霰弹枪以丰富训练场景。
    ///
    /// T8（2026-10-16）：内置表降级为「回落基线」。首次访问时惰性装载内容包
    /// （StreamingAssets/Content/base 基线包 + persistentDataPath/Mods 玩家包），
    /// 同 ID 由内容包定义覆盖内置表（覆盖链见 [Content] 日志），仅内容包提供的新武器追加在尾部；
    /// 内容包全部不可用（缺失/损坏/WebGL 读不到）时整表回落内置默认，行为与旧版一致。
    /// 消费层 API（All/Get/LongGuns/Sidearms）保持不变，仍按内容 ID 查询。
    /// </summary>
    public static class WeaponCatalog
    {
        private static readonly List<WeaponDef> _builtin = new List<WeaponDef>
        {
            // 手枪：中速、中伤、后座小、很稳，适合精确点射
            new WeaponDef
            {
                WeaponId = "pistol",
                DisplayName = "手枪",
                Category = WeaponCategory.Pistol,
                Mode = FiringMode.Semi,
                FireRateRpm = 360,
                BaseDamage = 34f,
                RecoilPitchDeg = 1.2f,
                RecoilYawDeg = 0.4f,
                RecoilRecoverPerSec = 7f,
                MaxRecoilDeg = 6f,
                Stability = 0.85f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.85f),
                SpreadDeg = 0.35f,
                EffectiveRange = 60f,
                MagSize = 7,
                ReloadSec = 1.2f,
                HeadMultiplier = 2.6f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.6f
            },
            // 冲锋枪：高速、低伤、近距离泼水
            // 2026-10-12 调参（用户反馈"抖动太离谱"）：旧 Stability=0.6 / Spread=0.8 / Pitch=1.4 / Yaw=0.7 /
            //   Max=8° 配 900RPM 连发，1s 内准星外扩 ~6°，实际泼水时命中几乎全飘到靶外。
            // 调到 Stability=0.75 / Spread=0.55 / Pitch=0.9 / Yaw=0.45 / Max=5° / 恢复 7.5，
            // 控枪手感更接近真实近距离 SMG（仍有明显后座但不至于"打着假人不掉血"）。
            new WeaponDef
            {
                WeaponId = "smg",
                DisplayName = "冲锋枪",
                Category = WeaponCategory.Smg,
                Mode = FiringMode.Auto,
                FireRateRpm = 900,
                BaseDamage = 22f,
                RecoilPitchDeg = 4.0f,    // 随机后坐：纵向 ±4.0°（占 ~60%，幅度最小、对应低后坐）
                RecoilYawDeg = 2.6f,      // 随机后坐：横向 ±2.6°（占 ~40%）
                RandomRecoil = true,      // 与机枪/步枪同算法：围绕准星的随机抖动分布
                RecoilRecoverPerSec = 7.5f,
                MaxRecoilDeg = 5f,
                Stability = 0.75f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.75f),
                SpreadDeg = 0.55f,
                EffectiveRange = 45f,
                MagSize = 30,
                ReloadSec = 1.8f,
                HeadMultiplier = 2.2f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.55f
            },
            // 突击步枪：中高速、中伤、后座中等偏大、较稳，全能
            new WeaponDef
            {
                WeaponId = "rifle",
                DisplayName = "突击步枪",
                Category = WeaponCategory.AssaultRifle,
                // 三连发：练"扣一次出三发 + 松手中断"的节奏控制
                Mode = FiringMode.Burst,
                BurstCount = 3,
                FireRateRpm = 700,
                BaseDamage = 28f,
                RecoilPitchDeg = 7.0f,    // 随机后坐：纵向 ±7.0°（占 ~60%，中等后坐）
                RecoilYawDeg = 4.6f,      // 随机后坐：横向 ±4.6°（占 ~40%）
                RandomRecoil = true,      // 与机枪/冲锋枪同算法：围绕准星的随机抖动分布
                RecoilRecoverPerSec = 5.5f,
                MaxRecoilDeg = 13f,
                Stability = 0.7f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.7f),
                SpreadDeg = 0.5f,
                EffectiveRange = 120f,
                MagSize = 30,
                ReloadSec = 2.0f,
                HeadMultiplier = 2.5f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.6f
            },
            // 机枪：极高速、中伤、后座大、抖动大，泼水/散布训练专用
            // 2026-10-12 调参（真机日志实锤）：旧值 Pitch=2.6/Recover=3.5/Max=22°，1000RPM 下
            // 0.6s（约 9 发）就顶格 22°，之后每发都朝头顶 ~22° 飞（259 发仅 6 中、321 发 MISS 上天），
            // 而本作后座不抬相机、准星仍在靶上——玩家感知为"打着假人不掉血"。
            // 本作无视角后座反馈，压枪只能靠下拉准星，上限必须远低于真实 FPS：压到 9°。
            // 2026-10-13：连发枪（机枪/冲锋枪/突击步枪）统一改用"随机周围分布"后坐（RandomRecoil=true），
            // 每发垂直 ±RecoilPitchDeg、水平 ±RecoilYawDeg 独立随机、不累加上爬，弹着呈围绕准星的云团（纵向:横向≈60%:40%），
            // 解决"持续往上竖爬"的手感；各枪幅度按后坐力成比例（机枪最大、步枪次之、冲锋枪最小）。
            // MaxRecoilDeg 在随机模式下不再参与累加（保留无害）。
            new WeaponDef
            {
                WeaponId = "machinegun",
                DisplayName = "机枪",
                Category = WeaponCategory.MachineGun,
                Mode = FiringMode.Auto,
                FireRateRpm = 1000,
                BaseDamage = 26f,
                RecoilPitchDeg = 7.5f,   // 随机后坐：纵向 ±7.5°（占 ~60%，幅度最大；10° 偏大回调）
                RecoilYawDeg = 5.0f,     // 随机后坐：横向 ±5.0°（占 ~40%）
                RandomRecoil = true,     // 围绕准星的随机抖动分布，无确定性上爬
                RecoilRecoverPerSec = 5.5f,
                MaxRecoilDeg = 9f,
                Stability = 0.4f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.4f),
                SpreadDeg = 1.2f,
                EffectiveRange = 100f,
                MagSize = 75,
                ReloadSec = 3.2f,
                HeadMultiplier = 2.0f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.55f
            },
            // 狙击枪：极慢速、极高伤、单发爆头即杀、后座大但极稳、抖动极小
            new WeaponDef
            {
                WeaponId = "sniper",
                DisplayName = "狙击枪",
                Category = WeaponCategory.Sniper,
                Mode = FiringMode.Semi,
                // 2026-10-14：原 45rpm→点击冷却 1.33s，快速点射被吞发。提至 150rpm（0.4s）让点射跟手
                FireRateRpm = 150,
                BaseDamage = 70f,        // 基础伤害由 100 降到 70（胸部两枪毙命）
                RecoilPitchDeg = 4.0f,
                RecoilYawDeg = 0.5f,
                RecoilRecoverPerSec = 9f,
                MaxRecoilDeg = 5f,
                Stability = 0.95f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.95f),
                SpreadDeg = 0.05f,
                EffectiveRange = 400f,
                MagSize = 5,
                ReloadSec = 2.8f,
                HeadMultiplier = 4.0f,   // 头部一枪毙命（70×4=280）
                TorsoMultiplier = 1.0f,  // 胸部两枪（70×1=70）
                LimbMultiplier = 0.5f,   // 仅作兜底（手臂/腿已用绝对覆盖值）
                AbdomenDamageOverride = 50f,  // 腹部单发 50（两枪毙命）
                ArmDamageOverride = 30f,      // 手臂单发 30
                LegDamageOverride = 40f       // 腿单发 40
            },
            // 霰弹枪：极慢速、单发多弹丸、近距离毁灭、散射大
            new WeaponDef
            {
                WeaponId = "shotgun",
                DisplayName = "霰弹枪",
                Category = WeaponCategory.Shotgun,
                Mode = FiringMode.Semi,
                // 2026-10-14：原 70rpm→点击冷却 0.857s，快速点射被吞发。提至 150rpm（0.4s）让点射跟手
                FireRateRpm = 150,
                BaseDamage = 12f,        // 单弹丸伤害，多弹丸叠加
                RecoilPitchDeg = 3.5f,
                RecoilYawDeg = 0.8f,
                RecoilRecoverPerSec = 8f,
                MaxRecoilDeg = 8f,
                Stability = 0.8f,
                SwayAmplitudeDeg = WeaponDef.DeriveSway(0.8f),
                // 2026-10-14：霰弹是"单发多弹丸"，散布与连发枪解耦。
                // 不再走通用 SpreadDeg（会被 JitterSpreadScale=0.6 打对折），改由专用弹丸锥角控制：
                // 垂直 ±6.0°、横向 ±4.5°（×PelletHorizRatio=0.75），弹丸云团约 12°×9°，明显大于原先的 4.8°×4.2°。
                SpreadDeg = 0f,          // 通用扩散让位给弹丸锥角（避免两套散布叠加导致难调）
                PelletSpreadDeg = 6.0f,  // 单发内弹丸锥形散布：垂直半角 ±6.0°
                EffectiveRange = 25f,
                MagSize = 10,   // 霰弹枪弹匣默认 10（可在设置中修改）
                ReloadSec = 2.5f,
                HeadMultiplier = 2.0f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.7f
            },
            // 匕首：近战，不消耗弹药，弹匣打空时的最后手段（P3）
            new WeaponDef
            {
                WeaponId = "knife",
                DisplayName = "匕首",
                Category = WeaponCategory.Knife,
                Mode = FiringMode.Semi,
                FireRateRpm = 100,
                BaseDamage = 55f,
                RecoilPitchDeg = 0f,
                RecoilYawDeg = 0f,
                RecoilRecoverPerSec = 20f,
                MaxRecoilDeg = 0f,
                Stability = 1f,
                SwayAmplitudeDeg = 0f,
                SpreadDeg = 0f,
                EffectiveRange = 2.5f,
                MagSize = 0,               // 近战无弹匣
                ReloadSec = 0f,
                HeadMultiplier = 2.0f,
                TorsoMultiplier = 1.0f,
                LimbMultiplier = 0.8f,
                IsMelee = true,
                MeleeRange = 2.5f,
                // 2026-10-12：玩家原话"匕首攻击取消冷却"——把 MeleeCooldownSec 设为 0，
                // 配合 WeaponService line 369 把 0.05s floor 改成 0f，让右键无任何间隔限制，
                // 跟得上鼠标快速点击节奏。IsMeleePressed 用 GetMouseButtonDown 边沿触发，
                // 一次物理点击只产生一帧 true，安全不会"按住右键连发"。
                MeleeCooldownSec = 0f,
                MeleeLungeDistance = 1.0f,
                MeleeLungeSec = 0.12f,
                MeleeComboCount = 3,
                MeleeComboWindowSec = 0.6f,
                MeleeComboHeavyMultiplier = 1.6f
            }
        };

        private static List<WeaponDef> _all;   // 惰性合并视图：内置回落基线 + 内容包覆盖

        /// <summary>惰性装载：内容包可用则按其覆盖内置表，否则整表回落内置默认。</summary>
        private static void EnsureLoaded()
        {
            if (_all != null) return;
            var merged = new List<WeaponDef>(_builtin);
            try
            {
                // 异步平台（WebGL/Android）：优先用启动预载结果（见 ExternalConfigPreloader），避免同步读 StreamingAssets；
                // 桌面/编辑器仍走同步 ContentStore.LoadDefault（行为不变）。
                List<string> errors = null;
                ContentRegistry registry = StreamingAssetsReader.IsAsyncPlatform
                    ? ExternalConfigCache.Content
                    : ContentStore.LoadDefault(out errors);

                if (registry != null && registry.Count > 0)
                {
                    int overridden = 0;
                    for (int i = 0; i < merged.Count; i++)
                        if (registry.TryGetWeapon(merged[i].WeaponId, out var def))
                        { merged[i] = def; overridden++; }
                    int added = 0;
                    foreach (var w in registry.Weapons)
                        if (merged.FindIndex(x => x.WeaponId == w.WeaponId) < 0) { merged.Add(w); added++; }
                    Debug.Log($"[WeaponCatalog] 武器目录已由内容包驱动: 覆盖内置 {overridden} 条 新增 {added} 条（base 包 + Mods）");
                }
                else if (!StreamingAssetsReader.IsAsyncPlatform && errors != null && errors.Count > 0)
                {
                    // 内容包不可用（缺失/损坏/版本不符）：整表回落内置默认（与旧版行为一致）
                    Debug.Log($"[WeaponCatalog] 内容包不可用，回落内置武器目录: {string.Join("；", errors)}");
                }
            }
            catch (System.Exception ex)
            {
                Debug.Log($"[WeaponCatalog] 内容包装载异常，回落内置武器目录: {ex.Message}");
            }
            _all = merged;
        }

        public static IReadOnlyList<WeaponDef> All { get { EnsureLoaded(); return _all; } }

        public static WeaponDef Get(string weaponId)
        {
            EnsureLoaded();
            foreach (var w in _all)
                if (w.WeaponId == weaponId) return w;
            return _all[0];
        }

        /// <summary>长枪（可放进背包的两个长枪槽）：步枪/冲锋枪/机枪/狙击/霰弹</summary>
        public static bool IsLongGun(WeaponDef w)
            => w != null && w.Category != WeaponCategory.Pistol && !w.IsMelee;

        /// <summary>全部长枪（配装界面"长枪槽"的可选池）</summary>
        public static System.Collections.Generic.List<WeaponDef> LongGuns()
        {
            EnsureLoaded();
            var list = new System.Collections.Generic.List<WeaponDef>();
            foreach (var w in _all) if (IsLongGun(w)) list.Add(w);
            return list;
        }

        /// <summary>全部手枪（配装界面"手枪槽"的可选池）</summary>
        public static System.Collections.Generic.List<WeaponDef> Sidearms()
        {
            EnsureLoaded();
            var list = new System.Collections.Generic.List<WeaponDef>();
            foreach (var w in _all) if (w.Category == WeaponCategory.Pistol) list.Add(w);
            return list;
        }
    }
}
