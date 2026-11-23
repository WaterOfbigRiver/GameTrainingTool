using System;
using FPS_Training.Core.Combat;
using FPS_Training.Data.Persistence;
using FPS_Training.Debugging;
using FPS_Training.Training.Aim;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Projectiles;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 训练会话实现（管理单轮训练生命周期）
    /// </summary>
    public class TrainingSession : ITrainingSession
    {
        private readonly IScoringSystem _scoring;
        private readonly ISessionRepository _repo;
        private readonly IWeaponService _shooting;
        private readonly IAimSampleCollector _aimCollector;   // M3：瞄准采样（可为 null，不阻塞成绩主链）
        // 2026-10-20 战术对抗：手雷击杀入账（可为 null —— 未装配战术系统时成绩主链照常）
        private readonly IThrowableSystem _throwables;

        private ITrainingMode _mode;
        private TrainingModeConfig _config;
        private bool _running;
        private TrainingSessionResult _result;

        public TrainingSessionResult Result => _result;
        public ITrainingMode Mode => _mode;
        public bool IsRunning => _running;

        public event Action<ITrainingMode> OnSessionStarted;
        public event Action<TrainingSessionResult> OnSessionEnded;

        public TrainingSession(IScoringSystem scoring, ISessionRepository repo, IWeaponService shooting,
            IAimSampleCollector aimCollector = null, IThrowableSystem throwables = null)
        {
            _scoring = scoring;
            _repo = repo;
            _shooting = shooting;
            _aimCollector = aimCollector;
            _throwables = throwables;
        }

        public void Start(ITrainingMode mode, TrainingModeConfig config)
        {
            GameDebugger.Section($"Session.Start: mode={mode?.GetType().Name} dur={config.DurationSec}s targets={config.TargetCount} speed={config.TargetSpeed} size={config.TargetSize} dist={config.SpawnDistance}");
            _mode = mode;
            _config = config;
            _scoring.Reset();
            _aimCollector?.BeginSession();   // M3：清上一局瞄准样本（喂帧由 TrainingLoopController 主循环负责）

            _shooting.OnHit += OnShootingHit;
            _shooting.OnMiss += OnShootingMiss;
            // 手雷击杀：走独立的入账口（只加 Kills + 得分，不碰命中率分母）
            if (_throwables != null) _throwables.OnGrenadeKill += OnGrenadeKill;

            mode.Initialize(config);
            mode.Start();
            _running = true;
            GameDebugger.Event("Session", $"会话已启动 running={_running}，已订阅武器 OnHit/OnMiss 事件");
            OnSessionStarted?.Invoke(mode);
        }

        public void Tick(float deltaTime)
        {
            if (!_running) return;
            _mode.Tick(deltaTime);
            if (_mode.IsCompleted)
            {
                GameDebugger.Event("Session", $"模式 {_mode.GetType().Name} 报告 IsCompleted=true -> End()");
                End();
            }
        }

        public void End()
        {
            if (!_running)
            {
                GameDebugger.Trace("Session", "End() 在非运行态被调用，忽略", true);
                return;
            }
            _running = false;

            _shooting.OnHit -= OnShootingHit;
            _shooting.OnMiss -= OnShootingMiss;
            if (_throwables != null) _throwables.OnGrenadeKill -= OnGrenadeKill;

            _mode.End();
            _result = _mode.GetResult();
            _result.Timestamp = DateTime.UtcNow;

            // 细粒度瞄准指标（M3）：采集器聚合 → 内存结果 + 落盘记录双写；采集器缺席/无活跃帧 → 哨兵 -1
            var aim = _aimCollector != null ? _aimCollector.Collect() : AimMetricsSummary.Sentinel();
            _result.AvgAimSpeedDegPerSec = aim.AvgAimSpeedDegPerSec;
            _result.AimSmoothness01 = aim.AimSmoothness01;
            _result.PeakAimSpeedDegPerSec = aim.PeakAimSpeedDegPerSec;

            // 持久化
            var record = new Data.Models.SessionRecord
            {
                ModeId = _result.ModeId,
                Score = _result.Score.Score,
                Accuracy = _result.Score.Accuracy,
                AvgReactionMs = _result.Score.AvgReactionMs,
                TotalShots = _result.Score.TotalShots,
                Hits = _result.Score.Hits,
                MaxCombo = _result.Score.MaxCombo,
                Kills = _result.Score.Kills,
                WeaponId = _shooting.CurrentWeapon != null ? _shooting.CurrentWeapon.WeaponId : null,
                DurationSec = _result.DurationSec,
                AvgAimSpeedDegPerSec = aim.AvgAimSpeedDegPerSec,
                AimSmoothness01 = aim.AimSmoothness01,
                PeakAimSpeedDegPerSec = aim.PeakAimSpeedDegPerSec,
            };
            _repo.Add(record);
            GameDebugger.Section($"Session.End: mode={_result.ModeId} score={_result.Score.Score} hits={_result.Score.Hits}/{_result.Score.TotalShots} acc={( _result.Score.TotalShots > 0 ? (100f*_result.Score.Hits/_result.Score.TotalShots).ToString("F1"):"-")}% avgReaction={_result.Score.AvgReactionMs:F0}ms dur={_result.DurationSec:F1}s（已持久化）"
                + (aim.AvgAimSpeedDegPerSec >= 0f
                    ? $" aim={aim.AvgAimSpeedDegPerSec:F0}°/s smooth={aim.AimSmoothness01 * 100f:F0}% peak={aim.PeakAimSpeedDegPerSec:F0}°/s"
                    : " aim=无数据"));

            OnSessionEnded?.Invoke(_result);
        }

        private void OnShootingHit(HitResult hit)
        {
            if (!hit.IsHit || hit.Target == null)
            {
                GameDebugger.Warn("Session", $"OnShootingHit 收到但 IsHit={hit.IsHit} target={hit.Target?.name ?? "null"}，忽略");
                return;
            }
            // 命中物体可能是靶体的某个身体部件子物体：向上找 ITarget，并读 BodyPartMarker 精确判定部位
            var marker = hit.Target.GetComponent<BodyPartMarker>();
            var target = hit.Target.GetComponentInParent<ITarget>();
            if (target == null || !target.IsActive)
            {
                GameDebugger.Warn("Session", $"命中物体 '{hit.Target.name}' 无 ITarget 组件或已非激活(target={target != null}, active={target?.IsActive})，不计命中");
                return;
            }
            // 人质救援：命中无辜者 = 误伤。不扣血、不计命中/击杀，只计入射击分母并通知模式判负。
            if (target.Role == TargetRole.Civilian)
            {
                GameDebugger.Warn("Session", $"误伤无辜：'{hit.Target.name}'（role=Civilian）-> 通知模式判负（计入射击分母，不计命中）");
                _scoring.RegisterMiss();
                _mode?.NotifyCivilianHit();
                return;
            }
            // 2026-10-12：匕首/枪械命中分支输出——便于排查"打中了不掉血"。显示武器名+是否重击+基础伤害倍率。
            // 武器名取自 w.DisplayName，DamageMultiplier>1 即连击重击段。
            var w = _shooting.CurrentWeapon;
            string weaponTag = w != null ? w.DisplayName : "null";
            // DamageMultiplier>0 表示上层已带额外倍率（如近战重击段），否则按 1 处理（枪械路径恒为 1）
            // 2026-10-12：上提到这里，让 Trace 日志能直接用 mult（之前在声明前使用会 CS0841）。
            float mult = hit.DamageMultiplier > 0 ? hit.DamageMultiplier : 1f;
            // 霰弹枪多弹丸叠加：命中 N 颗则部位伤害 × N（非霰弹 PelletHits=0 → 按 1，无影响）
            int pellets = hit.PelletHits > 0 ? hit.PelletHits : 1;
            GameDebugger.Trace("Session",
                $"命中 {weaponTag} 段{mult:F2}x 弹丸{pellets} 物体={hit.Target.name} layer={LayerMask.LayerToName(hit.Target.layer)}",
                hasInput: false);

            // 由命中部位与武器配方，计算部位伤害（Core 不引用 Training，故在此回填）
            var zone = marker != null ? marker.Part : target.GetZone(hit.HitPoint);
            var dmg = ZoneDamage(zone) * mult * pellets;
            var enriched = hit;
            enriched.HitZone = zone;
            enriched.Damage = dmg;

            bool wasDead = target.IsDead;
            var effective = target.OnHit(enriched);
            GameDebugger.Event("Session", $"命中处理: target='{hit.Target.name}' zone={zone} dmg={dmg:F1} point={GameDebugger.Fmt(hit.HitPoint)} dist={hit.Distance:F2} -> effective={effective}（{(effective ? "RegisterHit" : "RegisterMiss：部位无效，计入射击分母")}）");
            if (effective) _scoring.RegisterHit(target, enriched);
            else _scoring.RegisterMiss(); // 命中靶但部位无效(如 ExposedUpperOnly 打中腿)：仍计入一次射击，避免统计分母漏计
            // 击杀计数：本次有效命中使靶由"存活"转为"死亡"(HP 归零)即记一次击杀。
            // OnHit 对已处于 _dying 的靶直接返回 false，wasDead 再做一层保险，避免连击/同帧多段重复计数。
            if (effective && !wasDead && target.IsDead) _scoring.RegisterKill();
        }

        // 5 部位伤害（基于武器配方）：头/胸走倍率；腹/臂/腿若有绝对覆盖值则用之，否则走倍率派生。
        // 绝对覆盖用于精确设定某部位单发伤害（如狙击枪腹50/臂30/腿40），避免 BaseDamage 改动影响其数值。
        private float ZoneDamage(BodyPart zone)
        {
            var w = _shooting.CurrentWeapon;
            if (w == null) return 0f;
            switch (zone)
            {
                case BodyPart.Head:    return w.BaseDamage * w.HeadMultiplier;
                case BodyPart.Chest:   return w.BaseDamage * w.TorsoMultiplier;
                case BodyPart.Abdomen: return w.AbdomenDamageOverride > 0f ? w.AbdomenDamageOverride : w.BaseDamage * w.TorsoMultiplier * 0.9f;
                case BodyPart.Arm:     return w.ArmDamageOverride > 0f ? w.ArmDamageOverride : w.BaseDamage * w.LimbMultiplier;
                case BodyPart.Leg:     return w.LegDamageOverride > 0f ? w.LegDamageOverride : w.BaseDamage * w.LimbMultiplier * 0.85f;
                default:               return w.BaseDamage;
            }
        }

        private void OnShootingMiss()
        {
            _scoring.RegisterMiss();
        }

        /// <summary>
        /// 手雷击杀入账。刻意不经过 RegisterHit：手雷不是"射击"，
        /// 塞进 TotalShots 会把命中率稀释成与枪法无关的口径（历史 PB 全部失真）。
        /// </summary>
        private void OnGrenadeKill(ITarget target)
        {
            _scoring.RegisterGrenadeKill();
            GameDebugger.Event("Session", $"手雷击杀：{target?.TargetId ?? "?"}（计入击杀，不计入命中率）");
        }
    }
}
