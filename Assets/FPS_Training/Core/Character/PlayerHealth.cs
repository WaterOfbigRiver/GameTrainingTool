using System;
using UnityEngine;

namespace FPS_Training.Core.Character
{
    /// <summary>
    /// 玩家生命值服务（被攻击型靶体扣减；HUD 实时显示）。
    /// 纯数据单例，由 DI 注册，不依赖 MonoBehaviour，避免额外 GO 接线。
    /// </summary>
    public interface IPlayerHealth
    {
        float Hp { get; }
        float MaxHp { get; }
        bool IsDead { get; }
        /// <summary>受到伤害；返回是否致死。hp<=0 触发 OnDeath 且锁定在 0。</summary>
        bool TakeDamage(float amount);
        /// <summary>按量回血（血包）；钳到 MaxHp。死者不回血（回血不能复活）。</summary>
        void Heal(float amount);
        void Reset();
        event Action<float> OnChanged;   // 参数：当前 hp（含本次变化后的值）
        event Action OnDeath;
    }

    public class PlayerHealth : IPlayerHealth
    {
        private float _max = 100f;
        private float _hp = 100f;

        public float Hp => _hp;
        public float MaxHp => _max;
        public bool IsDead => _hp <= 0f;

        public event Action<float> OnChanged;
        public event Action OnDeath;

        public PlayerHealth(float maxHp = 100f)
        {
            _max = Mathf.Max(1f, maxHp);
            _hp = _max;
        }

        public bool TakeDamage(float amount)
        {
            if (_hp <= 0f) return false;
            _hp = Mathf.Max(0f, _hp - Mathf.Max(0f, amount));
            OnChanged?.Invoke(_hp);
            if (_hp <= 0f) OnDeath?.Invoke();
            return _hp <= 0f;
        }

        public void Heal(float amount)
        {
            if (_hp <= 0f) return;                       // 死者不回血：回血不能复活
            var before = _hp;
            _hp = Mathf.Min(_max, _hp + Mathf.Max(0f, amount));
            // 只在真有变化时通知：满血踩血包不应每帧刷 HUD
            if (!Mathf.Approximately(before, _hp)) OnChanged?.Invoke(_hp);
        }

        public void Reset()
        {
            _hp = _max;
            OnChanged?.Invoke(_hp);
        }
    }
}
