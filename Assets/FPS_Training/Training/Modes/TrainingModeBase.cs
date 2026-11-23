using System;
using FPS_Training.Data;
using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 训练模式基类（封装公共生命周期）
    /// </summary>
    public abstract class TrainingModeBase : ITrainingMode
    {
        protected ITargetSpawner Spawner;
        protected IScoringSystem Scoring;
        protected ITimeService Time;
        protected IFPSController Controller;
        protected TrainingModeConfig Config;
        protected TrainingEndRule EndRule;
        protected OutcomeState _outcome = OutcomeState.Completed;
        protected bool _playerDead;
        /// <summary>玩家主动结束（放弃）标记：置位后 Outcome 锁定为 Abandoned，不再被达标/超时覆盖</summary>
        protected bool _abandoned;
        protected bool Completed;

        public abstract string ModeId { get; }
        public abstract string DisplayName { get; }
        public bool IsCompleted => Completed;

        protected TrainingModeBase(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
        {
            Spawner = spawner;
            Scoring = scoring;
            Time = time;
            Controller = controller;
        }

        /// <summary>剩余可复活命数（Survival）：Initialize 时取自 EndRule.Lives，每次复活消耗一条</summary>
        protected int _livesRemaining;

        public virtual void Initialize(TrainingModeConfig config)
        {
            Config = config;
            EndRule = config.EndRule;
            // 跨局状态必须清零：否则上一局的 Killed/Abandoned/Victory/剩余命数 会残留进新一局（P1 修复）
            Completed = false;
            _playerDead = false;
            _abandoned = false;
            _livesRemaining = EndRule.Lives;
            _outcome = OutcomeState.Completed;
            var spawnCfg = new SpawnConfig
            {
                MaxActive = Mathf.Max(1, config.TargetCount),
                MinDistance = config.SpawnDistance * 0.5f,
                MaxDistance = config.SpawnDistance * 1.5f,
                MinSize = config.TargetSize * 0.5f,
                MaxSize = config.TargetSize * 1.5f,
                Speed = config.TargetSpeed
            };

            // 靶型档案：模式默认 + CustomParams 覆盖（behavior/hp）
            var profile = ModeProfile();
            if (config.CustomParams != null)
            {
                if (config.CustomParams.TryGetValue("behavior", out var b) && b is string bs)
                {
                    switch (bs)
                    {
                        case "moving": profile = TargetProfile.Moving; break;
                        case "fast": profile = TargetProfile.FastMoving; break;
                        case "peek": profile = TargetProfile.Peek; break;
                        // M1 镜像 / 反镜像：位移由玩家移动驱动（Target.MirrorUpdate 取玩家水平速度），
                        // 与"moving/fast"等自走行为互斥——一个档案只有一个 Behavior。
                        case "mirror": profile = TargetProfile.MirrorTarget; break;
                        case "antimirror": profile = TargetProfile.AntiMirrorTarget; break;
                        default: profile = TargetProfile.Static; break;
                    }
                }
                if (config.CustomParams.TryGetValue("hp", out var hp) && hp is float hpf && hpf > 0f)
                    profile.Hp = hpf;
            }
            spawnCfg.Profile = profile;

            // 生成扇形半角：场景可经 CustomParams["arc"] 覆盖（度）。未配置时保持 0，
            // 由 TargetSpawner.Configure 兜底为默认 70°，既有模式/场景行为不变。
            if (config.CustomParams != null && config.CustomParams.TryGetValue("arc", out var arcObj)
                && arcObj is float arcF && arcF > 0f)
                spawnCfg.SpawnArcHalfDeg = Mathf.Clamp(arcF, 10f, 180f);

            // 波浪补靶（2026-10-18 自测精度项）：场景经 CustomParams 配置补靶节奏/保底/投放额度。
            // respawnDelay>0 启用（杀后按间隔逐个补，场上消长可见；minAlive 保底防空场）；
            // deployQuota 限制本局投放总数（"打完额度即清场"）。未配置时全 0 = 旧行为（击杀即补满）。
            if (config.CustomParams != null)
            {
                if (config.CustomParams.TryGetValue("respawnDelay", out var rd) && rd is float rdf && rdf > 0f)
                    spawnCfg.RespawnDelaySec = rdf;
                if (config.CustomParams.TryGetValue("minAlive", out var ma) && ma is float maf && maf > 0f)
                    spawnCfg.MinAlive = Mathf.FloorToInt(maf);
                if (config.CustomParams.TryGetValue("deployQuota", out var dq) && dq is float dqf && dqf > 0f)
                    spawnCfg.DeployQuota = Mathf.FloorToInt(dqf);
            }

            ApplyCustomSpawnConfig(ref spawnCfg, config);
            Spawner.Configure(spawnCfg);
        }

        /// <summary>模式默认靶型（静态/移动/快速/探头），子类可覆写</summary>
        protected virtual TargetProfile ModeProfile() => TargetProfile.Static;

        public virtual void Start()
        {
            Scoring.Reset();
            Time.StartTimer();
            Spawner.DespawnAll();
            OnModeStart();
        }

        /// <summary>是否每帧维持活跃靶数到 MaxActive（击杀即补）。默认开启；Flick 等自带计时补靶逻辑的模式可覆写为 false。</summary>
        protected virtual bool MaintainSpawnedTargets => true;

        /// <summary>
        /// 模式是否自带完整生成节奏（含"场上允许暂时无靶"的空档期）。默认 false。
        /// 反应靶这类"瞬现→超时消失→间隔重现"的模式必须覆写为 true：C12 保底"Goal+空场立即补"
        /// 会在模式首发冷却（0.5s）前抢跑生成占坑，并把超时消失后刻意留出的空档也填掉——
        /// 2026-10-18 实锤：开局 0.2s 保底生成 1 个静态靶占满 MaxActive=1，模式的 SpawnNext
        /// 从此被静默拒绝，而超时消失逻辑只认模式自己持有的 _current → 保底靶永久蹲守，
        /// 90s 仅生成 1~4 个靶、反应时被蹲守时长污染（"90s 只杀 2/30、反应分恒 0、
        /// 自测第一关看不到假人"的真正根因；此前归因于 70° 扇形只治了标）。
        /// </summary>
        protected virtual bool SelfManagedSpawnCycle => false;

        /// <summary>本局总靶额上限（0 = 无限制）；配额制模式（flick）覆写，供 HUD"剩余 活靶/配额"显示</summary>
        public virtual int TotalQuota => 0;

        /// <summary>HUD「剩余」分子：默认 -1 表示回退到 spawner.ActiveCount（瞬时活靶）；
        /// 自管节奏且按"已投放"口径计的模式（如 Flick）覆写为已投放数（2026-10-20 F1）</summary>
        public virtual int DisplayDeployedCount => -1;

        /// <summary>
        /// Survival（无限时、按命数结算）且未显式配置 <c>TimeLimit</c>：
        /// 计时不可被 <c>Time.CheckEnd</c> 冻结——软上限 <c>SoftCapSec</c> 是它唯一的自然结束条件，
        /// 一旦计时在 Config.DurationSec 处停摆，软上限就永远到不了。
        /// </summary>
        private bool IsSurvivalWithoutTimeLimit()
            => EndRule.Type == TrainingEndType.Survival && EndRule.TimeLimit <= 0f;

        public virtual void Tick(float deltaTime)
        {
            Time.Tick(deltaTime);
            var limit = EndRule.TimeLimit > 0f ? EndRule.TimeLimit : Config.DurationSec;
            // Survival（无限时、按命数结算）：CheckEnd 会在 limit（=Config.DurationSec）处把计时彻底停摆，
            // 之后 ElapsedSeconds 永久冻结 —— 而软上限 SoftCapSec 是本模式唯一的自然结束条件，
            // 冻结后再也到不了，表现为"生存局除阵亡外永不结束、HUD 计时到点后卡死不动"。
            // 软上限本身就是 Survival 的时限，故这里跳过 CheckEnd，让计时持续推进到软上限。
            if (!IsSurvivalWithoutTimeLimit())
                Time.CheckEnd(limit);
            EvaluateEndRule();
            if (Completed) return;
            OnModeTick(deltaTime);
            if (MaintainSpawnedTargets) Spawner.MaintainTargetCount();
            // C12 补靶保障：Goal 类目标若套在自带节奏、关闭"维持满场"的模式上（如 Flick），
            // 靶全灭且未达标时会无靶可打。此处只作保底——仅当场上无靶才补，不改动模式自身的出现节奏。
            // 2026-10-18：自管节奏模式（反应靶，SelfManagedSpawnCycle）豁免——保底会把瞬现空档
            // 填成永久蹲守靶并占死 MaxActive，整局瞬现循环失效（详见 SelfManagedSpawnCycle 注释）；
            // 此类模式的空场由模式自身冷却循环接管（SpawnOne 失败后 0.3s 重试，自兜底）。
            else if (!SelfManagedSpawnCycle && EndRule.Type == TrainingEndType.Goal && Spawner.ActiveCount <= 0) Spawner.MaintainTargetCount();
        }

        public virtual void End()
        {
            Spawner.DespawnAll();
            Time.StopTimer();
        }

        public virtual TrainingSessionResult GetResult()
        {
            var score = Scoring.GetScore();
            if (Time.ElapsedSeconds > 0f) score.Kps = score.Kills / Time.ElapsedSeconds;
            return new TrainingSessionResult
            {
                ModeId = ModeId,
                Score = score,
                DurationSec = Time.ElapsedSeconds,
                OutcomeState = _outcome
            };
        }

        /// <summary>玩家阵亡通知（由 TrainingFlowController 在死亡缓冲前调用）。仅置标记，不立即结束，
        /// 保留 1.8s 死亡缓冲，由 TrainingFlowController.End 触发结算。</summary>
        public virtual void NotifyPlayerDeath()
        {
            _playerDead = true;
        }

        /// <summary>玩家主动结束/放弃（C9）：仅置标记，由调用方 End() 弹结算。</summary>
        public virtual void NotifyAbandon()
        {
            _abandoned = true;
            _outcome = OutcomeState.Abandoned;
        }

        public int LivesRemaining => _livesRemaining;

        /// <summary>
        /// B7 命数/复活：仅 Survival 类且仍有剩余命数时消耗一条命并返回 true（调用方据此复活、继续本局）。
        /// 命数耗尽 / 非 Survival 返回 false —— 调用方走死亡缓冲后结算（Killed / Defeat）。
        /// </summary>
        public virtual bool TryConsumeRevive()
        {
            if (EndRule.Type != TrainingEndType.Survival) return false;
            if (_livesRemaining <= 0) return false;
            _livesRemaining--;
            Debug.Log($"[FPS_Training][Mode] 复活：消耗一条命，剩余 {_livesRemaining}");
            return true;
        }

        /// <summary>误伤无辜者通知：基类空实现（普通模式没有无辜者）。人质救援模式覆写为判负。</summary>
        public virtual void NotifyCivilianHit() { }

        /// <summary>
        /// Goal 类目标的进度提示文本（供 HUD 实时显示"目标 击杀 12/30"）；非 Goal 类返回空串。
        /// ReactionUnder 是"越低越好"，故显示为 当前/≤阈值。
        /// </summary>
        public virtual string GoalProgressText()
        {
            if (EndRule.Type != TrainingEndType.Goal) return string.Empty;
            var s = Scoring.GetScore();
            switch (EndRule.GoalKind)
            {
                case GoalKind.Kills:      return Localization.Tr("目标 击杀 {0}/{1:F0}", s.Kills, EndRule.GoalValue);
                case GoalKind.TimedKills: return Localization.Tr("目标 限时击杀 {0}/{1:F0}", s.Kills, EndRule.GoalValue);
                case GoalKind.Accuracy:   return Localization.Tr("目标 命中率 {0:F0}% / {1:F0}%", s.Accuracy * 100f, EndRule.GoalValue * 100f);
                case GoalKind.Combo:      return Localization.Tr("目标 连击 {0}/{1:F0}", s.MaxCombo, EndRule.GoalValue);
                case GoalKind.ReactionUnder:
                    return s.AvgReactionMs > 0f
                        ? Localization.Tr("目标 反应 {0:F0}ms / ≤{1:F0}ms", s.AvgReactionMs, EndRule.GoalValue)
                        : Localization.Tr("目标 反应 ≤{0:F0}ms", EndRule.GoalValue);
            }
            return string.Empty;
        }

        /// <summary>按 EndRule 统一检测结束条件（达标/超时/软上限/被击杀）。同帧达标优先于超时（C11）。</summary>
        protected virtual void EvaluateEndRule()
        {
            if (_abandoned) return;   // 玩家已主动结束：Outcome 锁定 Abandoned，不再被达标/超时覆盖
            if (_playerDead)
            {
                // 保留死亡缓冲：不立即 Completed，由 TrainingFlowController.End 触发结算
                _outcome = (EndRule.Type == TrainingEndType.Survival) ? OutcomeState.Killed : OutcomeState.Defeat;
                return;
            }
            var limit = EndRule.TimeLimit > 0f ? EndRule.TimeLimit : Config.DurationSec;
            var score = Scoring.GetScore();
            if (EndRule.Type == TrainingEndType.Goal)
            {
                bool goalMet = false;
                switch (EndRule.GoalKind)
                {
                    case GoalKind.Kills: goalMet = score.Kills >= EndRule.GoalValue; break;
                    case GoalKind.Accuracy: goalMet = score.Accuracy >= EndRule.GoalValue; break;
                    case GoalKind.Combo: goalMet = score.MaxCombo >= EndRule.GoalValue; break;
                    case GoalKind.ReactionUnder: goalMet = score.AvgReactionMs > 0f && score.AvgReactionMs <= EndRule.GoalValue; break;
                    case GoalKind.TimedKills: goalMet = score.Kills >= EndRule.GoalValue; break;
                }
                if (goalMet) { _outcome = OutcomeState.Victory; Completed = true; return; }
                if (Time.ElapsedSeconds >= limit) { _outcome = OutcomeState.Defeat; Completed = true; return; }
            }
            else if (EndRule.Type == TrainingEndType.Survival)
            {
                if (EndRule.SoftCapSec > 0f && Time.ElapsedSeconds >= EndRule.SoftCapSec) { _outcome = OutcomeState.Completed; Completed = true; return; }
                // 兜底：显式配了 TimeLimit 的 Survival（罕见但合法）也要能结束。
                // 该情况下 CheckEnd 已在 limit 处冻结计时，此处 >= 判定在同一帧即成立。
                if (EndRule.TimeLimit > 0f && Time.ElapsedSeconds >= EndRule.TimeLimit) { _outcome = OutcomeState.Completed; Completed = true; return; }
            }
            else // Timed
            {
                if (Time.ElapsedSeconds >= limit) { _outcome = OutcomeState.Completed; Completed = true; return; }
            }
        }

        protected virtual void ApplyCustomSpawnConfig(ref SpawnConfig spawnCfg, TrainingModeConfig config) { }
        protected virtual void OnModeStart() { }
        protected virtual void OnModeTick(float deltaTime) { }

        protected Vector3 GetSpawnOrigin()
        {
            return Controller != null ? Controller.CameraTransform.position : Vector3.zero;
        }
    }
}
