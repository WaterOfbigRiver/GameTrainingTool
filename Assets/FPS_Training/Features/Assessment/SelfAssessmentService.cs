using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Features.Assessment
{
    /// <summary>
    /// 自测评估服务实现。
    /// 合规约束：每次生成报告必须附带 Disclaimer，禁用"天赋/职业"措辞。
    ///
    /// 2026-10-13 重写（原实现三处硬伤）：
    /// ① <c>RunAssessment()</c> 返回 <c>Random.Range(40,90)</c>——"开始自测"按钮会把真实分数刷成假分数；
    /// ② 稳定性直接复用准确度公式，第三维度名不副实（两条评分永远等长）；
    /// ③ <c>AvgReactionMs=0</c>（无反应数据）被算成满分，比真人 200ms 还高。
    /// 现一律基于真实历史记录计算。
    ///
    /// 2026-10-13 v4（合并到成绩页）：分数改为**有序多维**（<see cref="DimensionDef"/> 驱动，可扩展"多几个参数"），
    /// 雷达图与维度行共用 <see cref="AssessmentReport.Dimensions"/>；诊断通用化为"找最低维 → 推荐模式"。
    /// </summary>
    public class SelfAssessmentService : ISelfAssessmentService
    {
        // 【2026-10-18 锚点重校准（用户反馈"每次都只有精准一项有分，其余恒 0"）】
        // 反应时实测口径是"靶生成 → 命中"（Target.GetReactionMs），含找靶+瞄准+开枪的获取耗时，
        // 并非 200ms 量级的简单反应时；reflex 靶停留窗口上限 1.2s，普通玩家均值 700~1000ms——
        // 旧锚点 200~800ms 把大多数人压成 0 分。改为 350ms=100 分（顶尖获取速度）、
        // 1200ms=0 分（= reflex 窗口边缘，几乎脱窗才命中）。
        /// <summary>反应锚点（毫秒）：350ms → 100 分，1200ms（reflex 窗口上限）→ 0 分。</summary>
        public const float ReactionBestMs = 350f;
        public const float ReactionWorstMs = 1200f;
        // 稳定段 5s 窗口命中率标准差：切靶/脱靶让窗口间波动普遍在 0.2~0.4，旧零点 0.15 同样
        // 把大多数人压成 0 分。零点放宽到 0.5（≈全程乱扫的波动水平），稳定跟枪（std≈0.05~0.1）得 80~90。
        /// <summary>稳定性：命中率标准差达到该值即记 0 分（标准差越小越稳）。</summary>
        public const float StabilityZeroStd = 0.5f;
        /// <summary>连击满分锚点：最高连击达到该值即记 100 分。</summary>
        public const int ComboFullMark = 30;
        /// <summary>效率(KPS)满分锚点：每秒击杀数达到该值即记 100 分。</summary>
        public const float KpsFullMark = 2f;

        /// <summary>
        /// 维度定义（可扩展"多几个参数"）：名称 + 从全部历史记录算 0~100 分的函数。
        /// 新增维度（如 KPS / 连击 / 爆头率）只需在此加一条，UI 与雷达图自动适配。
        /// 注：新维度所需的原始字段若 <see cref="SessionRecord"/> 没有，需先在数据层补字段并在写入处采集。
        /// </summary>
        public struct DimensionDef
        {
            public string Name;
            public System.Func<IReadOnlyList<SessionRecord>, float> Score;
        }

        /// <summary>默认维度：反应 / 准确 / 稳定 / 综合得分（综合得分为新增的真实维度）。</summary>
        public static readonly DimensionDef[] DefaultDimensions =
        {
            new DimensionDef { Name = "反应", Score = ScoreReaction },
            new DimensionDef { Name = "准确", Score = ScoreAccuracy },
            new DimensionDef { Name = "稳定", Score = ScoreStability },
            new DimensionDef { Name = "综合得分", Score = ScoreOverall },
            new DimensionDef { Name = "连击", Score = ScoreCombo },
            new DimensionDef { Name = "效率", Score = ScoreEfficiency }
        };

        private readonly ISessionRepository _repo;

        public SelfAssessmentService() : this(null) { }
        public SelfAssessmentService(ISessionRepository repo) { _repo = repo; }

        public string Disclaimer =>
            "本结果仅反映手眼反应与瞄准稳定性水平，不代表是否适合职业电竞，仅供训练参考。";

        public AssessmentResult RunAssessment()
        {
            return GenerateReport(_repo != null ? _repo.GetAll() : null).Result;
        }

        public AssessmentReport GenerateReport(IReadOnlyList<SessionRecord> records, SelfTestRecord selfTest = null)
        {
            int count = records != null ? records.Count : 0;

            // 备注（样本充分性提示）：与维度计算解耦，仅用于 UX 提示
            int reactionCount = 0;
            if (count > 0 && records != null)
                foreach (var r in records) if (r != null && r.AvgReactionMs > 0f) reactionCount++;

            string note = "";
            if (count == 0) note = "暂无训练记录：先去打几局再来评估。";
            else
            {
                if (reactionCount == 0)
                    note = "暂无反应数据（试试「瞬现反应靶」等会记录反应耗时的模式）。";
                if (count < 2)
                    note = CombineNote(note, "样本不足 2 局，稳定性仅供参考。");
            }

            // 由 DimensionDef 驱动：顺序即雷达图/维度行顺序，新增维度只需在 DefaultDimensions 加一条 Def。
            // 每个 Score 函数内部均基于真实历史数据计算（无 Random / 无假分）。
            var dims = new List<KeyValuePair<string, float>>(DefaultDimensions.Length);
            foreach (var d in DefaultDimensions)
                dims.Add(new KeyValuePair<string, float>(d.Name, d.Score(records)));

            // 【2026-10-14 修复"维度分数测几次都不变"；2026-10-18 v2 六维全覆盖】六维（反应/准确/稳定/
            // 综合得分/连击/效率）优先取最近一次标准化自测的明细——分数已在落盘/启动迁移时由原始明细
            // 统一现算（SelfTestController.ApplyScores，单一口径），此处只做维度替换，与右侧
            // "自测综合 xx"数字同源一致。旧三段档（FormatVersion<2）没有连击/效率/综合项目数据，
            // 三维 + 综合得分(=Overall) 照旧覆盖，连击/效率回退训练局口径。
            if (selfTest != null)
            {
                bool v2 = selfTest.FormatVersion >= 2;
                OverrideDim(dims, "反应", selfTest.ReactionScore);
                OverrideDim(dims, "准确", selfTest.AccuracyScore);
                OverrideDim(dims, "稳定", selfTest.StabilityScore);
                OverrideDim(dims, "综合得分", v2 ? selfTest.TacticScore : selfTest.Overall);
                if (v2)
                {
                    OverrideDim(dims, "连击", selfTest.ComboScore);
                    OverrideDim(dims, "效率", selfTest.EfficiencyScore);
                    note = CombineNote(note, Localization.Tr("六维均取自最近一次标准化自测。"));
                }
                else
                {
                    note = CombineNote(note, Localization.Tr("反应/准确/稳定/综合取自最近一次标准化自测；连击/效率来自 {0} 局训练记录。", count));
                }
            }

            // 向后兼容字段（旧调用方若仍读 Result / RadarData）
            float GetDim(string name) { foreach (var kv in dims) if (kv.Key == name) return kv.Value; return 0f; }
            var result = new AssessmentResult
            {
                ReactionScore = GetDim("反应"),
                StabilityScore = GetDim("稳定"),
                AccuracyScore = GetDim("准确")
            };
            var radar = new Dictionary<string, float>();
            foreach (var kv in dims) radar[kv.Key] = kv.Value;

            return new AssessmentReport
            {
                Result = result,
                RadarData = radar,
                Dimensions = dims,
                Disclaimer = Disclaimer,
                SampleCount = count,
                HasData = count > 0,
                Note = note
            };
        }

        // —— 各维度计分（供 DimensionDef 复用；保持与上方口径一致）——
        /// <summary>按名字覆盖维度值（自测明细覆盖训练口径用）；找不到同名维度时静默跳过。</summary>
        private static void OverrideDim(List<KeyValuePair<string, float>> dims, string name, float value)
        {
            for (int i = 0; i < dims.Count; i++)
            {
                if (dims[i].Key != name) continue;
                dims[i] = new KeyValuePair<string, float>(name, value);
                return;
            }
        }

        private static float ScoreReaction(IReadOnlyList<SessionRecord> records)
        {
            int n = 0; float sum = 0f;
            if (records != null) foreach (var r in records)
            {
                if (r == null || r.AvgReactionMs <= 0f) continue;
                n++; sum += Mathf.Clamp01((ReactionWorstMs - r.AvgReactionMs) / (ReactionWorstMs - ReactionBestMs)) * 100f;
            }
            return n > 0 ? sum / n : 0f;
        }
        private static float ScoreAccuracy(IReadOnlyList<SessionRecord> records)
        {
            int n = 0; float sum = 0f;
            if (records != null) foreach (var r in records) { if (r == null) continue; n++; sum += Mathf.Clamp01(r.Accuracy) * 100f; }
            return n > 0 ? sum / n : 0f;
        }
        private static float ScoreStability(IReadOnlyList<SessionRecord> records)
        {
            if (records == null || records.Count < 2) return ScoreAccuracy(records);
            var list = new List<float>();
            foreach (var r in records) if (r != null) list.Add(Mathf.Clamp01(r.Accuracy));
            return Mathf.Clamp01(1f - StdDev(list) / StabilityZeroStd) * 100f;
        }
        private static float ScoreOverall(IReadOnlyList<SessionRecord> records)
        {
            if (records == null || records.Count == 0) return 0f;
            float sum = 0f, max = 1f;
            foreach (var r in records) { if (r == null) continue; sum += r.Score; if (r.Score > max) max = r.Score; }
            return Mathf.Clamp01(sum / records.Count / max) * 100f;
        }
        /// <summary>连击维度：各局最高连击的均值，归一化到 0~100（ComboFullMark 连击记满分）。</summary>
        private static float ScoreCombo(IReadOnlyList<SessionRecord> records)
        {
            if (records == null || records.Count == 0) return 0f;
            int n = 0; float sum = 0f;
            foreach (var r in records) { if (r == null) continue; n++; sum += Mathf.Clamp01((float)r.MaxCombo / ComboFullMark) * 100f; }
            return n > 0 ? sum / n : 0f;
        }
        /// <summary>效率维度(KPS)：各局每秒击杀数(击杀数/时长)均值，归一化到 0~100（KpsFullMark 记满分）。</summary>
        private static float ScoreEfficiency(IReadOnlyList<SessionRecord> records)
        {
            if (records == null || records.Count == 0) return 0f;
            int n = 0; float sum = 0f;
            foreach (var r in records)
            {
                if (r == null || r.DurationSec <= 0f) continue;
                n++;
                float kps = (float)r.Kills / r.DurationSec;
                sum += Mathf.Clamp01(kps / KpsFullMark) * 100f;
            }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>总体标准差（样本 &lt; 2 时返回 0）。</summary>
        private static float StdDev(List<float> values)
        {
            if (values == null || values.Count < 2) return 0f;
            float mean = 0f;
            for (int i = 0; i < values.Count; i++) mean += values[i];
            mean /= values.Count;
            float variance = 0f;
            for (int i = 0; i < values.Count; i++) { float d = values[i] - mean; variance += d * d; }
            return Mathf.Sqrt(variance / values.Count);
        }

        /// <summary>
        /// 短板诊断 + 训练处方（通用）：从多维分数里找最低项即短板，给出推荐训练模式。
        /// 把"数据"变成"下一步练什么"——这是评估存在的理由。
        /// </summary>
        public AssessmentAdvice Diagnose(IList<KeyValuePair<string, float>> dims)
        {
            if (dims == null || dims.Count == 0) return default;
            string weakest = dims[0].Key;
            float min = dims[0].Value;
            for (int i = 1; i < dims.Count; i++)
            {
                if (dims[i].Value < min) { min = dims[i].Value; weakest = dims[i].Key; }
            }
            string modeId = "static", label = "静态定位靶";
            switch (weakest)
            {
                case "反应": modeId = "reflex"; label = "瞬现反应靶"; break;
                case "稳定": modeId = "track"; label = "直线跟枪"; break;
                case "连击": modeId = "track"; label = "直线跟枪"; break;
                case "效率": modeId = "comprehensive"; label = "综合战术"; break;
                case "综合得分": modeId = "comprehensive"; label = "综合战术"; break;
                default: modeId = "static"; label = "静态定位靶"; break;
            }
            return new AssessmentAdvice
            {
                Weakest = weakest,
                RecommendModeId = modeId,
                RecommendLabel = label,
                // 生成处翻译：advice.Text 会被存档，含动态数字无法在显示点反查 format（2026-10-15）
                Text = Localization.Tr("你的短板是【{0}】（{1} 分）——建议优先练「{2}」。",
                    Localization.Tr(weakest), min, Localization.Tr(label))
            };
        }

        /// <summary>基于标准化自测记录的诊断。2026-10-18 v2：六项目版（FormatVersion≥2）六维全参诊断；
        /// 旧三段档维持三维（连击/效率无明细）。</summary>
        public AssessmentAdvice Diagnose(SelfTestRecord r)
        {
            if (r == null) return default;
            var dims = new List<KeyValuePair<string, float>>
            {
                new KeyValuePair<string, float>("反应", r.ReactionScore),
                new KeyValuePair<string, float>("准确", r.AccuracyScore),
                new KeyValuePair<string, float>("稳定", r.StabilityScore)
            };
            if (r.FormatVersion >= 2)
            {
                dims.Add(new KeyValuePair<string, float>("连击", r.ComboScore));
                dims.Add(new KeyValuePair<string, float>("效率", r.EfficiencyScore));
                dims.Add(new KeyValuePair<string, float>("综合得分", r.TacticScore));
            }
            var advice = Diagnose(dims);
            // 2026-10-18 部分成绩：未开始项目按 0 分参与短板排序会误导（没测 ≠ 最弱），
            // 诊断文本前缀说明，提示"短板结论仅参考已完成项目"
            if (r.Partial)
                advice.Text = Localization.Tr("最近一次自测为部分完成（{0}/{1} 轮），短板结论仅参考已完成项目。",
                    r.CompletedRounds, SelfTestFormat.TotalRounds) + " " + (advice.Text ?? string.Empty);
            return advice;
        }

        private static string CombineNote(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b)) return a;
            return a + " " + b;
        }
    }
}
