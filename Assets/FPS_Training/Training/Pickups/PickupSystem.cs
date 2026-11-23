using System;
using System.Collections.Generic;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Debugging;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Pickups
{
    /// <summary>
    /// 拾取物系统（2026-10-20 战术对抗，设计文档 §4）。
    ///
    /// 玩家侧：走近 → 提示「按 E 拾取」→ 按 E 结算（2026-10-22 由静默自动拾取改为按键交互）。
    /// 敌人侧：AI 先 FindNearest 走到点上，再 TryConsume —— 主动权在 AI，系统只做判定与结算。
    ///
    /// 拾取刻意用"距离 + 血量"的显式判定而不用 OnTriggerEnter：
    /// ① 零 Prefab 项目里给运行时图元加碰撞体触发回调是额外开销；
    /// ② 距离判定随 Tick 走，暂停时不调用即冻结，与 GamePause 口径一致；
    /// ③ 判定是纯函数，headless 可单测（见 TacticalCombatTests 的拾取用例）。
    /// </summary>
    public class PickupSystem : MonoBehaviour, IPickupSystem
    {
        /// <summary>撒点时避开环境物的重采样上限（防止卡在"全是障碍物"的地图角落）。</summary>
        private const int MaxScatterTries = 12;

        private static int _envMask = -1;

        private readonly List<PickupItem> _items = new List<PickupItem>();
        private readonly List<PickupItem> _pool = new List<PickupItem>();

        // 定时随机补投（2026-10-22）：不定时在场地随机空位补投补给，避免战局中后期无补给可捡。
        private Vector3 _spawnOrigin;
        private bool _timedEnabled;
        private float _spawnMin, _spawnMax, _spawnMinDist, _spawnMaxDist, _spawnTimer, _spawnCap;
        private System.Random _spawnRng;

        private IPlayerHealth _playerHealth;
        private IAudioService _audio;

        public event Action<PickupKind, float> OnPlayerPickedUp;

        /// <summary>玩家拾取提示文本变化（null = 隐藏）。</summary>
        public event Action<string> OnPromptChanged;

        public void Init(IPlayerHealth playerHealth, IAudioService audio)
        {
            _playerHealth = playerHealth;
            _audio = audio;
        }

        // ========== 布点 ==========

        public void Scatter(Vector3 origin, int healthCount, int grenadeCount, int smokeCount,
            int ammoCount, float minDist, float maxDist, int seed)
        {
            _spawnOrigin = origin;   // 供定时补投作中心参考
            // 用 System.Random + 固定种子：与 MapPropMapper 的散布同口径（同种子可复现），
            // 且不会扰动 UnityEngine.Random 的全局状态（靶生成/AI 掷骰都依赖它）。
            var rng = new System.Random(seed);
            Place(origin, rng, minDist, maxDist, PickupDef.HealthPack, healthCount);
            Place(origin, rng, minDist, maxDist, PickupDef.GrenadeCrate, grenadeCount);
            Place(origin, rng, minDist, maxDist, PickupDef.SmokeCrate, smokeCount);
            Place(origin, rng, minDist, maxDist, PickupDef.AmmoBox, ammoCount);
            GameDebugger.Event("Pickup",
                $"布点 血包{healthCount} 手雷{grenadeCount} 烟雾{smokeCount} 子弹{ammoCount} → 实落 {_items.Count} 个");
        }

        private void Place(Vector3 origin, System.Random rng, float minDist, float maxDist,
            PickupDef def, int count)
        {
            for (var i = 0; i < count; i++)
            {
                Vector3 pos = default;
                var ok = false;
                for (var tries = 0; tries < MaxScatterTries && !ok; tries++)
                {
                    var ang = rng.NextDouble() * Math.PI * 2.0;
                    var dist = minDist + (maxDist - minDist) * rng.NextDouble();
                    var p = origin + new Vector3((float)Math.Cos(ang), 0f, (float)Math.Sin(ang)) * (float)dist;
                    p.y = 0f;
                    if (!IsBlocked(p)) { pos = p; ok = true; }
                }
                if (!ok) continue;   // 实在找不到空位就少放一个，绝不硬塞进墙里

                var item = Rent();
                item.Setup(def, pos, (float)rng.NextDouble());
                _items.Add(item);
            }
        }

        /// <summary>点位是否落在环境物里（墙/树/车/房）。</summary>
        private static bool IsBlocked(Vector3 p)
        {
            var probe = p + Vector3.up * 0.6f;
            return Physics.CheckSphere(probe, 0.7f, EnvMask(), QueryTriggerInteraction.Ignore);
        }

        // ========== 定时随机补投（2026-10-22） ==========

        /// <summary>
        /// 开启定时随机补投：每隔 [intervalMin, intervalMax] 秒，在场地随机空位补投 1 个补给，
        /// 种类加权随机（子弹最多），场上总数不超过 cap。首投尽快（≤8s），避免"还没出现游戏就结束"。
        /// 与 Scatter 的初始布点叠加：开局即有固定点，定时补投负责中后期持续供给、散落各地不扎堆。
        /// </summary>
        public void EnableTimedSpawn(Vector3 origin, float intervalMin, float intervalMax,
            float minDist, float maxDist, float cap, int seed)
        {
            _spawnOrigin = origin;
            _timedEnabled = true;
            _spawnMin = Mathf.Max(1f, intervalMin);
            _spawnMax = Mathf.Max(_spawnMin, intervalMax);
            _spawnMinDist = minDist;
            _spawnMaxDist = maxDist;
            _spawnCap = Mathf.Max(1f, cap);
            _spawnRng = new System.Random(seed);
            _spawnTimer = Mathf.Min(_spawnMin, 8f);   // 首投尽快，避免开局空窗
        }

        /// <summary>在场地随机空位补投 1 个补给（加权随机种类：子弹 40% / 血包 25% / 手雷 20% / 烟雾 15%）。</summary>
        private void SpawnOneRandom()
        {
            var r = _spawnRng.NextDouble();
            var def = r < 0.40 ? PickupDef.AmmoBox
                       : r < 0.65 ? PickupDef.HealthPack
                       : r < 0.85 ? PickupDef.GrenadeCrate
                                  : PickupDef.SmokeCrate;
            Place(_spawnOrigin, _spawnRng, _spawnMinDist, _spawnMaxDist, def, 1);
            GameDebugger.Event("Pickup", $"定时补投 {def.Kind}（场上 {_items.Count}/{_spawnCap:0}）");
        }

        // ========== 每帧 ==========

        public void Tick(float dt)
        {
            for (var i = _items.Count - 1; i >= 0; i--)
            {
                var item = _items[i];
                item.Step(dt);
                if (item.IsGone)
                {
                    _items.RemoveAt(i);
                    Return(item);
                    continue;
                }
            }

            // 定时随机补投：每隔 [min,max] 秒在场地随机空位补投一个补给，散落各地、不扎堆。
            if (_timedEnabled && _spawnRng != null)
            {
                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    if (_items.Count < _spawnCap) SpawnOneRandom();
                    _spawnTimer = _spawnMin + (_spawnMax - _spawnMin) * (float)_spawnRng.NextDouble();
                }
            }
        }

        // ========== 玩家侧按键拾取（2026-10-22：静默自动拾取 → 按 E 拾取） ==========

        private string _lastPrompt;

        /// <summary>
        /// 玩家拾取交互：找半径内最近可用拾取物 → 推送提示 → 响应拾取键。
        /// 旧版走近静默自动收：血包满血时无声不生效，玩家以为"没法捡"且无任何提示（用户反馈）。
        /// 判定仍复用纯函数 ShouldPickup（距离/敌我可用性，以及仅针对敌人的满血限制）。
        /// </summary>
        public void UpdatePlayerInteraction(FPS_Training.Core.Input.IInputService input)
        {
            var pp = Target.PlayerTransform;
            string prompt = null;
            PickupItem best = null;
            var bestD = float.MaxValue;
            if (pp != null && _playerHealth != null)
            {
                foreach (var it in _items)
                {
                    if (!it.IsAvailable) continue;
                    var d = Vector3.Distance(pp.position, it.Position);
                    if (d <= it.Def.Radius && d < bestD) { bestD = d; best = it; }
                }
                // 玩家侧拾取与使用解耦：满血也能把血包捡进背包囤着，故任意血量都可拾取，
                // "满血时使用无效"的提示改由 GadgetController.UseHealthPack 在按键使用时给出。
                if (best != null)
                    prompt = "按 E 拾取 " + DisplayName(best.Kind);
            }
            if (prompt != _lastPrompt)
            {
                _lastPrompt = prompt;
                OnPromptChanged?.Invoke(prompt);
            }
            if (best != null && input != null && input.IsPickupPressed
                && PickupDef.ShouldPickup(best.Def, bestD, false, _playerHealth.Hp, _playerHealth.MaxHp))
                Collect(best, false, null);
        }

        private static string DisplayName(PickupKind k)
            => k == PickupKind.Grenade ? "手雷"
             : k == PickupKind.Smoke ? "烟雾弹"
             : k == PickupKind.Ammo ? "子弹盒"
             : "血包";

        // ========== 敌人侧 ==========

        public PickupItem FindNearest(Vector3 pos, PickupKind kind, float maxDist)
        {
            PickupItem best = null;
            var bestD = maxDist;
            foreach (var it in _items)
            {
                if (!it.IsAvailable || it.Kind != kind) continue;
                var d = Vector3.Distance(pos, it.Position);
                if (d <= bestD) { bestD = d; best = it; }
            }
            return best;
        }

        public bool TryConsume(PickupItem item, bool isEnemy, ITarget consumer)
        {
            if (item == null || !item.IsAvailable) return false;
            var hp = consumer != null ? consumer.Health : 0f;
            var max = consumer != null ? consumer.MaxHealth : 1f;
            var d = isEnemy && consumer != null ? Vector3.Distance(consumer.Position, item.Position) : 0f;
            if (!PickupDef.ShouldPickup(item.Def, d, isEnemy, hp, max)) return false;
            Collect(item, isEnemy, consumer);
            return true;
        }

        private void Collect(PickupItem item, bool isEnemy, ITarget consumer)
        {
            var def = item.Def;
            if (isEnemy && consumer != null)
            {
                var amount = PickupDef.HealAmount(def, consumer.Health, consumer.MaxHealth);
                consumer.Heal(amount);
                GameDebugger.Event("Pickup", $"敌人拾取 {def.Kind} +{amount:0.#}（AI 抢血包）");
            }
            else if (!isEnemy)
            {
                // 血包/子弹盒按"个"入库：Amount 分别是回血量/使用时备弹量，都不是背包个数。
                var amt = def.Kind == PickupKind.Health || def.Kind == PickupKind.Ammo ? 1f : def.Amount;
                OnPlayerPickedUp?.Invoke(def.Kind, amt);
                GameDebugger.Event("Pickup", $"玩家拾取 {def.Kind} x{amt:0.#}");
            }
            _audio?.PlayPickup();
            item.Consume();
        }

        public int AvailableCount(PickupKind kind)
        {
            var n = 0;
            foreach (var it in _items)
                if (it.IsAvailable && it.Kind == kind) n++;
            return n;
        }

        // ========== 清场 ==========

        public void Clear()
        {
            for (var i = _items.Count - 1; i >= 0; i--) Return(_items[i]);
            _items.Clear();
            _timedEnabled = false;
            _spawnRng = null;
            _spawnTimer = 0f;
        }

        // ========== 对象池 ==========

        private PickupItem Rent()
        {
            PickupItem it;
            if (_pool.Count > 0)
            {
                it = _pool[_pool.Count - 1];
                _pool.RemoveAt(_pool.Count - 1);
            }
            else
            {
                var go = new GameObject("Pickup");
                go.transform.SetParent(transform, false);
                it = go.AddComponent<PickupItem>();
            }
            return it;
        }

        private void Return(PickupItem it)
        {
            if (it == null) return;
            it.Retire();
            _pool.Add(it);
        }

        private static int EnvMask()
        {
            if (_envMask == -1) _envMask = LayerMask.GetMask("Environment");
            return _envMask;
        }
    }
}
