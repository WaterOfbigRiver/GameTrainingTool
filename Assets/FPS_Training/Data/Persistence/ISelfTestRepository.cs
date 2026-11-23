using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 标准化自测档案仓库（与训练记录仓库分开：一个是流水，一个是体检档案）。
    /// </summary>
    public interface ISelfTestRepository
    {
        IReadOnlyList<SelfTestRecord> GetAll();
        void Add(SelfTestRecord record);
        /// <summary>最近一次自测（已完成的最新一条）</summary>
        SelfTestRecord GetLatest();
        /// <summary>历史最佳（按综合分 Overall）</summary>
        SelfTestRecord GetBest();
        int Count { get; }
        void Clear();
    }
}
