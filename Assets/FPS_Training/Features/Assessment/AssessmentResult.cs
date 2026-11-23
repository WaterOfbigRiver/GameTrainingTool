using System.Collections.Generic;

namespace FPS_Training.Features.Assessment
{
    /// <summary>
    /// 自测结果
    /// </summary>
    public struct AssessmentResult
    {
        public float ReactionScore;   // 0~100
        public float StabilityScore;  // 0~100
        public float AccuracyScore;   // 0~100
    }

    /// <summary>
    /// 自测报告
    /// </summary>
    public struct AssessmentReport
    {
        public AssessmentResult Result;
        public Dictionary<string, float> RadarData;
        /// <summary>有序多维分数（雷达图 + 维度行用）：名称 + 0~100 分。由 SelfAssessmentService.DimensionDef 驱动，可扩展。</summary>
        public IList<KeyValuePair<string, float>> Dimensions;
        public string Disclaimer;

        /// <summary>参与计算的历史局数；0 = 无数据（分数全为 0，不可当真）</summary>
        public int SampleCount;
        /// <summary>是否有可用数据（SampleCount &gt; 0）</summary>
        public bool HasData;
        /// <summary>补充说明：样本不足 / 无反应数据 / 暂无记录等；无补充说明时为空串</summary>
        public string Note;
    }
}
