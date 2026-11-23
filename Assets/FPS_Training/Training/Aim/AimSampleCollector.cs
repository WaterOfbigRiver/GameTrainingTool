using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Aim
{
    /// <summary>
    /// 瞄准采样器契约（M3）。单例 DI 注册（ServiceRegistration）：
    /// TrainingSession.Start 时 BeginSession 清缓冲，TrainingLoopController 主循环每帧
    /// （会话运行中且未暂停）Record 喂样，TrainingSession.End 时 Collect 聚合入成绩。
    /// 采集器不感知会话状态（运行门控由喂样方负责），保持可独立单测。
    /// </summary>
    public interface IAimSampleCollector
    {
        /// <summary>开局清空缓冲（TrainingSession.Start 调用）。</summary>
        void BeginSession();
        /// <summary>喂一帧：dt 无效（≤1e-6s）跳过；内部换算角速度（lookDelta/dt）。</summary>
        void Record(float deltaTime, Vector2 lookDelta);
        /// <summary>聚合当前缓冲（End 时调用；不清缓冲——BeginSession 负责，幂等）。</summary>
        AimMetricsSummary Collect();
    }

    /// <summary>
    /// 默认实现：环形缓冲上限 8192 帧（约 2 分钟 60fps 满帧，超限覆盖最旧——
    /// 极限兜底防止异常长局内存增长；正常局 120s 内完整覆盖）。
    /// </summary>
    public class AimSampleCollector : IAimSampleCollector
    {
        /// <summary>缓冲上限（帧）：60fps × 136s 取整，覆盖最长常规局。</summary>
        private const int Capacity = 8192;

        // X3（2026-10-21）：改成真环形缓冲（定长数组 + head 指针）。
        // 旧实现是 List + RemoveAt(0)：缓冲写满 8192 后**每帧**都要把约 64KB 整体前移一次
        // （memmove），综合局 300s / 生存局 1800s 必然触发，是帧时间抖动的隐性来源
        // ——原注释自称"环形缓冲"，实现并不是（RemoveAt(0) 是 O(n) 搬移）。
        private readonly AimFrameSample[] _ring = new AimFrameSample[Capacity];
        private int _head;    // 下一个写入位置
        private int _count;   // 当前有效样本数（< Capacity 表示尚未写满）
        // Collect 用的有序视图：容量预分配后每帧只 Clear + Add，不再重新分配数组
        private readonly List<AimFrameSample> _ordered = new List<AimFrameSample>(Capacity);

        public void BeginSession()
        {
            _head = 0;
            _count = 0;
        }

        public void Record(float deltaTime, Vector2 lookDelta)
        {
            if (deltaTime <= 1e-6f) return;   // 零/负 dt 帧无法换算角速度，跳过
            _ring[_head] = new AimFrameSample
            {
                YawVel = lookDelta.x / deltaTime,
                PitchVel = -lookDelta.y / deltaTime,   // 与 FPSController 同号：抬头为正
            };
            _head = (_head + 1) % Capacity;            // 写满后自然覆盖最旧帧
            if (_count < Capacity) _count++;
        }

        public AimMetricsSummary Collect()
        {
            _ordered.Clear();
            // 未写满时最旧样本在下标 0；写满后最旧样本就在 _head（下一个会被覆盖的位置）
            int start = _count < Capacity ? 0 : _head;
            for (int i = 0; i < _count; i++)
                _ordered.Add(_ring[(start + i) % Capacity]);
            return AimMetricsAggregator.Aggregate(_ordered);
        }
    }
}
