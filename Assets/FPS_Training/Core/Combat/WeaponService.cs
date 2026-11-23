using System;
using System.Collections.Generic;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 武器服务实现：把"枪械特性"投影到每发子弹的方向与开火节奏上。
    ///
    /// 设计：本服务不抢摄像机旋转，而是把后座/抖动/扩散叠加到"子弹方向"上——
    /// 玩家仍用鼠标自由瞄准，但连续开火时子弹会随后座上飘、随稳定性抖动、随扩散散开，
    /// 这正是 FPS 压枪/控枪训练要练的手感。同时负责弹匣/换弹/射速/开火模式。
    ///
    /// 注意：本服务处于 Core 层，不引用任何 Training 类型。命中部位与最终伤害由
    /// Training 层（TrainingSession）结合当前武器配方计算后回填到靶体。
    ///
    /// T7 已把三组内聚块拆成 partial（公共 API 与行为均不变）：
    ///  - <c>WeaponService.Init.cs</c>：装配与配置下发（构造 / 设置项下发六项 / 依赖后置注入 / Equip）
    ///  - <c>WeaponService.Melee.cs</c>：近战（突进劈砍 / 连击三段 / SphereCast 命中）
    ///  - <c>WeaponService.Ballistics.cs</c>：弹道（姿态影响 / 连发热度 / 三环与锥形采样 /
    ///    ComputeDirection / ApplyRecoil / 准星口径 EffectiveSpreadDeg）
    /// 状态字段一律集中声明在本文件——被弹道 / 开火 / 近战 / 换弹多条链路共用，
    /// 跟着方法分散声明反而降低可读性；本文件保留开火主入口、换弹、Tick 与全部状态字段。
    /// </summary>
    public partial class WeaponService : IWeaponService
    {
        private readonly IShootingService _inner;   // 底层射线（Cast，不触发事件）
        private readonly IAudioService _audio;
        private IFPSController _controller;
        private GameObject _shooter;
        // 武器视图模型（第一人称枪模 + 皮肤）；仅在非近战武器时可见
        private WeaponViewmodel _viewmodel;
        private SkinDef _activeWeaponSkin;   // 当前激活武器皮肤（null=default 占位）

        private WeaponDef _weapon;
        private float _recoil;        // 累积后座抬枪角（度）
        private float _recoilScale = 1f;   // 后坐强度系数（设置项控制：0=无后坐，1=武器默认，2=双倍）
        private float _jitterScale = 1f;   // 抖动倍率（设置项控制：0=无抖动，1=武器默认，3=三倍）；只缩放呼吸手抖与随机散布
        private float _bloom;              // 连发热度 0..1：点射小（0）、持续连发爬升（1）；实际抖动 = 设置值 × Lerp(0.4, 1, 热度)
        private float _timeSinceShot;      // 距上一发的秒数：超过宽限才判定"停火"并让热度回落（连发间隙不冷却）
        private float _bloomPeak;          // 本轮热度周期峰值（回落到底的事件日志用，纯诊断）
        private float _swayPhase;     // 抖动相位
        private float _magnification = 1f;   // 当前倍镜倍率（腰射/1x=1）；弹道抖动/散布角按其反向缩放
        // 射速冷却（基于 Time.time）：存"下一发允许开火的时刻"。初始化为远过去，
        // 保证刚装备/开局即可立即开火（否则首帧 Time.time≈0 时会被 0<interval 误判为冷却中）。
        private float _fireCooldown = -1000f;
        private int _ammo;
        private float _reloadTimer;
        private float _reloadDuration;   // 本次换弹总时长（供进度条）
        private bool _firing;
        private bool _prevFiring;
        private bool _meleeDashEnabled = true;   // 匕首突进冲刺开关（由设置 MeleeDashEnabled 下发）
        // D5（2026-10-21）：FireRateRpm 非法的武器 id 去重表——按 id 只报错一次，避免每帧刷屏
        private readonly HashSet<string> _rpmWarned = new HashSet<string>();

        // ===== Z1（2026-10-21）：移动射击专项的两条「武器旋钮」=====
        // 此前 weapons.json / 内容包解析进 WeaponDef 后无人读取（零消费）。默认值 = 旧行为恒等：
        //  · MovementInaccuracy = 1 → 移动不放大散布；
        //  · AllowMovingShoot   = true → 移动中可开火。
        // 仅当武器显式配置非恒等值时才改变手感（如"狙击枪禁止移动射击""冲锋枪移动更散"）。
        private float _movementInaccuracy = 1f;   // 移动射击散布倍率（>1 移动时放大当前散布）
        private bool _allowMovingShoot = true;    // 是否允许移动中开火（false = 移动中拒射，需站定）
        // 判定"玩家正在移动"的水平速度阈值（m/s）；低于此视为站定（含滑铲收尾的瞬态衰减）。
        private const float MoveSpeedEps = 0.5f;

        // ===== 备弹与换弹策略（由 Boot 下发，见 SetAmmoPolicy）=====
        // 霰弹枪专属配置（2026-10-14，由 Boot 经 SetShotgunConfig 下发）：弹匣容量与单发弹丸（碎片）数。
        // 0 = 用武器自带（MagSize / 硬编码 8）；>0 覆盖。
        private int _shotgunMagSize = 0;
        private int _shotgunPellets = 0;
        private float _reloadOverrideSec = 1f;   // >0 覆盖武器自带换弹时长（默认与 GameSettings.ReloadSecOverride 一致）
        private bool _autoReload = true;         // 弹匣打空是否自动换弹（由设置 AutoReload 下发；手动 Reload() 不受限）
        private int _reserveLongGun = 250;
        private int _reserveSidearm = 50;
        // 每把武器各自的备弹（切枪不互相影响）
        private readonly System.Collections.Generic.Dictionary<string, int> _reserves =
            new System.Collections.Generic.Dictionary<string, int>();
        // 每把武器各自的弹匣余量（切枪记忆，不自动补满）
        private readonly System.Collections.Generic.Dictionary<string, int> _mags =
            new System.Collections.Generic.Dictionary<string, int>();

        // ===== 点射（Burst）状态 =====
        private int _burstRemaining;
        private bool _burstActive;

        // ===== 近战冷却 / 连击 =====
        private float _meleeCooldown;
        private int _meleeComboStep;     // 当前连击段（1..MeleeComboCount）
        private float _meleeComboTimer;  // 连击衔接窗口剩余（秒）

        public event Action<HitResult> OnHit;
        public event Action OnMiss;
        public event Action<Vector3, Vector3> OnShotFired;

        /// <summary>2026-10-12 新增：子弹命中点事件（落点 + 法线 + 是否命中靶体）。
        /// 供 <see cref="ImpactDecalSystem"/> 在墙壁/障碍物/地面贴 5 秒斑点；
        /// 命中靶体时不贴（靶本身有倒下/变红等反馈），由订阅方按 <c>hitTarget</c> 自行决定。</summary>
        public event Action<Vector3, Vector3, bool, float> OnShotImpact;

        /// <summary>2026-10-12 新增：近战（匕首）挥砍命中任意物体事件
        /// （HitResult + 含 up 分量的挥砍世界方向 + 是否重击 + 刚命中的连击段数 1/2/3）。
        /// 供 <see cref="ImpactDecalSystem"/> 在墙壁/障碍物/地面/靶体上画视觉：
        ///   - 段 1（comboIndex=1, heavy=false）→ 细长三角形（"划"动作，0.5m×0.04m，从左下到右上）
        ///   - 段 2（comboIndex=2, heavy=false）→ 短粗三角形（"砍"动作，0.3m×0.10m，从右下到左上）
        ///   - 段 3（comboIndex=3, heavy=true）→ 扁黑点（"刺"动作，捅伤高伤）
        /// comboIndex 反映"刚命中的段"——订阅方按它选不同尺寸的划痕 mesh，让三套动作视觉上明显区分。
        /// 挥空（未碰到任何物体）不触发。slashWorld 含相机 up 分量——"从下往上挥"在垂直墙面上
        /// 是真的斜上画（而非投影到水平面变平挥）。
        /// 与 <see cref="OnHit"/>/<see cref="OnMiss"/> 并存：后者继续给训练评分/音效用，本事件只承担视觉。</summary>
        public event Action<HitResult, Vector3, bool, int> OnMeleeImpact;

        /// <summary>2026-10-12 新增（用户选 C 方案）：挥空反馈事件——近战挥空（准星范围内无物体）时触发，
        /// 参数 = (空中刀痕中心, 视线方向[伪法线], 含 up 分量的挥砍方向)。
        /// 供 <see cref="ImpactDecalSystem.ShowAirSlash"/> 在视线末端画一道淡色细线（0.2s 淡出），
        /// 让玩家挥空时每刀也有视觉反馈，消除"点了没反应"的手感问题。
        /// 与 <see cref="OnMeleeImpact"/>（命中才触发）互补：命中→实体痕，挥空→虚淡痕。</summary>
        public event Action<Vector3, Vector3, Vector3> OnMeleeSwingMiss;

        // 构造见 WeaponService.Init.cs（依赖注入 + 默认武器 pistol + 满弹匣）

        public WeaponDef CurrentWeapon => _weapon;
        public int AmmoInMag => _ammo;
        public int ReserveAmmo => _weapon != null && _reserves.TryGetValue(_weapon.WeaponId, out var r) ? r : 0;

        /// <summary>补充当前武器备弹（子弹盒使用调用）。近战武器无弹药则不生效；上限为按枪型策略值（长枪/手枪）。</summary>
        public void AddReserve(int amount)
        {
            if (_weapon == null || _weapon.IsMelee || amount <= 0) return;
            if (!_reserves.ContainsKey(_weapon.WeaponId)) _reserves[_weapon.WeaponId] = DefaultReserveFor(_weapon);
            _reserves[_weapon.WeaponId] = Mathf.Min(_reserves[_weapon.WeaponId] + amount, MaxReserve(_weapon));
            GameDebugger.Event("Weapon", $"补充备弹 +{amount} → 当前备弹 {_reserves[_weapon.WeaponId]}");
        }

        /// <summary>当前武器可持有的备弹上限（长枪=策略长枪值，手枪=策略手枪值，近战=0）。子弹盒补弹以此为顶。</summary>
        public int MaxReserve(WeaponDef weapon)
        {
            if (weapon == null || weapon.IsMelee) return 0;
            return weapon.Category == WeaponCategory.Pistol ? _reserveSidearm : _reserveLongGun;
        }

        public bool IsReloading => _reloadTimer > 0f;
        public float ReloadProgress01 => _reloadDuration > 0f ? Mathf.Clamp01(1f - _reloadTimer / _reloadDuration) : 0f;
        // 弹道参数与准星口径（STANCE_*/Ring*/PelletHorizRatio/Stance*Mul/EffectiveSpreadDeg）已拆到 WeaponService.Ballistics.cs

        /// <summary>连发热度 0~1（诊断：0=点射基线「设置值×0.4」，1=持续连发抖动达设置值）</summary>
        public float BloomHeat => _bloom;

        /// <summary>确定性后坐累积角度（度，诊断用）</summary>
        public float RecoilDeg => _recoil;

        /// <summary>近战攻击就绪度 0~1（非近战武器恒为 0）</summary>
        public float MeleeCooldown01
        {
            get
            {
                if (_weapon == null || !_weapon.IsMelee || _weapon.MeleeCooldownSec <= 0f) return 0f;
                return Mathf.Clamp01(1f - _meleeCooldown / _weapon.MeleeCooldownSec);
            }
        }

        /// <summary>当前近战连击段数（非近战武器恒为 0）</summary>
        public int MeleeComboIndex => _weapon != null && _weapon.IsMelee ? _meleeComboStep : 0;

        // 装配与配置下发（SetAmmoPolicy / SetAutoReload / SetMeleeDash / SetRecoilScale / SetJitterScale /
        // SetShotgunConfig / MagCapacity / SetMagnification / RefillReserves / SetController / SetShooter）
        // 已拆到 WeaponService.Init.cs

        // ===== 武器视图模型 + 皮肤（皮肤换装系统，2026-10-20）=====
        private void EnsureViewmodel()
        {
            if (_viewmodel != null) return;
            var cam = _controller?.CameraTransform;
            if (cam == null) return;   // 相机未就绪：延迟到下次 Equip / SetActiveWeaponSkin
            _viewmodel = cam.gameObject.AddComponent<WeaponViewmodel>();
            _viewmodel.Setup(cam);
        }

        /// <summary>设置当前激活武器皮肤并即时应用（见 IWeaponService.SetActiveWeaponSkin）。</summary>
        public void SetActiveWeaponSkin(SkinDef skin)
        {
            _activeWeaponSkin = (skin != null && skin.Category == SkinCategory.Weapon) ? skin : null;
            if (_weapon != null && !_weapon.IsMelee)
            {
                EnsureViewmodel();
                _viewmodel?.ApplySkin(_activeWeaponSkin);
            }
        }

        public HitResult Cast(Vector3 origin, Vector3 direction, GameObject ignore = null)
            => _inner.Cast(origin, direction, ignore);

        // Equip（装备武器 + 按枪记忆备弹/弹匣 + 重置本枪状态）已拆到 WeaponService.Init.cs

        public void Tick(float dt)
        {
            _recoil = Mathf.Max(0f, _recoil - _weapon.RecoilRecoverPerSec * dt);
            // 连发热度回落：距上一发超过宽限（点射/停手）才冷却；持续连发的发间间隙不足以触发
            _timeSinceShot += dt;
            if (_timeSinceShot > BloomCoolGraceSec && _bloom > 0f)
            {
                _bloom = Mathf.Max(0f, _bloom - dt / BloomRecoverSec);
                if (_bloom <= 0f)
                {
                    // 仅在"曾打满顶"的完整周期打事件（停火→0.7s 回落的验证锚点）；低峰值点射不刷日志
                    if (_bloomPeak >= 0.99f)
                        GameDebugger.Event("Weapon", $"连发热度已回落到底（峰值 {_bloomPeak:F2}）：抖动回到点射基线（设置值×{BloomBaseFraction:0.##}）");
                    _bloomPeak = 0f;
                }
            }
            _swayPhase += dt * _weapon.SwayFrequency * Mathf.PI * 2f;
            _meleeCooldown = Mathf.Max(0f, _meleeCooldown - dt);
            // 连击衔接窗口：超时则连击段数归零（下次挥砍从第 1 段重新开始）
            if (_meleeComboTimer > 0f)
            {
                _meleeComboTimer -= dt;
                if (_meleeComboTimer <= 0f) _meleeComboStep = 0;
            }
            if (_reloadTimer > 0f)
            {
                float before = _reloadTimer;
                _reloadTimer -= dt;
                if (_reloadTimer <= 0f)
                {
                    // 从备弹补入弹匣（备弹不足则补多少算多少）
                    int reserve = ReserveAmmo;
                    int need = MagCapacityValue() - _ammo;
                    int take = Mathf.Min(need, reserve);
                    _ammo += take;
                    _reserves[_weapon.WeaponId] = reserve - take;
                    _mags[_weapon.WeaponId] = _ammo;   // 同步该枪弹匣余量
                    _reloadDuration = 0f;
                    GameDebugger.Event("Weapon", $"换弹完成: 弹匣 {_ammo}/{MagCapacityValue()} 备弹 {reserve}->{_reserves[_weapon.WeaponId]}（reloadTimer {before:F3}-><=0，补入 {take} 发）");
                }
            }

            // 自动换弹：弹匣打空即开始换弹，无需玩家再次扣扳机。
            // 否则 Semi/Burst 武器击发最后一发后若松手，枪会一直空着、要再点一下才换弹，
            // 表现为「开了自动换弹却不是所有武器都自动换弹」（Auto 武器因持续扣扳机会触发 TryFire 分支才正常）。
            // 仅当：自动换弹开启、当前未处于换弹中、弹匣已空、非近战、武器已就绪。
            if (_autoReload && _reloadTimer <= 0f && _ammo <= 0 && _weapon != null && !_weapon.IsMelee
                && ReserveAmmo > 0)
                Reload();
        }

        public void SetFiring(bool firing)
        {
            if (firing != _firing)
                GameDebugger.Trace("Weapon", $"SetFiring: {_firing}->{firing}（扳机边沿）prevFiring={_prevFiring}", true);
            _prevFiring = _firing;
            _firing = firing;
        }

        public void Reload()
        {
            if (_weapon == null || _weapon.IsMelee) return;   // 近战无弹药
            if (_reloadTimer > 0f) return;
            if (_ammo >= MagCapacityValue()) return;
            int reserve = ReserveAmmo;
            if (reserve <= 0)
            {
                GameDebugger.Event("Weapon", $"无法换弹: 备弹为 0（弹匣 {_ammo}/{MagCapacityValue()}），请切换武器或用匕首");
                return;
            }
            float dur = _reloadOverrideSec > 0f ? _reloadOverrideSec : _weapon.ReloadSec;
            _reloadDuration = Mathf.Max(0.1f, dur);
            _reloadTimer = _reloadDuration;
            _audio?.PlayReload();
            GameDebugger.Event("Weapon", $"开始换弹: 弹匣 {_ammo}/{MagCapacityValue()} 备弹={reserve}，耗时 {_reloadDuration:F2}s（{( _reloadOverrideSec > 0f ? "设置覆盖" : "武器自带")}）");
        }

        /// <summary>取消换弹（换弹中开火或切枪时调用，不补弹）</summary>
        public void CancelReload()
        {
            if (_reloadTimer <= 0f) return;
            GameDebugger.Event("Weapon", $"换弹被打断: 剩余 {_reloadTimer:F2}s，弹匣仍为 {_ammo}/{MagCapacityValue()}");
            _reloadTimer = 0f;
            _reloadDuration = 0f;
        }

        // 近战（TryMelee / TryMeleeDir：连击三段轮转 + 突进 + SphereCast 命中）已拆到 WeaponService.Melee.cs

        /// <summary>
        /// 开火主入口。半自动只在"按下边沿"出一发；全自动按住按射速连发。
        /// 返回 true 表示本帧确实发射了一发（由 hit.IsHit / hit.WasBlocked 区分结果）。
        /// </summary>
        public bool TryFire(out HitResult hit)
        {
            hit = default;
            if (_weapon == null)
            {
                GameDebugger.Error("Weapon", "TryFire: _weapon=null");
                return false;
            }
            if (_weapon.IsMelee)
            {
                // 持刀时左键走近战（Boot 会改调 TryMelee，这里给出明确提示，避免"按了没反应"）
                GameDebugger.Trace("Weapon", "当前为近战武器，TryFire 不生效（应调用 TryMelee）", true);
                return false;
            }
            if (_reloadTimer > 0f) return false;

            // Z1（2026-10-21）：不允许移动射击的武器（AllowMovingShoot=false），玩家移动中拒射，需站定方可开火。
            // 默认 true 不限制，仅显式配置 false 的武器才生效（移动射击专项）。
            if (!_allowMovingShoot && _controller != null
                && _controller.HorizontalVelocity.magnitude > MoveSpeedEps)
            {
                GameDebugger.Trace("Weapon", "当前武器不允许移动射击（AllowMovingShoot=false），请站定后再开火", true);
                return false;
            }

            bool triggerEdge = _firing && !_prevFiring;
            // 发射模式：Semi=扣一次一发；Auto=按住连发；Burst=扣一次连发 N 发且松手即中断
            switch (_weapon.Mode)
            {
                case FiringMode.Auto:
                    if (!_firing) return false;
                    break;
                case FiringMode.Burst:
                    if (triggerEdge)
                    {
                        _burstActive = true;
                        _burstRemaining = Mathf.Max(1, _weapon.BurstCount);
                    }
                    if (!_firing) { _burstActive = false; _burstRemaining = 0; return false; } // 松手中断
                    if (!_burstActive || _burstRemaining <= 0) return false;
                    break;
                default: // Semi
                    if (!triggerEdge) return false;
                    break;
            }

            if (_ammo <= 0)
            {
                _burstActive = false;
                _burstRemaining = 0;
                if (_autoReload)
                {
                    GameDebugger.Event("Weapon", $"弹匣空，触发自动换弹（ammo={_ammo} reloadTimer={_reloadTimer:F3}），本帧不出弹");
                    Reload();
                }
                else
                {
                    // 自动换弹关闭：打空即停火，等玩家手动按换弹键（避免"点了没反应"时完全无日志）
                    GameDebugger.Event("Weapon", $"弹匣空且自动换弹已关闭（ammo={_ammo}），等待手动按换弹键");
                }
                return false;
            }

            var cam = _controller?.CameraTransform;
            if (cam == null)
            {
                GameDebugger.Error("Weapon", "TryFire: CameraTransform=null（IFPSController 未注入或相机未就绪），无法出弹");
                return false;
            }

            // D5（2026-10-21）：FireRateRpm<=0（内容包/手改 weapons.json 写错）会让 interval 变成
            // +∞ —— float 除零不抛异常，表现为"该武器永远卡在冷却中、永久无法开火且没有任何日志"。
            // 这里兜底为 60rpm 并按武器 id 只报一次错。
            float rpm = _weapon.FireRateRpm;
            if (rpm <= 0f)
            {
                if (_rpmWarned.Add(_weapon.WeaponId ?? ""))
                    GameDebugger.Error("Weapon", $"武器 '{_weapon.WeaponId}' 的 FireRateRpm={rpm} 非法（<=0），"
                        + "已兜底为 60rpm；请修正 weapons.json / 内容包配置");
                rpm = 60f;
            }
            var interval = 60f / rpm;
            var now = UnityEngine.Time.time;
            if (now - _fireCooldown < interval)
            {
                // 射速冷却中：自动武器按住时每帧都会到这里，用 TRACE 不刷事件日志
                GameDebugger.Trace("Weapon", $"射速冷却中: 距上发 {now - _fireCooldown:F4}s < interval {interval:F4}s（rpm={rpm}）", true);
                return false;
            }
            _fireCooldown = now;
            _ammo--;
            _mags[_weapon.WeaponId] = _ammo;   // 同步该枪弹匣余量
            if (_weapon.Mode == FiringMode.Burst)
            {
                _burstRemaining--;
                if (_burstRemaining <= 0) _burstActive = false;
            }

            _audio?.PlayShoot();

            if (_weapon.Category == WeaponCategory.Shotgun)
                return FireShotgun(cam, out hit);
            return FireSingle(cam, out hit);
        }

        private bool FireSingle(Transform cam, out HitResult hit)
        {
            hit = default;
            var dir = ComputeDirection(cam);
            // 枪口起点沿视线前方偏移 0.4m（Unity 相机视线方向 = cam.forward）。
            var origin = cam.position + cam.forward * 0.4f;
            var raw = _inner.Cast(origin, dir, _shooter);
            OnShotFired?.Invoke(origin, raw.HitPoint); // 枪口→命中点，供曳光显示
            // 2026-10-12 命中点事件：ImpactDecalSystem 据此在墙壁/障碍物/地面贴 5 秒斑点。
            // 命中靶体(IsHit=true)由订阅方自行决定是否贴——本事件已透传 hitTarget 标志。
            OnShotImpact?.Invoke(raw.HitPoint, raw.HitNormal, raw.IsHit, raw.Distance);
            // 出弹链路关键字段：枪口/视线/弹道三者的夹角可验证"后座+扩散是否符合武器参数"，
            // 命中分类(IsHit/WasBlocked/Distance)验证空间方向是否指向准星。
            float spreadAngle = Vector3.Angle(cam.forward, dir);
            GameDebugger.Event("Fire",
                $"单发 武器={_weapon.WeaponId} ammo={_ammo}/{MagCapacityValue()} stance={(_controller != null ? _controller.CurrentStance.ToString() : "-")} recoil={_recoil:F2}° bloom={_bloom:F2} effSpread={EffectiveSpreadDeg:F2}° | "
                + $"camPos={GameDebugger.Fmt(cam.position)} camFwd={GameDebugger.Fmt(cam.forward)} camEuler={cam.eulerAngles:F2} | "
                + $"origin={GameDebugger.Fmt(origin)} dir={GameDebugger.Fmt(dir)} 弹道偏离视线={spreadAngle:F3}° | "
                + $"结果 IsHit={raw.IsHit} Blocked={raw.WasBlocked} dist={raw.Distance:F2} hitPoint={GameDebugger.Fmt(raw.HitPoint)}"
                + (raw.Blocker != null ? $" blocker={raw.Blocker.name}" : "")
                + (raw.Target != null ? $" target={raw.Target.name}" : ""));
            if (raw.IsHit)
            {
                hit = raw;
                _audio?.PlayHit();
                OnHit?.Invoke(hit);
            }
            else
            {
                hit = raw;
                OnMiss?.Invoke();
            }
            ApplyRecoil();
            return true; // 已发射一发
        }

        private bool FireShotgun(Transform cam, out HitResult hit)
        {
            hit = default;
            int pellets = _shotgunPellets > 0 ? _shotgunPellets : 8;   // 单发弹丸数：设置覆盖（默认16）否则原 8
            // 枪口起点沿视线前方偏移 0.4m（Unity 相机视线方向 = cam.forward）。
            var origin = cam.position + cam.forward * 0.4f;
            HitResult firstHit = default;
            bool anyHit = false;
            int pelletHitCount = 0;
            // D7（2026-10-21）：按"命中物体"统计弹丸分布。部位由命中物体上的 BodyPartMarker 判定，
            // Core 层不认识 BodyPart，但打到同一个身体部件即同一个部位，故可按 GameObject 分组取众数。
            var perTargetCount = new Dictionary<GameObject, int>();
            var perTargetRep = new Dictionary<GameObject, HitResult>();

            for (int i = 0; i < pellets; i++)
            {
                var dir = ComputeDirection(cam); // 每弹丸独立扩散
                // 霰弹专属：单发内弹丸的锥形散布（WeaponDef.PelletSpreadDeg）。
                // 与连发枪的 JitterSpreadScale/三环分布完全解耦——这里是"一颗子弹里的碎片散开多大"。
                if (_weapon.PelletSpreadDeg > 0f)
                {
                    float conePitch, coneYaw;
                    SamplePelletCone(_weapon.PelletSpreadDeg, out conePitch, out coneYaw);
                    dir = Quaternion.Euler(-conePitch, coneYaw, 0f) * dir;
                }
                var raw = _inner.Cast(origin, dir, _shooter);
                OnShotFired?.Invoke(origin, raw.HitPoint); // 每弹丸一道曳光
                // 2026-10-12：每弹丸都触发命中点事件——霰弹扫墙时能贴一串斑点直观看出散部。
                OnShotImpact?.Invoke(raw.HitPoint, raw.HitNormal, raw.IsHit, raw.Distance);
                if (raw.IsHit)
                {
                    anyHit = true;
                    pelletHitCount++;
                    if (!firstHit.IsHit) firstHit = raw;
                    if (raw.Target != null)
                    {
                        perTargetCount.TryGetValue(raw.Target, out int c);
                        perTargetCount[raw.Target] = c + 1;
                        if (c == 0) perTargetRep[raw.Target] = raw;   // 首次命中该物体的代表结果
                    }
                }
            }

            if (anyHit)
            {
                // D7（2026-10-21）：原实现直接拿"第一颗命中的弹丸"作为整发的结算部位，
                // 于是"1 颗爆头 + 7 颗擦腿"会按爆头部位 × 8 结算，伤害明显虚高。
                // 改为按弹着分布取众数：被最多弹丸命中的那个物体（= 部位）作为本发的结算代表。
                if (perTargetCount.Count > 0)
                {
                    GameObject best = null;
                    int bestCount = 0;
                    foreach (var kv in perTargetCount)
                    {
                        if (kv.Value > bestCount) { bestCount = kv.Value; best = kv.Key; }
                    }
                    if (best != null && bestCount > 1 && perTargetRep.TryGetValue(best, out var rep))
                        firstHit = rep;
                }
                firstHit.PelletHits = pelletHitCount;   // 把命中弹丸数带出去，供伤害按 N 颗叠加
                hit = firstHit;
                _audio?.PlayHit();
                OnHit?.Invoke(hit);
            }
            else
            {
                // 霰弹全失：以最后射线终点近似落点
                var lastDir = ComputeDirection(cam);
                hit = new HitResult { IsHit = false, HitPoint = origin + lastDir * 10f, Distance = 10f };
                OnShotFired?.Invoke(origin, hit.HitPoint);
                // 2026-10-12：霰弹全空时无实际碰撞点（Distance=10m 是兜底，不是真命中面），
                // 传 Vector3.zero 法线 → ImpactDecalSystem.Show 内部判 hitNormal.sqrMagnitude<0.0001
                // 自动跳过，避免在 10m 假点贴一个悬空斑点。
                OnShotImpact?.Invoke(hit.HitPoint, Vector3.zero, false, hit.Distance);
                OnMiss?.Invoke();
            }
            GameDebugger.Event("Fire", $"霰弹 武器={_weapon.WeaponId} ammo={_ammo}/{MagCapacityValue()} 弹丸={pellets} 命中弹丸={pelletHitCount} | origin={GameDebugger.Fmt(origin)} 结果 IsHit={anyHit} Blocked={hit.WasBlocked}");
            ApplyRecoil();
            return true; // 已发射一发
        }

        // 弹道合成与采样（ComputeDirection / ApplyRecoil / SampleRingOffset / SamplePelletCone）已拆到 WeaponService.Ballistics.cs

        // ===== IShootingService 兼容（委托底层射线，保留旧调用方可用）=====
        public bool Fire(Vector3 origin, Vector3 direction, out HitResult hit)
            => _inner.Fire(origin, direction, out hit);

        public void SetFireRate(float roundsPerMinute) => _inner.SetFireRate(roundsPerMinute);
        public void SetDamage(float damage) => _inner.SetDamage(damage);
        /// <summary>Z1（2026-10-21）：转发给底层射线服务。正常路径由 Equip() 按武器
        /// effectiveRange 自动下发，本方法仅为兼容直接改射程的旧调用方。</summary>
        public void SetEffectiveRange(float meters) => _inner?.SetEffectiveRange(meters);
    }
}
