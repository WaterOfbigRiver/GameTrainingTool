using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>自测档案集合（JsonUtility 不支持直接序列化 List，需包装，与 SessionCollection 同做法）</summary>
    [Serializable]
    public class SelfTestCollection : SaveDataBase
    {
        public List<SelfTestRecord> Records = new List<SelfTestRecord>();
    }

    /// <summary>
    /// 自测档案仓库实现：独立文件 <c>selftests.json</c>，与训练记录 <c>sessions.json</c> 分开。
    /// </summary>
    public class SelfTestRepository : ISelfTestRepository
    {
        private readonly IRepository<SelfTestCollection> _repo;
        private SelfTestCollection _cache;

        /// <summary>
        /// rescore：按**当前**计分公式由原始明细重算一条记录的分数字段（Boot 注入——
        /// 公式在 Features/Boot 层，Data 不能反向依赖）。装配即迁移：存档里的分数是
        /// 自测完成时的快照，锚点/公式调整后旧快照会与成绩页雷达的现算口径打架
        /// （2026-10-18 反应/稳定锚点重校准），故每次启动幂等重算，公式演进存档自动跟随。
        /// </summary>
        public SelfTestRepository(IRepository<SelfTestCollection> repo,
            Action<SelfTestRecord> rescore = null)
        {
            _repo = repo;
            _cache = _repo.Load();
            if (_cache == null) _cache = new SelfTestCollection();
            if (rescore != null) RescoreAll(rescore);
        }

        public int Count => _cache.Records.Count;

        /// <summary>用 rescore（原地重算分数字段）刷新全部存档（Id/时间戳/原始明细不动），有变化才回写。幂等。
        /// 2026-10-18 v2：检测范围扩为七项（六维分数 + Overall）——六项目版口径上线后旧档整体重算。</summary>
        public void RescoreAll(Action<SelfTestRecord> rescore)
        {
            if (rescore == null) return;
            bool changed = false;
            for (int i = 0; i < _cache.Records.Count; i++)
            {
                var r = _cache.Records[i];
                if (r == null) continue;
                float oReaction = r.ReactionScore, oAccuracy = r.AccuracyScore;
                float oStability = r.StabilityScore, oOverall = r.Overall;
                float oCombo = r.ComboScore, oEfficiency = r.EfficiencyScore, oTactic = r.TacticScore;
                rescore(r);
                if (r.ReactionScore != oReaction || r.AccuracyScore != oAccuracy
                    || r.StabilityScore != oStability || r.Overall != oOverall
                    || r.ComboScore != oCombo || r.EfficiencyScore != oEfficiency || r.TacticScore != oTactic)
                    changed = true;
            }
            if (changed) _repo.Save(_cache);
        }

        public IReadOnlyList<SelfTestRecord> GetAll()
        {
            var list = new List<SelfTestRecord>(_cache.Records);
            list.Sort((a, b) => b.TimestampUnix.CompareTo(a.TimestampUnix));   // 新的在前
            return list;
        }

        public void Add(SelfTestRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            _cache.Records.Add(record);
            _repo.Save(_cache);
        }

        public SelfTestRecord GetLatest()
        {
            SelfTestRecord best = null;
            foreach (var r in _cache.Records)
                if (best == null || r.TimestampUnix > best.TimestampUnix) best = r;
            return best;
        }

        public SelfTestRecord GetBest()
        {
            SelfTestRecord best = null;
            foreach (var r in _cache.Records)
                if (best == null || r.Overall > best.Overall) best = r;
            return best;
        }

        public void Clear()
        {
            _cache.Records.Clear();
            _repo.Save(_cache);
        }
    }
}
