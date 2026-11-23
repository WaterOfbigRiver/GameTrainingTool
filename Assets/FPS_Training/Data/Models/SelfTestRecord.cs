using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 一次**标准化自测**的档案（"体检记录"）：六维分数 + 六项目原始明细。
    ///
    /// 与训练流水 <see cref="SessionRecord"/> 分开存：训练记录是逐局流水（模式混杂、不可比），
    /// 自测记录是每次跑同一套题的体检档案——只有"同题"才有纵向对比意义（这次 vs 上次 vs 最佳）。
    ///
    /// 放在 Data/Models 而非 Features：持久化层（Data.Persistence）需要引用它，
    /// 而项目程序集依赖方向是 Features → Data，**Data 不能反向依赖 Features**。
    ///
    /// 2026-10-18 v2：三段（反应/精度/稳定，各 30s）扩为六项目（六维各一项），
    /// 每项目 3 轮 × 每轮 30 靶（靶额制），三轮原始值平均即该维度明细；
    /// <see cref="FormatVersion"/> 区分口径（0=旧三段档，Overall 三维平均；≥2=六项版，Overall 六维平均）。
    /// JsonUtility 对旧档缺失字段自动补 0，无需迁移脚本。
    /// </summary>
    [Serializable]
    public class SelfTestRecord
    {
        public string Id;
        public long TimestampUnix;

        /// <summary>记录口径版本：0 = 旧三段版；2 = 六项目版（2026-10-18）。决定 Overall 的平均口径</summary>
        public int FormatVersion;

        // —— 部分完成标记（2026-10-18 中断落盘）：中途退出时已完成轮次折算成档 ——
        // Partial=true 的记录不参与"最佳/较上次"正式对比（口径=已完成项目平均，与完整局不可比）；
        // JsonUtility 旧档缺失自动补 false/0，免迁移。
        /// <summary>true = 部分完成（未跑满 18 轮即退出，已完成轮次折算入档）</summary>
        public bool Partial;
        /// <summary>已完成轮数（0~18，满 TargetsPerRound×RoundsPerItem 即完整局）</summary>
        public int CompletedRounds;

        /// <summary>总评分（六项版=六维平均，旧档=三维平均）：用于"历史最佳 / 进步对比"的单一标量</summary>
        public float Overall;
        public float ReactionScore;
        public float StabilityScore;
        public float AccuracyScore;
        public float ComboScore;        // 连击项目维度分（0~100）
        public float EfficiencyScore;   // 效率项目维度分（0~100）
        public float TacticScore;       // 综合项目维度分（0~100）

        // —— 六项目原始明细（分数来源可解释；均为三轮平均值）——
        public float ReactionMs;      // 反应项目：平均反应耗时（ms）
        public float AccuracyRatio;   // 精度项目：命中率 0~1
        public float StabilityStd;    // 稳定项目：5s 窗口命中率标准差
        public float ComboAvg;        // 连击项目：平均最高连击
        public float KpsAvg;          // 效率项目：平均每秒击杀（KPS）
        public float TacticRaw;       // 综合项目：战术分原始值（命中 50% + 效率 50%，0~100 已归一）

        public SelfTestRecord()
        {
            Id = Guid.NewGuid().ToString("N");
            TimestampUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        public DateTime Timestamp => DateTimeOffset.FromUnixTimeSeconds(TimestampUnix).UtcDateTime;
    }

    /// <summary>
    /// 标准化自测口径常量（Data 层持有，UI/Features/Boot 共用——Features/UI 不能反向依赖 Boot，
    /// 轮数口径放这里避免各自硬编码）。
    /// </summary>
    public static class SelfTestFormat
    {
        /// <summary>六项目版总轮数（6 项目 × 每项目 3 轮）：CompletedRounds 达到即完整局</summary>
        public const int TotalRounds = 18;
    }

    /// <summary>
    /// 短板诊断结果：最弱维度 + 推荐训练（把数据变成行动）。
    /// 同 <see cref="SelfTestRecord"/> 一并放在 Data 层，供持久化与 Features 共用。
    /// </summary>
    public struct AssessmentAdvice
    {
        /// <summary>短板维度名（反应 / 稳定 / 准确）</summary>
        public string Weakest;
        /// <summary>推荐训练的模式 id（可直接用于开局）</summary>
        public string RecommendModeId;
        /// <summary>推荐训练显示名（按钮文案用）</summary>
        public string RecommendLabel;
        /// <summary>给玩家看的诊断说明（含短板数据与理由）</summary>
        public string Text;
    }
}
