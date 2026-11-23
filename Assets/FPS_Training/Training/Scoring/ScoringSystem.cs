using System.Collections.Generic;
using FPS_Training.Core.Combat;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 计分系统实现
    /// </summary>
    public class ScoringSystem : IScoringSystem
    {
        /// <summary>单个手雷击杀的得分（低于一枪爆头的 100×倍率：手雷是范围手段，不该比枪法更值钱）。</summary>
        public const int GrenadeKillPoints = 50;

        private int _totalShots;
        private int _hits;
        private int _combo;
        private int _maxCombo;
        private int _kills;
        /// <summary>手雷击杀数（单独计数：不进 Hits / TotalShots，保住命中率口径）</summary>
        private int _grenadeKills;
        private readonly List<float> _reactionMs = new List<float>();
        // X5（2026-10-21）：反应时总和的增量维护值——GetScore 每帧被调用 3~4 次，
        // 旧实现每次都要遍历全部样本重新求和（长局上千样本 × 每帧 4 次）。
        private float _reactionSum;
        // 反应时去重账本：靶 → 采样时的"本次生成序号"（ITarget.SpawnSeq）。
        // 只活到本局（Reset 清空）：跨局复用同一靶实例的第二局能正常重采。
        private readonly Dictionary<ITarget, int> _sampledSpawnSeq = new Dictionary<ITarget, int>();

        public void Reset()
        {
            _totalShots = 0;
            _hits = 0;
            _combo = 0;
            _maxCombo = 0;
            _kills = 0;
            _grenadeKills = 0;
            _reactionMs.Clear();
            _reactionSum = 0f;   // X5：与样本列表同起同落，否则总和会跨局累积
            _sampledSpawnSeq.Clear();
        }

        public void RegisterHit(ITarget target, HitResult hit)
        {
            _hits++;
            _totalShots++;
            _combo++;
            if (_combo > _maxCombo) _maxCombo = _combo;
            // 反应时采样：多血靶（如 120HP 攻击靶）需多发命中，若每次命中都记自 spawn 起的耗时，
            // avgReaction 会被污染成"靶存活时长"而非反应速度，速度奖励随之失真——故"每次生成只采一次"。
            // 去重键是"靶 + 本次生成序号"（ITarget.SpawnSeq），而不是"靶实例"：
            // 对象池复用同一个实例（reflex 的 MaxActive=1 场景整局循环复用），按实例去重会让
            // 整局只采到第 1 个样本，平均反应时 / 速度奖励 / ReactionUnder 类目标从此冻结；
            // 账本只活到本局（Reset 清空），故跨局复用同一实例的第二局能正常重采。
            if (target == null) return;
            if (_sampledSpawnSeq.TryGetValue(target, out var seq) && seq == target.SpawnSeq) return;
            _sampledSpawnSeq[target] = target.SpawnSeq;
            var reactionMs = target.GetReactionMs();
            _reactionMs.Add(reactionMs);
            _reactionSum += reactionMs;   // X5：增量维护总和
        }

        public void RegisterMiss()
        {
            _totalShots++;
            _combo = 0;
        }

        public void RegisterKill()
        {
            _kills++;
        }

        public void RegisterGrenadeKill()
        {
            _kills++;
            _grenadeKills++;
        }

        public TrainingScore GetScore()
        {
            var accuracy = _totalShots > 0 ? (float)_hits / _totalShots : 0f;
            float avgReaction = 0;
            // X5（2026-10-21）：直接用增量维护的总和，不再逐条遍历
            if (_reactionMs.Count > 0) avgReaction = _reactionSum / _reactionMs.Count;

            // 得分 = 命中数×100 + 准确度奖励 + 速度奖励 + 手雷击杀奖励
            // 手雷加分是**加法项**且旧存档该值恒为 0 —— 既有历史 PB 一分不变，向后兼容。
            var accuracyBonus = Mathf.RoundToInt(accuracy * 500);
            var speedBonus = avgReaction > 0 ? Mathf.RoundToInt(Mathf.Max(0, (1000 - avgReaction) / 10)) : 0;
            var score = _hits * 100 + accuracyBonus + speedBonus + _grenadeKills * GrenadeKillPoints;

            return new TrainingScore
            {
                TotalShots = _totalShots,
                Hits = _hits,
                Kills = _kills,
                GrenadeKills = _grenadeKills,
                Accuracy = accuracy,
                AvgReactionMs = avgReaction,
                Score = score,
                Combo = _combo,
                MaxCombo = _maxCombo
            };
        }
    }
}
