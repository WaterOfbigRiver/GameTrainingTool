using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Training.Targets;
using FPS_Training.Data.Models;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>测试用 ITarget 桩：反应时可配置，供计分反应采样测试使用。</summary>
    public class StubTarget : ITarget
    {
        private readonly float _reactionMs;
        public StubTarget(float reactionMs = 0f) { _reactionMs = reactionMs; }
        public string TargetId => "stub";
        public bool IsActive => true;
        public Vector3 Position => Vector3.zero;
        public float Health => 100f;
        public float MaxHealth => 100f;
        public bool IsDead => false;
        public float GetReactionMs() => _reactionMs;
        // 测试桩：不模拟对象池复用，序号恒为 0（同一实例即"同一生成"）
        public int SpawnSeq => 0;
        public bool IsAggressive => false;
        public void SetReactionClock(FPS_Training.Core.Time.ITimeService time) { }   // 桩：反应时固定，无需时钟
        public void SetProfile(TargetProfile profile) { Profile = profile; }
        /// <summary>最近一次 SetProfile 的档案（供人质局「劫持者换回站桩」等测试断言）。</summary>
        public TargetProfile Profile { get; private set; } = TargetProfile.Default;
        public void Spawn(Vector3 position, float size, float speed, float roamRadius = 0f, SkinDef characterSkin = null) { }
        public void Despawn() { OnTargetDespawned?.Invoke(this); }
        // 2026-10-20：战术对抗的敌人回血（桩：血量固定 100，不做实际结算）
        public void Heal(float amount) { }
        public bool OnHit(HitResult hit) { OnTargetHit?.Invoke(this, hit); return true; }
        public BodyPart GetZone(Vector3 worldPoint) => BodyPart.Chest;
        public void SetColor(Color color) { LastColor = color; }
        /// <summary>最近一次 SetColor 的颜色（供人质局「开火强制变红」等测试断言）。</summary>
        public Color LastColor { get; private set; } = Color.white;
        public TargetRole Role { get; private set; } = TargetRole.Enemy;
        public void SetRole(TargetRole role) { Role = role; }
        public void SetPosition(Vector3 position) { }
        public event Action<ITarget, HitResult> OnTargetHit;
        public event Action<ITarget> OnTargetDespawned;
        public event Action<ITarget> OnTargetFired;

        /// <summary>测试辅助：模拟该靶开火一次（触发 OnTargetFired）。</summary>
        public void Fire() => OnTargetFired?.Invoke(this);
    }

    /// <summary>测试用 IPlayerHealth 桩：构造时给定 hp / maxHp，便于精确断言胜负阈值。</summary>
    public class StubPlayerHealth : IPlayerHealth
    {
        private float _hp;
        private readonly float _max;
        public StubPlayerHealth(float hp, float max = 100f) { _max = max; _hp = hp; }
        public float Hp => _hp;
        public float MaxHp => _max;
        public bool IsDead => _hp <= 0f;
        public event System.Action<float> OnChanged;
        public event System.Action OnDeath;
        public bool TakeDamage(float amount) { _hp = UnityEngine.Mathf.Max(0f, _hp - amount); OnChanged?.Invoke(_hp); if (_hp <= 0f) OnDeath?.Invoke(); return _hp <= 0f; }
        /// <summary>2026-10-20：血包回血（钳到上限，与 PlayerHealth 同口径）。</summary>
        public void Heal(float amount) { _hp = UnityEngine.Mathf.Min(_max, _hp + UnityEngine.Mathf.Max(0f, amount)); OnChanged?.Invoke(_hp); }
        public void Reset() { _hp = _max; OnChanged?.Invoke(_hp); }
    }

    /// <summary>测试用 IView 桩：记录 Show/Hide 调用，供导航断言。</summary>
    public class StubView : IView
    {
        public bool Shown { get; private set; }
        public bool Hidden { get; private set; }
        public bool IsVisible => Shown && !Hidden;
        public object LastData { get; private set; }
        public void Show() { Shown = true; Hidden = false; }
        public void Hide() { Hidden = true; Shown = false; }
        public void BindData(object data) { LastData = data; }
    }
}
