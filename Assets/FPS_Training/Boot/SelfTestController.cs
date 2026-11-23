using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Debugging;
using FPS_Training.Features.Assessment;
using FPS_Training.Training.Scoring;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 标准化自测流程控制器（"体检"）：依次跑完**六个测试项目**——反应 → 精度 → 稳定 → 连击 → 效率 → 综合，
    /// 六个维度各设一项；每项目固定 3 轮、每轮打满 30 杀进下一轮（靶额制，非计时，另有 90s 超时兜底防挂机），
    /// 三轮原始值取平均作为该项目的维度明细，六项跑完汇总六维分数并存档。
    ///
    /// 为什么必须"标准化"：训练记录（SessionRecord）是逐局流水，模式/难度/时长都不同，
    /// 把它们混在一起平均出来的分数不可比、不可解释。只有**每次同题**，
    /// "这次 vs 上次 vs 最佳"才有意义——这也是本页区别于成绩统计页的根本。
    ///
    /// 各项目测法（原始明细，三轮平均；分数换算统一在 <see cref="ApplyScores"/>）：
    ///  反应 = reflex 瞬现靶（1 同场，停留窗 1.2s）→ 平均反应耗时 ms；
    ///  精度 = static 小靶（0.6m@16m，10 同场）→ 平均命中率；
    ///  稳定 = track 直线跟枪（4 速，6 同场）→ 每轮 5s 窗口命中率标准差的平均（波动越小越稳）；
    ///  连击 = track 变体（5 速 4 同场，更快更少逼连续转火）→ 平均最高连击（连续命中不脱靶）；
    ///  效率 = comprehensive 综合战术标准参数（16 同场）→ 平均每秒击杀 KPS；
    ///  综合 = comprehensive 变体（更多更快更远）→ 平均"命中 50% + 效率 50%"战术分（0~100 已归一）。
    ///
    /// HUD"剩余"在自测局显示为 5/10（30_1）：活靶数/场上最大同场（该项目第 1 轮、每轮 30 靶），
    /// 见 <see cref="CurrentMaxTargets"/> 与 <see cref="RoundTag"/>；仅自测局生效，普通训练局维持原显示。
    ///
    /// 归属说明：放在 Boot 而非 Features——它需要编排训练流程（<see cref="TrainingFlowController"/>），
    /// 而程序集依赖方向是 Boot → Features，Features 不能反向引用 Boot。
    /// </summary>
    public class SelfTestController
    {
        /// <summary>每轮靶额：打满 30 杀进下一轮（靶额制，非计时）。</summary>
        public const int TargetsPerRound = 30;
        /// <summary>每项目轮数：三轮原始值取平均作为该项目维度明细。</summary>
        public const int RoundsPerItem = 3;
        /// <summary>每轮时间上限（秒）：靶额制的兜底——超时按未达标结算并照常进入下一轮，防止挂机卡死整场。</summary>
        public const float RoundTimeCapSec = 90f;
        /// <summary>稳定项窗口采样时长（秒）：每 5s 采一次区间命中率，轮末取标准差。</summary>
        public const float SampleWindowSec = 5f;

        private const int ItemReaction = 0;
        private const int ItemAccuracy = 1;
        private const int ItemStability = 2;
        private const int ItemCombo = 3;
        private const int ItemEfficiency = 4;
        private const int ItemTactic = 5;
        private const int ItemCount = 6;

        // 六项目的模式映射（场景库 SceneProp 同源 modeId）与项目名（均为现成本地化 key）
        private static readonly string[] ItemModeIds = { "reflex", "static", "track", "track", "comprehensive", "comprehensive" };
        private static readonly string[] ItemNames = { "反应", "精度", "稳定", "连击", "效率", "综合" };

        private readonly IServiceRegistry _registry;
        private readonly ISelfTestRepository _repo;
        private readonly IScoringSystem _scoring;
        private TrainingFlowController _flow;

        private bool _running;
        private int _item;        // 当前项目 0~5
        private int _round;       // 项目内第几轮 0~2
        private float _sampleTimer;
        private int _lastHits;
        private int _lastShots;
        private readonly List<float> _windowAcc = new List<float>();
        /// <summary>各项目三轮原始值求和（Finish 时除以轮数得明细均值）</summary>
        private readonly float[] _itemSums = new float[ItemCount];
        private string _roundTag = "30_1";
        // —— 中断落盘（2026-10-18）：已完成轮次折算部分成绩，退出/覆盖不再白跑 ——
        /// <summary>整场已完成轮数（0~18）：部分成绩的折算依据</summary>
        private int _completedRounds;
        /// <summary>各项目已完成轮数：部分成绩按项目除以各自完成轮数（未开始项目明细记 0）</summary>
        private readonly int[] _itemRoundsDone = new int[ItemCount];
        /// <summary>当前轮的会话是否由本控制器启动且尚未采集：防"覆盖开局/退出强停旧会话"的
        /// OnSessionEnded 把旧会话残留采集进新轮（Start()/QuitToMenu 路径的污染源）</summary>
        private bool _roundActive;

        /// <summary>整轮自测完成（已存档），参数为本次记录。</summary>
        public event Action<SelfTestRecord> OnCompleted;
        /// <summary>某项目开始（1 基项目号 + 项目名），供 UI 提示进度。</summary>
        public event Action<int, string> OnStageStarted;

        public bool IsRunning => _running;

        /// <summary>
        /// 自测 HUD"剩余"用的当前项目场上最大同场靶数（如 reflex=1、static=10）。
        /// 自测局的剩余显示为 活靶/该值（30_N）；普通训练局走 TotalQuota 不受影响。
        /// </summary>
        public int CurrentMaxTargets { get; private set; } = 1;

        /// <summary>自测 HUD"剩余"用的轮次标签（如 "30_1"=该项目第 1 轮、每轮 30 靶；30_2/30_3 为第二/三轮）。</summary>
        public string RoundTag => _roundTag;

        public SelfTestController(IServiceRegistry registry, ISelfTestRepository repo, IScoringSystem scoring)
        {
            _registry = registry;
            _repo = repo;
            _scoring = scoring;
            var session = registry != null ? registry.Resolve<ITrainingSession>() : null;
            if (session != null) session.OnSessionEnded += OnSessionEnded;
        }

        /// <summary>晚绑定训练流程控制器（它在 GameBootstrap 里创建，晚于服务注册）。</summary>
        public void Init(TrainingFlowController flow) => _flow = flow;

        /// <summary>开始一轮标准化自测（六项目 × 每项目 3 轮 × 每轮 30 靶）。</summary>
        public void Start()
        {
            if (_flow == null)
            {
                GameDebugger.Error("SelfTest", "Start 被拦截：TrainingFlowController 未注入");
                return;
            }
            // 覆盖开局（上一场还在跑又点"开始自测"）：先把上一场按中断收尾（部分成绩落盘），
            // 否则旧状态被清零、旧会话被强停触发的 OnSessionEnded 也没了归属（2026-10-18）
            if (_running) Abort();
            _running = true;
            _item = 0;
            _round = 0;
            _completedRounds = 0;
            _roundActive = false;
            for (int i = 0; i < _itemSums.Length; i++) { _itemSums[i] = 0f; _itemRoundsDone[i] = 0; }
            // 项目/轮间会话结束不弹结算：整轮跑完才回成绩页
            _flow.SuppressResultExternal = true;
            GameDebugger.Section($"[自测] 开始标准化自测：{ItemCount} 项（反应→精度→稳定→连击→效率→综合）× {RoundsPerItem} 轮 × 每轮 {TargetsPerRound} 靶（{RoundTimeCapSec:F0}s 超时兜底）");
            StartRound();
        }

        /// <summary>组装当前项目当前轮的场景：统一"打满 30 杀"目标制 + 90s 时限兜底，其余参数按项目定题。</summary>
        private TrainingScenario BuildScenario(int item, int round)
        {
            var sc = new TrainingScenario
            {
                ModeId = ItemModeIds[item],
                DisplayName = Localization.Tr("自测·{0}（第{1}/{2}轮）", Localization.Tr(ItemNames[item]), round + 1, RoundsPerItem),
                Category = ScenarioCategory.Click,
                Difficulty = 3,
                Author = "FPS_Training Tool",
                // 靶额结束：Goal/Kills/30 达标即进下一轮（Victory）；90s 超时兜底强制结算（未达标也照常采集进下一轮）
                EndType = "Goal",
                GoalKind = "Kills",
                GoalValue = TargetsPerRound,
                TimeLimit = RoundTimeCapSec,
                DurationSec = RoundTimeCapSec
            };
            // 各项目定题（同场靶数即 HUD"剩余 x/N"的分母 N）：
            switch (item)
            {
                case ItemReaction:      // 反应：瞬现靶，1 同场，停留窗 1.2s（与反应锚点 1200ms 同源）；
                                        // 扇形收窄 45°（2026-10-18）：默认 70° 约 1/3 靶在屏外，1.2s 窗口内
                                        // 来不及找（与场景库 reflex 关卡 45° 同源），首轮曾 90s 只杀 2/30
                    sc.TargetCount = 1;
                    sc.TargetSize = 0.8f;
                    sc.SpawnDistance = 16;
                    sc.ReflexWindowSec = 1.2f;
                    sc.SpawnArcHalfDeg = 45f;
                    break;
                case ItemAccuracy:      // 精度：0.6m 小靶@16m、10 同场（2026-10-18 换小靶增加区分度）；
                                        // 波浪补靶——杀后约 2.5s 才补回 1 个（±20% 抖动），场上 10→8→6 消长可见；
                                        // 场上 ≤5 个立即快速补（始终有靶可打）；本轮总投放 30 个（初始 10+补 20），
                                        // 第 30 杀达成时场上恰好清空、回合结束（"打完额度即清场"）
                    sc.TargetCount = 10;
                    sc.TargetSize = 0.6f;
                    sc.SpawnDistance = 16;
                    sc.RespawnDelaySec = 2.5f;
                    sc.MinAlive = 5;
                    sc.DeployQuota = TargetsPerRound;
                    break;
                case ItemStability:     // 稳定：直线跟枪 4 速、6 同场
                    sc.TargetCount = 6;
                    sc.TargetSpeed = 4f;
                    sc.TargetSize = 1f;
                    sc.SpawnDistance = 16;
                    break;
                case ItemCombo:         // 连击：跟枪变体——更快更少（4 靶 5 速），逼连续转火不脱靶
                    sc.TargetCount = 4;
                    sc.TargetSpeed = 5f;
                    sc.TargetSize = 1.2f;
                    sc.SpawnDistance = 18;
                    break;
                case ItemEfficiency:    // 效率：综合战术标准参数（16 同场，KPS 口径）
                    sc.TargetCount = 16;
                    sc.TargetSpeed = 5f;
                    sc.TargetSize = 0.7f;
                    sc.SpawnDistance = 26;
                    break;
                case ItemTactic:        // 综合：综合战术变体——更多更快更远，与效率项拉开题面
                    sc.TargetCount = 24;
                    sc.TargetSpeed = 7f;
                    sc.TargetSize = 0.6f;
                    sc.SpawnDistance = 28;
                    break;
            }
            return sc;
        }

        private void StartRound()
        {
            var sc = BuildScenario(_item, _round);
            CurrentMaxTargets = Mathf.Max(1, sc.TargetCount);
            _roundTag = $"30_{_round + 1}";
            ResetSampling();
            OnStageStarted?.Invoke(_item + 1, ItemNames[_item]);
            _flow.StartTraining(sc);
            // StartTraining 内部若强停旧会话（覆盖开局），其 OnSessionEnded 在此行之前到达——
            // _roundActive 仍为 false 被守卫拦截，不会把旧会话残留采进新轮（2026-10-18）
            _roundActive = true;
        }

        private void ResetSampling()
        {
            _sampleTimer = SampleWindowSec;
            _windowAcc.Clear();   // 稳定项逐轮清空：std 只算当前轮窗口，三轮各自算 std 再平均
            var s = _scoring != null ? _scoring.GetScore() : default;
            _lastHits = s.Hits;
            _lastShots = s.TotalShots;
        }

        /// <summary>每帧由 TrainingLoopController 驱动：稳定项目按窗口采样区间命中率。</summary>
        public void TickSelfTest(float deltaTime)
        {
            if (!_running || _item != ItemStability) return;
            _sampleTimer -= deltaTime;
            if (_sampleTimer > 0f) return;
            _sampleTimer += SampleWindowSec;
            SampleWindow(false);
        }

        private void SampleWindow(bool finalWindow)
        {
            if (_scoring == null) return;
            var s = _scoring.GetScore();
            int dHits = s.Hits - _lastHits;
            int dShots = s.TotalShots - _lastShots;
            _lastHits = s.Hits;
            _lastShots = s.TotalShots;
            // 该窗口没开枪：不记入（否则"没打"会被当成 0% 命中，把波动算大）
            if (dShots <= 0) return;
            _windowAcc.Add(Mathf.Clamp01((float)dHits / dShots));
            if (!finalWindow)
                GameDebugger.Trace("SelfTest", $"稳定项窗口采样：{dHits}/{dShots}（累计窗口 {_windowAcc.Count}）", true);
        }

        /// <summary>会话结束 = 本轮结束：采集该轮原始明细，进下一轮 / 下一项目 / 收尾。</summary>
        private void OnSessionEnded(TrainingSessionResult result)
        {
            // 双重守卫：未在自测中（退出已 Abort）或当前轮会话非本控制器启动（覆盖开局强停的旧会话）
            // 一律跳过——否则退出路径会把残轮采进部分成绩、覆盖路径会把旧局采进新轮（2026-10-18）
            if (!_running || !_roundActive) return;
            var s = _scoring != null ? _scoring.GetScore() : default;
            float raw = RoundRaw(_item, s, result);
            _itemSums[_item] += raw;
            _roundActive = false;
            _completedRounds++;
            _itemRoundsDone[_item]++;
            GameDebugger.Event("SelfTest", $"第 {_item + 1} 项（{ItemNames[_item]}）第 {_round + 1} 轮完成：原始值 {raw:F2}（击杀 {s.Kills}/{TargetsPerRound}，用时 {result.DurationSec:F0}s）");

            if (_round + 1 < RoundsPerItem)
            {
                _round++;
                GameDebugger.Event("SelfTest", $"（{ItemNames[_item]}）进入第 {_round + 1} 轮");
                StartRound();
                return;
            }
            if (_item + 1 < ItemCount)
            {
                GameDebugger.Event("SelfTest", $"第 {_item + 1} 项（{ItemNames[_item]}）三轮完成 -> 进入第 {_item + 2} 项（{ItemNames[_item + 1]}）");
                _item++;
                _round = 0;
                StartRound();
                return;
            }
            Finish();
        }

        /// <summary>本轮原始明细（六项目各一指标；分数换算统一在 ApplyScores，单一口径）。</summary>
        private float RoundRaw(int item, TrainingScore s, TrainingSessionResult result)
        {
            switch (item)
            {
                case ItemReaction: return s.AvgReactionMs;
                case ItemAccuracy: return Mathf.Clamp01(s.Accuracy);
                case ItemStability:
                    SampleWindow(true);   // 收尾：补上最后一个不完整窗口
                    return StdDev(_windowAcc);
                case ItemCombo: return s.MaxCombo;
                case ItemEfficiency:
                    return result.DurationSec > 0f ? s.Kills / result.DurationSec : 0f;
                case ItemTactic:
                    // 战术分 = 命中 50% + 效率 50%（KPS 达 KpsFullMark=2 记满），0~100 已归一
                    float kps = result.DurationSec > 0f ? s.Kills / result.DurationSec : 0f;
                    return Mathf.Clamp01(s.Accuracy) * 50f + Mathf.Clamp01(kps / SelfAssessmentService.KpsFullMark) * 50f;
                default: return 0f;
            }
        }

        private void Finish()
        {
            _running = false;
            // 整轮结束的 UI 收尾：自测项目/轮间 OnSessionEnded 不做收尾（2026-10-14 修复，
            // 迟到收尾会砸下一段开局），最后一轮结束回成绩中心前在这里补上
            // （解锁鼠标+藏准星），否则回菜单后无光标无法操作。
            _flow?.ReleaseSessionUi();
            if (_flow != null) _flow.SuppressResultExternal = false;   // 整轮结束，恢复结算行为

            // 六项目明细 = 三轮原始值平均；FormatVersion=2 标记六项版（旧三段档为 0，Overall 维持三维口径）
            var rec = new SelfTestRecord
            {
                FormatVersion = 2,
                Partial = false,
                CompletedRounds = ItemCount * RoundsPerItem,   // 完整局 = 总轮数 18（6 项目 × 3 轮）
                ReactionMs = _itemSums[ItemReaction] / RoundsPerItem,
                AccuracyRatio = _itemSums[ItemAccuracy] / RoundsPerItem,
                StabilityStd = _itemSums[ItemStability] / RoundsPerItem,
                ComboAvg = _itemSums[ItemCombo] / RoundsPerItem,
                KpsAvg = _itemSums[ItemEfficiency] / RoundsPerItem,
                TacticRaw = _itemSums[ItemTactic] / RoundsPerItem
            };
            ApplyScores(rec);   // 分数统一由原始明细现算（与存档启动迁移共用同一口径，见 ApplyScores）
            if (_repo != null) _repo.Add(rec);

            GameDebugger.Section($"[自测] 完成：反应 {rec.ReactionScore:F0}（{rec.ReactionMs:F0}ms） / 精度 {rec.AccuracyScore:F0}（{rec.AccuracyRatio * 100f:F0}%） / "
                + $"稳定 {rec.StabilityScore:F0}（std={rec.StabilityStd:F3}） / 连击 {rec.ComboScore:F0}（{rec.ComboAvg:F1}） / "
                + $"效率 {rec.EfficiencyScore:F0}（{rec.KpsAvg:F2}/s） / 综合 {rec.TacticScore:F0} → 总评 {rec.Overall:F0}");
            OnCompleted?.Invoke(rec);
        }

        /// <summary>
        /// 中断自测（暂停菜单退出 / 覆盖开局）：停止编排并按已完成轮次落盘部分成绩。
        /// 必须在结束当前会话**之前**调用——否则 session.End() 触发的 OnSessionEnded 会
        /// 强开下一轮（退出被"绑架"），后续任意 StartTraining 还会嵌套递归（2026-10-18 实锤）。
        /// </summary>
        public void Abort()
        {
            if (!_running) return;
            _running = false;
            _roundActive = false;
            if (_flow != null) _flow.SuppressResultExternal = false;   // 中断后恢复结算行为
            if (_completedRounds >= 1) SavePartialRecord();
            else GameDebugger.Event("SelfTest", "自测中断：尚无已完成轮次，不落盘部分成绩");
        }

        /// <summary>
        /// 部分成绩落盘（2026-10-18）：已完成轮次的原始值按项目各自完成轮数取平均（未开始项目明细 0），
        /// Partial=true 标记——评估链（最佳/较上次）跳过 Partial 记录，跑满 18 轮才进正式对比流。
        /// </summary>
        private void SavePartialRecord()
        {
            var rec = new SelfTestRecord
            {
                FormatVersion = 2,
                Partial = true,
                CompletedRounds = _completedRounds,
                ReactionMs = _itemSums[ItemReaction] / Mathf.Max(1, _itemRoundsDone[ItemReaction]),
                AccuracyRatio = _itemSums[ItemAccuracy] / Mathf.Max(1, _itemRoundsDone[ItemAccuracy]),
                StabilityStd = _itemSums[ItemStability] / Mathf.Max(1, _itemRoundsDone[ItemStability]),
                ComboAvg = _itemSums[ItemCombo] / Mathf.Max(1, _itemRoundsDone[ItemCombo]),
                KpsAvg = _itemSums[ItemEfficiency] / Mathf.Max(1, _itemRoundsDone[ItemEfficiency]),
                TacticRaw = _itemSums[ItemTactic] / Mathf.Max(1, _itemRoundsDone[ItemTactic])
            };
            ApplyScores(rec);
            // 部分局 Overall = 已完成项目的六维分平均：按六维平均会被未做项目的 0 分拉低而失真；
            // 对比流跳过 Partial，此私有口径不外溢（UI 展示"部分完成 x/18 轮"另行标注）
            int doneItems = 0;
            float sum = 0f;
            for (int i = 0; i < ItemCount; i++)
            {
                if (_itemRoundsDone[i] <= 0) continue;
                sum += ItemScoreOf(i, rec);
                doneItems++;
            }
            if (doneItems > 0) rec.Overall = sum / doneItems;
            if (_repo != null) _repo.Add(rec);
            GameDebugger.Section($"[自测] 中断落盘部分成绩：完成 {_completedRounds}/18 轮、{doneItems}/{ItemCount} 项目 → 总评 {rec.Overall:F0}（Partial，不参与最佳/较上次对比）");
        }

        /// <summary>项目序号 → 该项目在记录中的维度分（部分成绩 Overall 只平均已完成项目用）。</summary>
        private static float ItemScoreOf(int item, SelfTestRecord r)
        {
            switch (item)
            {
                case ItemReaction: return r.ReactionScore;
                case ItemAccuracy: return r.AccuracyScore;
                case ItemStability: return r.StabilityScore;
                case ItemCombo: return r.ComboScore;
                case ItemEfficiency: return r.EfficiencyScore;
                case ItemTactic: return r.TacticScore;
                default: return 0f;
            }
        }

        /// <summary>
        /// 按当前锚点公式，由原始明细重算六维分数与总评（六项版 = 六维平均；旧三段档 = 三维平均，
        /// 旧档新明细字段缺省为 0，靠 FormatVersion 区分口径）。单一口径：<see cref="Finish"/> 落盘与
        /// <see cref="SelfTestRepository"/> 启动迁移共用——锚点/公式调整后旧存档自动跟随重算。
        /// </summary>
        public static void ApplyScores(SelfTestRecord r)
        {
            if (r == null) return;
            r.ReactionScore = ReactionToScore(r.ReactionMs);
            r.AccuracyScore = Mathf.Clamp01(r.AccuracyRatio) * 100f;
            r.StabilityScore = Mathf.Clamp01(1f - r.StabilityStd / SelfAssessmentService.StabilityZeroStd) * 100f;
            r.ComboScore = Mathf.Clamp01(r.ComboAvg / SelfAssessmentService.ComboFullMark) * 100f;
            r.EfficiencyScore = Mathf.Clamp01(r.KpsAvg / SelfAssessmentService.KpsFullMark) * 100f;
            r.TacticScore = Mathf.Clamp01(r.TacticRaw) * 100f;
            r.Overall = r.FormatVersion >= 2
                ? (r.ReactionScore + r.AccuracyScore + r.StabilityScore + r.ComboScore + r.EfficiencyScore + r.TacticScore) / 6f
                : (r.ReactionScore + r.AccuracyScore + r.StabilityScore) / 3f;
        }

        /// <summary>反应耗时 → 分数：350ms=100 分，1200ms=0 分；无反应数据（0ms）记 0 分。</summary>
        public static float ReactionToScore(float ms)
        {
            if (ms <= 0f) return 0f;
            return Mathf.Clamp01((SelfAssessmentService.ReactionWorstMs - ms)
                                 / (SelfAssessmentService.ReactionWorstMs - SelfAssessmentService.ReactionBestMs)) * 100f;
        }

        private static float StdDev(List<float> values)
        {
            if (values == null || values.Count < 2) return 0f;
            float mean = 0f;
            for (int i = 0; i < values.Count; i++) mean += values[i];
            mean /= values.Count;
            float variance = 0f;
            for (int i = 0; i < values.Count; i++)
            {
                float d = values[i] - mean;
                variance += d * d;
            }
            return Mathf.Sqrt(variance / values.Count);
        }
    }
}
