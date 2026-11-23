using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Debugging;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 拯救人质（战术识别训练）。
    /// 场上同时布置「匪徒」与「无辜者（人质/平民）」：
    /// · 匪徒带醒目标记色，但标记会**阶段性消失**——隐藏期与无辜者同色，只能靠行为/记忆分辨；
    /// · 匪徒是攻击型，发现玩家会转向并开火（先手压制），且会随机游走移动（2026-10-20）；
    /// · 无论标记是否处于隐藏期，匪徒一旦扣火立即强制变红（开火即暴露）；
    /// · 部分匪徒会劫持人质：贴身站在无辜者身侧，用其身体当肉盾遮挡；
    /// · 胜负：时限内击杀全部匪徒且零误伤 = 胜利；误伤无辜 / 超时未清剿 / 被匪徒击杀 = 失败。
    ///
    /// 数量口径（无需额外配置）：匪徒数 = EndRule.GoalValue（Goal/Kills，胜利即"击杀 N 个"），
    /// 无辜者数 = TargetCount − 匪徒数。
    /// </summary>
    public class HostageRescueMode : TrainingModeBase
    {
        public override string ModeId => "hostage";
        public override string DisplayName => "拯救人质";

        // —— 标记节奏（秒）：可见（醒目红）→ 隐藏（与无辜者同色）循环 ——
        public const float MarkVisibleSeconds = 4.5f;
        public const float MarkHiddenSeconds = 3.0f;
        /// <summary>误伤容错次数：0 = 误伤一次即判负（默认最严格）。想宽松就调大。</summary>
        public const int FriendlyFireTolerance = 0;
        /// <summary>劫持者数量 = 匪徒数 / 此除数（至少 1）。</summary>
        private const int ShieldDivisor = 2;
        /// <summary>贴身间距（米）：匪徒站在人质侧方这个距离。</summary>
        private const float ShieldOffset = 0.65f;

        private static readonly Color TerroristMarkColor = new Color(0.95f, 0.22f, 0.18f);   // 标记色：醒目红
        private static readonly Color CivilianColor = new Color(0.42f, 0.62f, 0.95f);        // 无辜者色：浅蓝

        private readonly List<ITarget> _terrorists = new List<ITarget>();
        private readonly List<float> _markTimers = new List<float>();
        private readonly List<bool> _markVisible = new List<bool>();
        private readonly List<ITarget> _shields = new List<ITarget>();       // 劫持者（贴身人质）
        private readonly List<ITarget> _hostages = new List<ITarget>();      // 被劫持的人质
        private int _terroristTotal = 3;
        private int _civilianTotal = 6;
        private int _civilianHits;

        public HostageRescueMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        public override void Initialize(TrainingModeConfig config)
        {
            base.Initialize(config);
            // 匪徒数取胜利目标阈值；无辜者占场上其余靶位
            _terroristTotal = Mathf.Max(1, Mathf.RoundToInt(EndRule.GoalValue > 0f ? EndRule.GoalValue : 3f));
            _civilianTotal = Mathf.Max(1, config.TargetCount - _terroristTotal);
            _civilianHits = 0;
        }

        /// <summary>一次性布置：击杀不补靶（匪徒打完即达成，补靶会让"清剿"永远结束不了）。</summary>
        protected override bool MaintainSpawnedTargets => false;

        protected override void OnModeStart()
        {
            _terrorists.Clear();
            _markTimers.Clear();
            _markVisible.Clear();
            _shields.Clear();
            _hostages.Clear();
            _civilianHits = 0;

            int maxActive = Mathf.Max(2, _terroristTotal + _civilianTotal);
            float minD = Config.SpawnDistance * 0.5f;
            float maxD = Config.SpawnDistance * 1.5f;

            // ① 无辜者：站/蹲混编、原地不动（人群感），浅蓝色
            Spawner.Configure(new SpawnConfig
            {
                MaxActive = maxActive,
                MinDistance = minD,
                MaxDistance = maxD,
                MinSize = Config.TargetSize * 0.9f,
                MaxSize = Config.TargetSize * 1.1f,
                Speed = 0f,
                ProfilePool = new List<TargetProfile> { TargetProfile.Static, TargetProfile.Crouching },
                Role = TargetRole.Civilian
            });
            var civilians = new List<ITarget>();
            for (int i = 0; i < _civilianTotal; i++)
            {
                var c = Spawner.SpawnNext();
                if (c == null) break;
                c.SetColor(CivilianColor);
                civilians.Add(c);
            }

            // ② 匪徒：攻击型（会转向玩家并开火），带醒目标记色；
            // 2026-10-20 起可移动（AggressorMover 边游走边开火，2.5 m/s 慢于玩家步行 5），
            // 劫持贴身者在 ③ 换回站桩 Aggressor（贴身位置由 UpdateShields 每帧锁定，不参与游走）。
            Spawner.Configure(new SpawnConfig
            {
                MaxActive = maxActive,
                MinDistance = minD,
                MaxDistance = maxD,
                MinSize = Config.TargetSize * 0.9f,
                MaxSize = Config.TargetSize * 1.1f,
                Speed = 2.5f,
                Profile = TargetProfile.AggressorMover,
                Role = TargetRole.Enemy
            });
            for (int i = 0; i < _terroristTotal; i++)
            {
                var t = Spawner.SpawnNext();
                if (t == null) break;
                t.SetColor(TerroristMarkColor);
                _terrorists.Add(t);
                // 错峰：各匪徒的标记节奏不同步，否则整场一起亮一起暗（等于没增加难度）
                _markTimers.Add(MarkVisibleSeconds * UnityEngine.Random.Range(0.35f, 1f));
                _markVisible.Add(true);
                // 开火即暴露：标记隐藏期（浅蓝）的匪徒一旦扣火立即强制变红（对象池复用先退订防重复）
                t.OnTargetFired -= OnTerroristFired;
                t.OnTargetFired += OnTerroristFired;
            }

            // D6（2026-10-21）：生成失败（对象池耗尽 / 场地找不到合法落点）时原来的 `break` 是静默的，
            // 而胜利判据是 Kills >= EndRule.GoalValue（= 计划匪徒数）——玩家清完全场也永远达不了标，
            // 表现为"打死最后一个匪徒却不肯结算"。这里按实际生成数回写 GoalValue 并显式告警。
            if (_terrorists.Count < _terroristTotal)
            {
                GameDebugger.Warn("Mode", $"[拯救人质] 匪徒生成不足：计划 {_terroristTotal} 实际 {_terrorists.Count}"
                    + " -> 已把胜利判据 GoalValue 修正为实际生成数（否则清完全场也无法达标）");
                EndRule.GoalValue = Mathf.Max(1f, _terrorists.Count);
            }

            // ③ 劫持：前 N 个匪徒贴身到人质身侧，人质即成为挡在玩家与匪徒之间的肉盾。
            // 贴身者换回站桩 Aggressor：UpdateShields 每帧把它拉回人质侧方，与游走位移天然互斥。
            int shieldCount = Mathf.Max(1, _terroristTotal / ShieldDivisor);
            for (int i = 0; i < shieldCount && i < _terrorists.Count && civilians.Count > 0; i++)
            {
                _terrorists[i].SetProfile(TargetProfile.Aggressor);
                _shields.Add(_terrorists[i]);
                _hostages.Add(civilians[i % civilians.Count]);
            }

            GameDebugger.Section($"[拯救人质] 布置完成: 匪徒={_terrorists.Count}/{_terroristTotal} 无辜者={civilians.Count} "
                + $"劫持贴身={_shields.Count} | 标记节奏 可见{MarkVisibleSeconds}s → 隐藏{MarkHiddenSeconds}s | 误伤容错={FriendlyFireTolerance}");
        }

        protected override void OnModeTick(float deltaTime)
        {
            UpdateMarks(deltaTime);
            UpdateShields();
        }

        /// <summary>开火即暴露（2026-10-20）：标记隐藏期（浅蓝）的匪徒一旦扣火立即强制变红，
        /// 并把计时重置回完整可见期——「蓝色身份不允许开火」，曳光从哪来红标就在哪。</summary>
        private void OnTerroristFired(ITarget t)
        {
            int i = _terrorists.IndexOf(t);
            if (i < 0 || !t.IsActive) return;   // 已死亡移除的靶（残余事件）不处理
            if (!_markVisible[i])
            {
                _markVisible[i] = true;
                GameDebugger.Trace("Hostage", "隐藏期匪徒开火 → 标记强制可见（开火即暴露）", true);
            }
            _markTimers[i] = MarkVisibleSeconds;
            t.SetColor(TerroristMarkColor);
        }

        /// <summary>标记周期：可见（醒目红）⇄ 隐藏（与无辜者同色）。</summary>
        private void UpdateMarks(float dt)
        {
            for (int i = _terrorists.Count - 1; i >= 0; i--)
            {
                var t = _terrorists[i];
                if (t == null || !t.IsActive)   // 已被击杀：从标记管理中移除
                {
                    if (t != null) t.OnTargetFired -= OnTerroristFired;   // 对象池复用前退订
                    _terrorists.RemoveAt(i);
                    _markTimers.RemoveAt(i);
                    _markVisible.RemoveAt(i);
                    continue;
                }
                _markTimers[i] -= dt;
                if (_markTimers[i] > 0f) continue;
                bool wasVisible = _markVisible[i];
                _markVisible[i] = !wasVisible;
                _markTimers[i] = wasVisible ? MarkHiddenSeconds : MarkVisibleSeconds;
                t.SetColor(_markVisible[i] ? TerroristMarkColor : CivilianColor);
                GameDebugger.Trace("Hostage", $"匪徒标记 -> {(_markVisible[i] ? "可见" : "隐藏")}（{_markTimers[i]:F1}s）", true);
            }
        }

        /// <summary>劫持贴身：每帧把劫持者拉回人质侧方（垂直于"人质→玩家"连线），
        /// 既不与人质重叠，又让人质挡住玩家正面视线。
        /// 劫持者开局已换回站桩 Aggressor（FireOnTheMove=false 不参与游走），瞬移不会被位移逻辑覆盖。</summary>
        private void UpdateShields()
        {
            if (_shields.Count == 0) return;
            var eye = GetSpawnOrigin();
            for (int i = _shields.Count - 1; i >= 0; i--)
            {
                var t = _shields[i];
                var h = _hostages[i];
                if (t == null || !t.IsActive || h == null || !h.IsActive)
                {
                    _shields.RemoveAt(i);
                    _hostages.RemoveAt(i);
                    continue;
                }
                var anchor = h.Position;
                var toEye = eye - anchor;
                toEye.y = 0f;
                var side = Vector3.Cross(Vector3.up,
                    toEye.sqrMagnitude > 1e-6f ? toEye.normalized : Vector3.forward).normalized;
                var want = anchor + side * ShieldOffset;
                want.y = t.Position.y;
                if ((t.Position - want).sqrMagnitude > 0.01f) t.SetPosition(want);
            }
        }

        /// <summary>局末清理：退订所有匪徒的开火事件（对象池复用同一 Target 实例，
        /// 残留订阅会把下一局的无关开火喂给已废弃的本模式实例）。</summary>
        public override void End()
        {
            for (int i = 0; i < _terrorists.Count; i++)
            {
                if (_terrorists[i] != null) _terrorists[i].OnTargetFired -= OnTerroristFired;
            }
            _terrorists.Clear();
            _markTimers.Clear();
            _markVisible.Clear();
            base.End();
        }

        /// <summary>误伤无辜：超容错即判负（置 Completed 后由会话走常规结算）。</summary>
        public override void NotifyCivilianHit()
        {
            _civilianHits++;
            GameDebugger.Warn("Hostage", $"误伤无辜 #{_civilianHits}（容错 {FriendlyFireTolerance}）");
            if (_civilianHits > FriendlyFireTolerance)
            {
                _outcome = OutcomeState.Defeat;
                Completed = true;
            }
        }

        /// <summary>误伤优先：一旦判负就不再被"击杀达标"覆盖（避免同帧既达标又误伤时判成胜利）。</summary>
        protected override void EvaluateEndRule()
        {
            if (_civilianHits > FriendlyFireTolerance)
            {
                _outcome = OutcomeState.Defeat;
                Completed = true;
                return;
            }
            base.EvaluateEndRule();
        }
    }
}
