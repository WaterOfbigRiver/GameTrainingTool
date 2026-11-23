using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 玩家战术道具控制器（手雷 / 烟雾弹，2026-10-20 战术对抗，设计文档 §3.6）。
    ///
    /// 与既有的 WeaponSwitchController / ScopeController 同属 Boot 层控制器：
    /// 只做"持有数量 + 按键 → 投掷 + 冷却 + HUD 推送"，不含任何表现逻辑，
    /// 实际的飞行/爆炸/起雾全在 ThrowableSystem（Training 层）。
    /// 每帧由 TrainingLoopController 在会话门控之后驱动（暂停时按键不响应）。
    /// </summary>
    public class GadgetController
    {
        /// <summary>投掷冷却（防连扔刷伤害；手雷比烟雾短）。</summary>
        private const float GrenadeCooldown = 1.0f;
        private const float SmokeCooldown = 2.0f;
        /// <summary>HUD 提示条/预警的存续时长（秒）。</summary>
        private const float AlertSeconds = 1.8f;
        private const float HealthPackHeal = 35f;   // 必须与 PickupDef.HealthPack.Amount 一致
        /// <summary>玩家投掷点：准星前方 18m（不是无限远 —— 18m 在手雷射程内，落点可预期）。</summary>
        private const float ThrowAimDistance = 18f;

        private IThrowableSystem _throwables;
        private IInputService _input;
        private ITrainingHUD _hud;
        private IFPSController _controller;
        private IPickupSystem _pickups;
        private IPlayerHealth _health;
        private GameSettings _settings;
        private IWeaponService _weaponSrv;
        private bool _bound;

        private int _grenades;
        private int _smokes;
        private int _healthPacks;
        public int HealthPacks => _healthPacks;
        private int _ammoBoxes;
        public int AmmoBoxes => _ammoBoxes;
        private float _grenadeCd;
        private float _smokeCd;
        private float _alertT;
        private int _lastG = -1;
        private int _lastS = -1;
        private int _lastH = -1;
        private int _lastA = -1;   // 子弹盒：脏检查也要跟踪，否则捡子弹盒时背包栏不刷新

        public int Grenades => _grenades;
        public int Smokes => _smokes;

        /// <summary>
        /// 依赖注入。分两步是刻意的：本控制器在 ServiceRegistration 期就建好并进注册表
        /// （TrainingFlowController 开局要用它），但 ITrainingHUD 要等 UI 注册完才存在，
        /// 故真正的 Bind 由 TrainingLoopController 在构造期完成。
        /// </summary>
        public void Bind(IThrowableSystem throwables, IInputService input, ITrainingHUD hud,
            IFPSController controller, IPickupSystem pickups, IPlayerHealth health, GameSettings settings,
            IWeaponService weapon = null)
        {
            if (_bound) return;
            _bound = true;
            _throwables = throwables;
            _input = input;
            _hud = hud;
            _controller = controller;
            _pickups = pickups;
            _health = health;
            _settings = settings;
            _weaponSrv = weapon;
            if (_throwables != null) _throwables.OnEnemyGrenadeThrown += OnEnemyGrenadeThrown;
            if (_pickups != null) _pickups.OnPlayerPickedUp += OnPlayerPickedUp;
            // 地面拾取提示 → HUD（按 E 拾取）；满血使用血包的提示走 SetGadgetAlert
            if (_pickups != null) _pickups.OnPromptChanged += OnPickupPromptChanged;
            // 背包栏下发实际单键（覆盖旧版写死的 Ctrl+N 标签）
            if (_hud != null && _settings != null)
                _hud.SetGadgetKeys(_settings.GrenadeBinding, _settings.SmokeBinding,
                    _settings.HealthPackBinding, _settings.AmmoBoxBinding);
        }

        /// <summary>
        /// 设置实例整体替换（设置页恢复默认/导入）时由 TrainingFlowController 同步引用，
        /// 避免训练前背包读取旧实例导致局内发不出道具（2026-10-22 实例分叉修复配套）。
        /// </summary>
        public void SetSettings(GameSettings settings)
        {
            _settings = settings;
            // 设置页改键后同步刷新背包栏单键标签
            if (_hud != null && _settings != null)
                _hud.SetGadgetKeys(_settings.GrenadeBinding, _settings.SmokeBinding,
                    _settings.HealthPackBinding, _settings.AmmoBoxBinding);
        }

        /// <summary>
        /// 开局发装备。优先级：场景背包覆盖（训练库按场景记忆，2026-10-22）> 模式默认（乱斗 3 雷 2 烟，其余 0），
        /// 场景可经 CustomParams["playerGrenades"/"playerSmokes"] 显式覆盖。
        /// </summary>
        public void SetupForScenario(TrainingModeConfig cfg, string modeId, string scenarioName = null)
        {
            var lo = _settings != null ? _settings.GetScenarioLoadout(scenarioName) : null;
            var g = lo != null && lo.grenades >= 0 ? lo.grenades : LoadoutDefaults.ModeDefault(modeId, LoadoutSlot.Grenade);
            var s = lo != null && lo.smokes >= 0 ? lo.smokes : LoadoutDefaults.ModeDefault(modeId, LoadoutSlot.Smoke);
            var h = lo != null && lo.healthPacks >= 0 ? lo.healthPacks : LoadoutDefaults.ModeDefault(modeId, LoadoutSlot.Health);
            // 场景级显式 CustomParams 仍拥有最高优先级（如未来特定场景强制发枪）
            if (cfg.CustomParams != null)
            {
                if (cfg.CustomParams.TryGetValue("playerGrenades", out var pg) && pg is float pgf)
                    g = Mathf.Max(0, Mathf.FloorToInt(pgf));
                if (cfg.CustomParams.TryGetValue("playerSmokes", out var ps) && ps is float psf)
                    s = Mathf.Max(0, Mathf.FloorToInt(psf));
            }
            _grenades = g;
            _smokes = s;
            _healthPacks = h;
            _ammoBoxes = 0;
            _grenadeCd = 0f;
            _smokeCd = 0f;
            _alertT = 0f;
            _lastG = -1;
            _lastS = -1;
            _lastH = -1;
            if (_hud != null) _hud.SetGadgetAlert("");
            PushHud();
        }

        /// <summary>每帧（由 TrainingLoopController 在会话门控之后调用）。</summary>
        public void Tick(float dt)
        {
            _grenadeCd -= dt;
            _smokeCd -= dt;
            if (_alertT > 0f)
            {
                _alertT -= dt;
                if (_alertT <= 0f && _hud != null) _hud.SetGadgetAlert("");
            }
            if (!_bound || _input == null) return;

            // 背包栏折叠/展开（B，单键；Ctrl/Alt 修饰时不触发，见 InputService）
            if (_input.IsBackpackTogglePressed && _hud != null) _hud.ToggleBackpack();

            // 地面拾取交互（E）：走近拾取物 → 提示「按 E 拾取」→ 按 E 结算
            if (_pickups != null) _pickups.UpdatePlayerInteraction(_input);

            // 手雷优先于烟雾（同帧两键都按只出手雷），避免一次输入消耗两样道具
            if (_input.IsGrenadePressed) ThrowGrenade();
            else if (_input.IsSmokePressed) ThrowSmoke();
            if (_input.IsHealthPackPressed) UseHealthPack();
            if (_input.IsAmmoBoxPressed) UseAmmoBox();

            PushHud();
        }

        private void ThrowGrenade()
        {
            if (_grenadeCd > 0f) return;
            if (_grenades <= 0) { Hint(Localization.Tr("没有手雷了")); return; }
            if (_throwables == null || _controller == null) return;
            var cam = _controller.CameraTransform;
            if (cam == null) return;
            if (ThrowTo(ThrowableKind.Frag, cam))
            {
                _grenades--;
                _grenadeCd = GrenadeCooldown;
            }
        }

        private void ThrowSmoke()
        {
            if (_smokeCd > 0f) return;
            if (_smokes <= 0) { Hint(Localization.Tr("没有烟雾弹了")); return; }
            if (_throwables == null || _controller == null) return;
            var cam = _controller.CameraTransform;
            if (cam == null) return;
            if (ThrowTo(ThrowableKind.Smoke, cam))
            {
                _smokes--;
                _smokeCd = SmokeCooldown;
            }
        }

        /// <summary>按血包键：消耗 1 个血包回血（不再依赖地图拾取自动回血）。</summary>
        private void UseHealthPack()
        {
            if (_healthPacks <= 0) { Hint(Localization.Tr("没有血包了")); return; }
            if (_health == null) return;
            if (_health.Hp >= _health.MaxHp - 0.01f) { Hint(Localization.Tr("生命已满")); return; }
            _health.Heal(HealthPackHeal);
            _healthPacks--;
            Hint(Localization.Tr("使用血包 +{0}", Mathf.RoundToInt(HealthPackHeal)));
        }

        /// <summary>按子弹盒键：消耗 1 个子弹盒，给当前武器补备弹（封顶到枪型上限；已满则作废）。</summary>
        private void UseAmmoBox()
        {
            if (_ammoBoxes <= 0) { Hint(Localization.Tr("没有子弹盒了")); return; }
            if (_weaponSrv == null) return;
            var w = _weaponSrv.CurrentWeapon;
            if (w == null || w.IsMelee) { Hint(Localization.Tr("近战武器无需子弹")); return; }
            var room = _weaponSrv.MaxReserve(w) - _weaponSrv.ReserveAmmo;
            _ammoBoxes--;   // 一个子弹盒只补给当前这一支枪、且无论是否真补满都消耗掉（满了即作废）
            if (room <= 0)
            {
                Hint(Localization.Tr("子弹已满，子弹盒作废"));
                PushHud();
                return;
            }
            var add = Mathf.Min((int)PickupDef.AmmoBox.Amount, room);   // Amount 为 float，AddReserve 需 int
            _weaponSrv.AddReserve(add);
            Hint(Localization.Tr("使用子弹盒 +{0}", add));
            PushHud();
        }

        /// <summary>朝准星前方投掷；返回是否真的投出去了。</summary>
        private bool ThrowTo(ThrowableKind kind, Transform cam)
        {
            var from = cam.position;
            var to = from + cam.forward * ThrowAimDistance;
            var id = _throwables.Throw(kind, from, to, ThrowableTeam.Player);
            if (id < 0)
            {
                // 手雷够不着（朝天扔时水平距离过远）：给出提示而不是静默失败
                Hint(Localization.Tr("这个角度扔不出去"));
                return false;
            }
            GameDebugger.Event("Gadget",
                $"玩家投掷 {kind} 落点={GameDebugger.Fmt(to)} 剩余 手雷{_grenades} 烟雾{_smokes}");
            return true;
        }

        // ========== 事件 ==========

        /// <summary>敌人扔出手雷 → HUD 弹「手雷！」。没有这条玩家会死于不知道哪飞来的雷。</summary>
        private void OnEnemyGrenadeThrown(Vector3 at)
        {
            Hint(Localization.Tr("⚠ 手雷！"));
        }

        private void OnPlayerPickedUp(PickupKind kind, float amount)
        {
            var n = Mathf.Max(1, Mathf.FloorToInt(amount));
            if (kind == PickupKind.Grenade) _grenades += n;
            else if (kind == PickupKind.Smoke) _smokes += n;
            else if (kind == PickupKind.Health) _healthPacks += n;
            else if (kind == PickupKind.Ammo)
            {
                _ammoBoxes += n;   // 子弹盒进背包（不再立即补弹；按子弹盒键才补给当前枪）
            }
        }

        /// <summary>地面拾取提示（按 E 拾取 ×；null = 走开了 → 隐藏）。Tr 在 HUD 侧统一做。</summary>
        private void OnPickupPromptChanged(string text)
        {
            _hud?.SetPickupPrompt(text);
        }

        // ========== HUD ==========

        private void Hint(string text)
        {
            if (_hud == null || string.IsNullOrEmpty(text)) return;
            _hud.SetGadgetAlert(text);
            _alertT = AlertSeconds;
        }

        /// <summary>只在数量变化时推送（HUD 每帧被刷会白白触发 Canvas 重建）。</summary>
        private void PushHud()
        {
            if (_hud == null) return;
            if (_grenades == _lastG && _smokes == _lastS && _healthPacks == _lastH && _ammoBoxes == _lastA) return;
            _lastG = _grenades;
            _lastS = _smokes;
            _lastH = _healthPacks;
            _lastA = _ammoBoxes;
            _hud.SetGadgets(_grenades, _smokes, _healthPacks, _ammoBoxes);
        }
    }
}
