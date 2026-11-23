using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// WeaponService 的「装配与配置下发（Init）」部分（T7 从 god 文件拆出的 partial，行为不变）：
    ///  · 构造：依赖注入 + 开局默认武器（pistol）与满弹匣；
    ///  · 设置项下发：弹药策略 / 自动换弹 / 匕首突进 / 后坐强度 / 抖动倍率 / 霰弹配置 / 倍镜倍率；
    ///  · 依赖后置注入：controller / shooter（构造期可能尚未就绪，由 Boot 后补）；
    ///  · 装备武器 Equip：按武器各自记忆备弹与弹匣余量，重置后坐/换弹/连发/近战连击等本枪状态。
    ///
    /// 状态字段（_weapon / _ammo / _reserves / _mags / 各下发值 …）**仍集中声明在 WeaponService.cs**——
    /// 它们被弹道、开火、近战、换弹多条链路共用，跟着方法分散声明反而降低可读性。
    /// 本文件只搬"装配与下发"这条内聚链，公共 API 与调用顺序均不变。
    /// </summary>
    public partial class WeaponService
    {
        public WeaponService(IShootingService inner, IAudioService audio, IFPSController controller = null)
        {
            _inner = inner;
            _audio = audio;
            _controller = controller;
            _weapon = WeaponCatalog.Get("pistol");
            _ammo = MagCapacityValue();
        }

        public void SetAmmoPolicy(float reloadOverrideSec, int reserveLongGun, int reserveSidearm)
        {
            _reloadOverrideSec = reloadOverrideSec;
            _reserveLongGun = Mathf.Max(0, reserveLongGun);
            _reserveSidearm = Mathf.Max(0, reserveSidearm);
            GameDebugger.Event("Weapon", $"弹药策略下发: reloadOverride={_reloadOverrideSec:F2}s（<=0 用武器自带） 备弹 长枪={_reserveLongGun} 短枪={_reserveSidearm}");
        }

        /// <summary>自动换弹开关（设置 AutoReload 下发）：false 时弹匣打空不再自动换弹，需手动按换弹键。</summary>
        public void SetAutoReload(bool enabled) => _autoReload = enabled;

        /// <summary>匕首"突进冲刺"开关：false 时挥砍为原地劈砍，不产生位移（由设置 MeleeDashEnabled 下发）</summary>
        public void SetMeleeDash(bool enabled) => _meleeDashEnabled = enabled;

        /// <summary>后坐强度系数（由设置 RecoilStrength 下发）：缩放每发抬枪增量与水平随机后座。
        /// 0=完全压住（无上飘/无横向后坐），1=武器默认手感，2=双倍后坐。随机散布不在此列。</summary>
        public void SetRecoilScale(float scale) => _recoilScale = Mathf.Max(0f, scale);

        /// <summary>抖动倍率（设置 RecoilJitterScale 下发）：只缩放呼吸手抖与随机弹道散布（ComputeDirection 内生效）</summary>
        public void SetJitterScale(float scale) => _jitterScale = Mathf.Max(0f, scale);

        /// <summary>霰弹枪弹匣容量与单发弹丸（碎片）数（由设置 ShotgunMagSize/ShotgunPellets 经 Boot 下发）。</summary>
        public void SetShotgunConfig(int magSize, int pellets)
        {
            _shotgunMagSize = Mathf.Max(0, magSize);
            _shotgunPellets = Mathf.Max(0, pellets);
            GameDebugger.Event("Weapon", $"霰弹配置下发: magSize={_shotgunMagSize}（0=武器自带） pellets={_shotgunPellets}（0=默认8）");
        }

        /// <summary>弹匣满匣容量：霰弹枪若设置覆盖则用之，否则武器自带。供 HUD 与换弹逻辑统一引用。</summary>
        private int MagCapacityValue()
            => (_weapon != null && _weapon.Category == WeaponCategory.Shotgun && _shotgunMagSize > 0)
                ? _shotgunMagSize : (_weapon != null ? _weapon.MagSize : 0);
        /// <summary>当前弹匣满匣容量（对外暴露，供 HUD 显示）。</summary>
        public int MagCapacity => MagCapacityValue();

        /// <summary>下发当前倍镜倍率：弹道抖动/散布角将在 ComputeDirection 中按此倍率反向缩放，
        /// 使倍镜下屏幕上的弹着三角保持常数（三角不变，误差不随倍率放大）。</summary>
        public void SetMagnification(float mag) => _magnification = Mathf.Max(1f, mag);

        public void RefillReserves()
        {
            _reserves.Clear();
            _mags.Clear();   // 弹匣一并重置，下次装备恢复满匣
            GameDebugger.Event("Weapon", $"备弹已补满: 长枪={_reserveLongGun} 短枪={_reserveSidearm}");
        }

        /// <summary>本武器开局备弹量：近战 0，手枪用短枪值，其余用长枪值</summary>
        private int DefaultReserveFor(WeaponDef w)
        {
            if (w == null || w.IsMelee) return 0;
            return w.Category == WeaponCategory.Pistol ? _reserveSidearm : _reserveLongGun;
        }

        public void SetController(IFPSController controller) => _controller = controller;
        public void SetShooter(GameObject shooter) => _shooter = shooter;

        public void Equip(WeaponDef weapon)
        {
            if (weapon == null)
            {
                GameDebugger.Error("Weapon", "Equip(null) 被忽略");
                return;
            }
            GameDebugger.Event("Weapon", $"Equip: {weapon.WeaponId} '{weapon.DisplayName}' mode={weapon.Mode} rpm={weapon.FireRateRpm} mag={weapon.MagSize} spread={weapon.SpreadDeg}° recoilPitch={weapon.RecoilPitchDeg}° category={weapon.Category}");
            _weapon = weapon;
            // Z1（2026-10-21）：把武器的 effectiveRange 下发给射线层，取代恒定的 500m。
            // 匕首 2.5m / 霰弹 25m 从此打不到数百米外的目标（此前该字段解析了却无人读取）。
            _inner?.SetEffectiveRange(weapon.EffectiveRange);
            // Z1：移动射击两条旋钮随装备下发（默认恒等：MovementInaccuracy=1 不放大 / AllowMovingShoot=true 不限制）。
            // 此前这两个字段解析进 WeaponDef 后无人读取（零消费）。
            _movementInaccuracy = weapon.MovementInaccuracy;
            _allowMovingShoot = weapon.AllowMovingShoot;
            // 备弹按武器首次装备时初始化（之后切枪保留各自的余量）
            if (!_reserves.ContainsKey(weapon.WeaponId))
                _reserves[weapon.WeaponId] = DefaultReserveFor(weapon);
            // 弹匣按武器各自记忆：首次装备满匣，之后切枪恢复该枪上次剩余（不自动补满）
            if (!_mags.ContainsKey(weapon.WeaponId))
                _mags[weapon.WeaponId] = MagCapacityValue();
            _ammo = _mags[weapon.WeaponId];
            _recoil = 0f;
            _reloadTimer = 0f;
            _reloadDuration = 0f;
            _fireCooldown = -1000f; // 重新装备即可立即开火
            _burstRemaining = 0;
            _burstActive = false;
            // 切枪清空近战攻击冷却与连击（与开火冷却同理：换枪即可立即挥砍）
            _meleeCooldown = 0f;
            _meleeComboStep = 0;
            _meleeComboTimer = 0f;
            _bloom = 0f;          // 换枪重置连发热度：新枪从点射基线重新开始
            _bloomPeak = 0f;
            _timeSinceShot = 0f;
            GameDebugger.Event("Weapon", $"Equip 备弹: {weapon.WeaponId} 弹匣={_ammo} 备弹={ReserveAmmo}");
            // 武器视图模型 + 皮肤：近战武器隐藏（匕首无枪模）；非近战按当前激活皮肤应用
            EnsureViewmodel();
            bool vmVisible = !weapon.IsMelee;
            _viewmodel?.SetVisible(vmVisible);
            if (vmVisible)
            {
                _viewmodel?.ApplySkin(_activeWeaponSkin);
                _viewmodel?.SetShape(weapon.Category);   // 按枪型决定占位枪模长短（手枪短/长枪长）
            }
        }
    }
}
