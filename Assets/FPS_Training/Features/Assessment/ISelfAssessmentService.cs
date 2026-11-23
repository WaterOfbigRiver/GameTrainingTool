using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.Assessment
{
    /// <summary>
    /// 自测评估服务接口
    /// </summary>
    public interface ISelfAssessmentService
    {
        AssessmentResult RunAssessment();
        /// <summary>多维画像：records=训练记录（回退口径）；selfTest 非空时按口径取自最近一次标准化自测
        /// 明细（2026-10-18 v2 六项目版六维全覆盖；旧三段档覆盖反应/准确/稳定/综合得分四维）。</summary>
        AssessmentReport GenerateReport(IReadOnlyList<SessionRecord> records, SelfTestRecord selfTest = null);
        /// <summary>短板诊断 + 训练处方（通用）：从多维分数找最低项即短板，给出推荐训练模式（把数据变成行动）。</summary>
        AssessmentAdvice Diagnose(System.Collections.Generic.IList<System.Collections.Generic.KeyValuePair<string, float>> dims);
        /// <summary>基于标准化自测结果（SelfTestRecord）的诊断（保留供自测流程回调）。</summary>
        AssessmentAdvice Diagnose(SelfTestRecord record);
        string Disclaimer { get; }
    }
}
