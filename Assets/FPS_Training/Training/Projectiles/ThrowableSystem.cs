using System;
using System.Collections.Generic;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 投掷物系统（2026-10-20 战术对抗，设计文档 §3）。
    ///
    /// 职责：对象池 → 投掷 → 每帧推进（自定义运动学积分）→ 引信引爆 → 范围伤害结算 → 烟雾遮蔽。
    /// 每帧只被 TrainingLoopController 在"会话运行中且未暂停"时调一次 Tick，
    /// 故暂停时手雷会**定格**（而不是像 Rigidbody 那样在暂停菜单背后飞完并炸掉）。
    ///
    /// 伤害分工：
    ///  · 玩家手雷（team=Player）→ 伤敌人，自伤由 ThrowableDef.SelfDamage 决定；
    ///  · 敌人手雷（team=Enemy）→ 只伤玩家，不伤敌人（不做敌敌误伤：混战时敌敌互炸会让场面不可读）。
    /// </summary>
    public class ThrowableSystem : MonoBehaviour, IThrowableSystem
    {
        /// <summary>同屏敌方手雷上限（防"手雷雨"：玩家同时躲三颗雷是纯折磨）。</summary>
        public const int MaxEnemyGrenades = 1;
        /// <summary>同屏烟团上限（性能 + 防满屏白）。</summary>
        public const int MaxActiveSmokes = 4;

        // 投掷物配色统一取自 ItemModelSpec.Throwable（占位规格锁定，皮肤不改动判定）

        private static int _targetMask = -1;
        private static int _envMask = -1;

        private readonly List<ThrowableItem> _active = new List<ThrowableItem>();
        private readonly List<ThrowableItem> _pool = new List<ThrowableItem>();
        private readonly List<SmokeVolume> _smokes = new List<SmokeVolume>();
        private readonly List<SmokeVolume> _smokePool = new List<SmokeVolume>();
        private readonly List<BlastFx> _fxs = new List<BlastFx>();
        private readonly List<BlastFx> _fxPool = new List<BlastFx>();
        private readonly HashSet<ITarget> _blasted = new HashSet<ITarget>();

        private IPlayerHealth _playerHealth;
        private IAudioService _audio;

        /// <summary>
        /// 玩家手雷是否也炸自己（GameSettings.GrenadeSelfDamage 的运行时镜像，默认 true）。
        /// 放在系统层而不是塞进 ThrowableDef：自伤是**玩家侧设置**，与"这颗雷本身的数值"无关，
        /// 敌雷永远不伤敌人（敌雷的 Def.SelfDamage 恒为 false，这里也不生效）。
        /// </summary>
        public bool SelfDamageEnabled { get; set; } = true;

        public int ActiveEnemyGrenades { get; private set; }
        public int ActiveSmokes => _smokes.Count;

        public event Action<ITarget> OnGrenadeKill;
        public event Action<Vector3> OnExplosion;
        public event Action<Vector3> OnEnemyGrenadeThrown;
        public event Action<Vector3> OnEnemySmoke;

        /// <summary>依赖注入（MonoBehaviour 无构造函数注入，沿用项目的 Init 风格）。</summary>
        public void Init(IPlayerHealth playerHealth, IAudioService audio)
        {
            _playerHealth = playerHealth;
            _audio = audio;
        }

        // ========== 投掷 ==========

        public int Throw(ThrowableKind kind, Vector3 from, Vector3 to, int team)
        {
            var def = DefOf(kind, team);
            if (!def.IsValid) return -1;

            var solved = Ballistics.SolveLowArc(from, to, def.ThrowSpeed, out var v);
            if (kind == ThrowableKind.Frag)
            {
                // 手雷必须先解出弹道：够不着就别扔
                // （否则敌人拿到的是"扔到天上炸自己脚"的结果，纯属滑稽）
                if (!solved)
                {
                    GameDebugger.Trace("Projectile",
                        $"手雷够不着，放弃投掷 dist={Vector3.Distance(from, to):F1}m speed={def.ThrowSpeed}", false);
                    return -1;
                }
                return Spawn(def, from, v, team);
            }

            // 烟雾弹允许直接抛（扔在自己脚下也要生效），弹道解不出时退化为直线方向
            if (!solved) v = (to - from).magnitude > 0.01f ? (to - from).normalized * def.ThrowSpeed : Vector3.zero;
            return Spawn(def, from, v, team);
        }

        public int ThrowWithVelocity(ThrowableKind kind, Vector3 from, Vector3 velocity, int team)
        {
            var def = DefOf(kind, team);
            if (!def.IsValid) return -1;
            return Spawn(def, from, velocity, team);
        }

        private int Spawn(ThrowableDef def, Vector3 from, Vector3 velocity, int team)
        {
            if (def.Kind == ThrowableKind.Frag && team == ThrowableTeam.Enemy
                && ActiveEnemyGrenades >= MaxEnemyGrenades)
                return -1;
            if (def.Kind == ThrowableKind.Smoke && _smokes.Count >= MaxActiveSmokes) return -1;

            var item = RentItem();
            var color = def.Kind == ThrowableKind.Smoke
                ? ItemModelSpec.Throwable.SmokeColor
                : (team == ThrowableTeam.Enemy ? ItemModelSpec.Throwable.EnemyFragColor : ItemModelSpec.Throwable.PlayerFragColor);
            item.Launch(def, from, velocity, team, color);

            if (def.Kind == ThrowableKind.Frag && team == ThrowableTeam.Enemy)
                ActiveEnemyGrenades++;

            GameDebugger.Event("Projectile",
                $"投掷 {def.Kind} team={(team == ThrowableTeam.Enemy ? "敌" : "玩家")} " +
                $"from={GameDebugger.Fmt(from)} v={velocity.magnitude:F1}m/s");
            if (def.Kind == ThrowableKind.Frag && team == ThrowableTeam.Enemy)
                OnEnemyGrenadeThrown?.Invoke(from);
            return 1;
        }

        private static ThrowableDef DefOf(ThrowableKind kind, int team)
        {
            if (kind == ThrowableKind.Smoke)
                return team == ThrowableTeam.Enemy ? ThrowableDef.EnemySmoke : ThrowableDef.PlayerSmoke;
            return team == ThrowableTeam.Enemy ? ThrowableDef.EnemyFrag : ThrowableDef.PlayerFrag;
        }

        // ========== 每帧 ==========

        public void Tick(float dt)
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var item = _active[i];
                item.Step(dt);
                if (item.IsRetired) { _active.RemoveAt(i); ReturnItem(item); continue; }

                if (item.Def.Kind == ThrowableKind.Frag)
                {
                    if (item.Age >= item.Def.FuseSec) { Detonate(item); _active.RemoveAt(i); ReturnItem(item); }
                }
                else if (item.IsResting || item.Age >= 6f)
                {
                    // 落地才起雾（2026-10-22 修复：旧条件 Age>=SmokeGrowSec≈1s，抛高滞空超过 1s 就在空中开花，
                    // 不合常理）；6s 兜底仅防病态滚动永不静止的极端情况
                    PopSmoke(item);
                    _active.RemoveAt(i);
                    ReturnItem(item);
                }
            }

            for (var i = _smokes.Count - 1; i >= 0; i--)
            {
                var s = _smokes[i];
                s.Step(dt);
                if (s.IsExpired) { _smokes.RemoveAt(i); ReturnSmoke(s); }
            }

            for (var i = _fxs.Count - 1; i >= 0; i--)
            {
                var f = _fxs[i];
                f.Step(dt);
                if (f.IsDone) { _fxs.RemoveAt(i); ReturnFx(f); }
            }
        }

        // ========== 爆炸 ==========

        private void Detonate(ThrowableItem item)
        {
            var def = item.Def;
            var center = item.transform.position;

            if (item.Team == ThrowableTeam.Enemy) ActiveEnemyGrenades = Mathf.Max(0, ActiveEnemyGrenades - 1);
            item.MarkConsumed();
            OnExplosion?.Invoke(center);
            _audio?.PlayExplosion();
            var fx = RentFx();
            fx.Play(center, def.BlastRadius);
            _fxs.Add(fx);

            GameDebugger.Event("Projectile",
                $"爆炸 pos={GameDebugger.Fmt(center)} r={def.BlastRadius} dmg={def.MaxDamage} " +
                $"team={(item.Team == ThrowableTeam.Enemy ? "敌" : "玩家")}");

            if (item.Team == ThrowableTeam.Player) DamageTargets(center, def);
            DamagePlayer(center, def, item.Team == ThrowableTeam.Player);
        }

        /// <summary>玩家手雷炸敌人：距离衰减 + 掩体判定，命中与击杀走既有 Target 通道。</summary>
        private void DamageTargets(Vector3 center, ThrowableDef def)
        {
            _blasted.Clear();
            var cols = Physics.OverlapSphere(center, def.BlastRadius, TargetMask());
            foreach (var c in cols)
            {
                if (c == null) continue;
                var t = c.GetComponentInParent<ITarget>();
                if (t == null || !t.IsActive || t.IsDead) continue;
                if (!_blasted.Add(t)) continue;   // 同一个靶的多个身体部件只结算一次

                var point = t.Position + Vector3.up * 0.6f;   // 胸口近似（不用精确部位）
                var distance = Vector3.Distance(point, center);
                var blocked = Physics.Linecast(center, point, EnvMask(), QueryTriggerInteraction.Ignore);
                var dmg = Explosion.Resolve(distance, blocked, def);
                if (dmg <= 0f) continue;

                var hit = new HitResult
                {
                    IsHit = true,
                    HitPoint = point,
                    HitZone = BodyPart.None,     // 爆炸不按部位：刻意不走枪械的 ZoneDamage 口径
                    Damage = dmg,
                    Distance = distance,
                    Target = c.gameObject
                };
                var wasDead = t.IsDead;
                var effective = t.OnHit(hit);
                if (effective && !wasDead && t.IsDead) OnGrenadeKill?.Invoke(t);
            }
        }

        /// <summary>敌雷伤玩家；玩家手雷自伤（受 SelfDamage 开关控制）。</summary>
        private void DamagePlayer(Vector3 center, ThrowableDef def, bool thrownByPlayer)
        {
            if (_playerHealth == null) return;
            if (thrownByPlayer && (!def.SelfDamage || !SelfDamageEnabled)) return;
            var pp = Target.PlayerTransform;
            if (pp == null) return;

            var distance = Vector3.Distance(pp.position, center);
            if (distance >= def.BlastRadius) return;
            var blocked = Physics.Linecast(center, pp.position, EnvMask(), QueryTriggerInteraction.Ignore);
            var dmg = Explosion.Resolve(distance, blocked, def);
            if (dmg <= 0f) return;

            var before = _playerHealth.Hp;
            _playerHealth.TakeDamage(dmg);
            GameDebugger.Event("Combat",
                $"手雷自伤/被炸 -{before - _playerHealth.Hp:0.#}  距{distance:0.#}m" +
                $"{(blocked ? "（掩体后）" : "")}  HP={Mathf.CeilToInt(_playerHealth.Hp)}");
        }

        private void PopSmoke(ThrowableItem item)
        {
            var pos = item.transform.position;
            item.MarkConsumed();
            var s = RentSmoke();
            s.transform.position = pos;
            s.Begin(item.Def);
            _smokes.Add(s);
            _audio?.PlaySmokePop();
            if (item.Team == ThrowableTeam.Enemy) OnEnemySmoke?.Invoke(pos);
            GameDebugger.Event("Projectile", $"起雾 pos={GameDebugger.Fmt(pos)} r={item.Def.SmokeMaxRadius}");
        }

        // ========== 遮蔽 ==========

        public bool BlocksSight(Vector3 a, Vector3 b)
        {
            for (var i = 0; i < _smokes.Count; i++)
            {
                var s = _smokes[i];
                if (s == null || s.IsRetired) continue;
                if (SmokeMath.BlocksSight(a, b, s.Center, s.BlockRadius)) return true;
            }
            return false;
        }

        // ========== 清场 ==========

        public void Clear()
        {
            for (var i = _active.Count - 1; i >= 0; i--) ReturnItem(_active[i]);
            _active.Clear();
            for (var i = _smokes.Count - 1; i >= 0; i--) ReturnSmoke(_smokes[i]);
            _smokes.Clear();
            for (var i = _fxs.Count - 1; i >= 0; i--) ReturnFx(_fxs[i]);
            _fxs.Clear();
            ActiveEnemyGrenades = 0;
        }

        // ========== 对象池 ==========

        private ThrowableItem RentItem()
        {
            ThrowableItem it;
            if (_pool.Count > 0)
            {
                it = _pool[_pool.Count - 1];
                _pool.RemoveAt(_pool.Count - 1);
            }
            else
            {
                var go = new GameObject("Throwable");
                go.transform.SetParent(transform, false);
                it = go.AddComponent<ThrowableItem>();
            }
            _active.Add(it);
            return it;
        }

        private void ReturnItem(ThrowableItem it)
        {
            if (it == null) return;
            if (it.Team == ThrowableTeam.Enemy && !it.Consumed && it.Def.Kind == ThrowableKind.Frag)
                ActiveEnemyGrenades = Mathf.Max(0, ActiveEnemyGrenades - 1);
            it.Retire();
            _pool.Add(it);
        }

        private SmokeVolume RentSmoke()
        {
            SmokeVolume s;
            if (_smokePool.Count > 0)
            {
                s = _smokePool[_smokePool.Count - 1];
                _smokePool.RemoveAt(_smokePool.Count - 1);
            }
            else
            {
                var go = new GameObject("Smoke");
                go.transform.SetParent(transform, false);
                s = go.AddComponent<SmokeVolume>();
            }
            return s;
        }

        private void ReturnSmoke(SmokeVolume s)
        {
            if (s == null) return;
            s.Retire();
            _smokePool.Add(s);
        }

        private BlastFx RentFx()
        {
            BlastFx f;
            if (_fxPool.Count > 0)
            {
                f = _fxPool[_fxPool.Count - 1];
                _fxPool.RemoveAt(_fxPool.Count - 1);
            }
            else
            {
                var go = new GameObject("BlastFx");
                go.transform.SetParent(transform, false);
                f = go.AddComponent<BlastFx>();
            }
            return f;
        }

        private void ReturnFx(BlastFx f)
        {
            if (f == null) return;
            f.Retire();
            _fxPool.Add(f);
        }

        // ========== 层掩码（缓存，避免每次爆炸都 GetMask）==========

        private static int TargetMask()
        {
            if (_targetMask == -1) _targetMask = LayerMask.GetMask("Target");
            return _targetMask;
        }

        private static int EnvMask()
        {
            if (_envMask == -1) _envMask = LayerMask.GetMask("Environment");
            return _envMask;
        }
    }
}
