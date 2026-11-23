using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 训练记录集合（JsonUtility 不支持直接序列化 List，需包装）
    /// </summary>
    [Serializable]
    public class SessionCollection : SaveDataBase
    {
        public List<SessionRecord> Records = new List<SessionRecord>();
    }

    /// <summary>
    /// 训练记录仓库实现
    /// </summary>
    public class SessionRepository : ISessionRepository
    {
        private readonly IRepository<SessionCollection> _repo;
        private SessionCollection _cache;

        public SessionRepository(IRepository<SessionCollection> repo)
        {
            _repo = repo;
            _cache = _repo.Load();
            if (_cache == null) _cache = new SessionCollection();
        }

        public IReadOnlyList<SessionRecord> GetAll()
        {
            var list = new List<SessionRecord>(_cache.Records);
            list.Sort((a, b) => b.TimestampUnix.CompareTo(a.TimestampUnix));
            return list;
        }

        public void Add(SessionRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            _cache.Records.Add(record);
            _repo.Save(_cache);
        }

        public void Clear()
        {
            _cache.Records.Clear();
            _repo.Save(_cache);   // 立即落盘：否则进程重启后旧记录又回来
        }

        public IReadOnlyList<SessionRecord> GetByMode(string modeId)
        {
            var list = new List<SessionRecord>();
            if (string.IsNullOrEmpty(modeId)) return list;
            foreach (var r in _cache.Records)
                if (r.ModeId == modeId) list.Add(r);
            list.Sort((a, b) => b.TimestampUnix.CompareTo(a.TimestampUnix));
            return list;
        }

        public SessionRecord GetBestByMode(string modeId)
        {
            SessionRecord best = null;
            if (string.IsNullOrEmpty(modeId)) return null;
            foreach (var r in _cache.Records)
            {
                if (r.ModeId != modeId) continue;
                if (best == null || r.Score > best.Score) best = r;
            }
            return best;
        }
    }
}
