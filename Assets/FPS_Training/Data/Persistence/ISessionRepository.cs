using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 训练记录仓库接口
    /// </summary>
    public interface ISessionRepository
    {
        IReadOnlyList<SessionRecord> GetAll();
        void Add(SessionRecord record);
        /// <summary>清空全部历史训练记录（自测评估 / 成绩统计的"清零"入口），并立即持久化。</summary>
        void Clear();
        IReadOnlyList<SessionRecord> GetByMode(string modeId);
        SessionRecord GetBestByMode(string modeId);
    }
}
