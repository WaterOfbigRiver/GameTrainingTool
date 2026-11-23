using System.Collections.Generic;
using FPS_Training.Training.Aim;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// M3 细粒度瞄准数据：角速度采样与三指标聚合门禁。
    /// 指标定义（公式在此固化，展示层只读不算）：
    /// - 合成角速度幅值 = sqrt(yawVel² + pitchVel²)（deg/s，活跃帧 = 幅值 > 0.01）；
    /// - 平均角速度 = 活跃帧幅值均值（静止帧剔除，避免瞄准间歇拉低均值）；
    /// - 瞄准平滑度 = 1 / (1 + 方差/10000)（方差 0 → 1.0，方差 10000 deg²/s² → 0.5）；
    /// - 峰值角速度 = 活跃帧幅值最大值；无活跃帧时三项均为哨兵 -1（落盘层据此区分旧记录）。
    /// </summary>
    [TestFixture]
    public class AimMetricsAggregatorTests
    {
        private static List<AimFrameSample> YawOnly(params float[] vels)
        {
            var list = new List<AimFrameSample>();
            foreach (var v in vels) list.Add(new AimFrameSample { YawVel = v, PitchVel = 0f });
            return list;
        }

        [Test]
        public void ConstantSpeed_FullSmoothness()
        {
            var s = AimMetricsAggregator.Aggregate(YawOnly(100f, 100f, 100f, 100f));
            Assert.AreEqual(1f, s.AimSmoothness01, 0.0001f, "恒角速度方差为 0，平滑度应为满分");
            Assert.AreEqual(100f, s.AvgAimSpeedDegPerSec, 0.001f, "平均角速度应为活跃帧均值");
            Assert.AreEqual(100f, s.PeakAimSpeedDegPerSec, 0.001f, "峰值应为幅值最大值");
        }

        [Test]
        public void JitterySequence_HalfSmoothnessByFormula()
        {
            // [100,300] 交替：均值 200，总体方差 10000 deg²/s² → 平滑度恰为 0.5（公式固化点）
            var s = AimMetricsAggregator.Aggregate(YawOnly(100f, 300f, 100f, 300f));
            Assert.AreEqual(0.5f, s.AimSmoothness01, 0.0001f, "方差 10000 时平滑度应为 0.5");
            Assert.AreEqual(200f, s.AvgAimSpeedDegPerSec, 0.001f, "均值不受平滑度影响");
        }

        [Test]
        public void EmptyOrNullOrAllZero_SentinelMinusOne()
        {
            var empty = AimMetricsAggregator.Aggregate(new List<AimFrameSample>());
            Assert.AreEqual(-1f, empty.AvgAimSpeedDegPerSec, "空样本 → 哨兵 -1（不除零）");
            Assert.AreEqual(-1f, empty.AimSmoothness01, "空样本 → 哨兵 -1");
            Assert.AreEqual(-1f, empty.PeakAimSpeedDegPerSec, "空样本 → 哨兵 -1");
            var nulled = AimMetricsAggregator.Aggregate(null);
            Assert.AreEqual(-1f, nulled.AvgAimSpeedDegPerSec, "null 样本 → 哨兵 -1 不崩溃");
            var allZero = AimMetricsAggregator.Aggregate(YawOnly(0f, 0f, 0f));
            Assert.AreEqual(-1f, allZero.AvgAimSpeedDegPerSec, "全静止帧（非活跃）→ 哨兵 -1");
        }

        [Test]
        public void Peak_IsMaxComposedMagnitude()
        {
            var list = YawOnly(3f, 4f);
            list.Add(new AimFrameSample { YawVel = 3f, PitchVel = 4f });   // 合成幅值 5
            var s = AimMetricsAggregator.Aggregate(list);
            Assert.AreEqual(5f, s.PeakAimSpeedDegPerSec, 0.001f, "峰值应取合成幅值最大者");
        }

        [Test]
        public void Average_UsesActiveFramesOnly()
        {
            var s = AimMetricsAggregator.Aggregate(YawOnly(0f, 100f, 0f, 200f));
            Assert.AreEqual(150f, s.AvgAimSpeedDegPerSec, 0.001f, "静止帧应剔除后再求均值");
            Assert.AreEqual(200f, s.PeakAimSpeedDegPerSec, 0.001f, "峰值不受静止帧影响");
        }

        [Test]
        public void Magnitude_ComposesYawAndPitch()
        {
            var list = new List<AimFrameSample> { new AimFrameSample { YawVel = 3f, PitchVel = 4f } };
            var s = AimMetricsAggregator.Aggregate(list);
            Assert.AreEqual(5f, s.AvgAimSpeedDegPerSec, 0.001f, "幅值 = sqrt(yaw² + pitch²)");
        }

        [Test]
        public void Collector_IgnoresInvalidDt_AndResetsOnBeginSession()
        {
            var collector = new AimSampleCollector();
            collector.BeginSession();
            Assert.AreEqual(-1f, collector.Collect().AvgAimSpeedDegPerSec, "空会话 → 哨兵 -1");
            collector.Record(0f, new Vector2(50f, 0f));    // 零 dt 帧：跳过
            collector.Record(-0.016f, new Vector2(50f, 0f)); // 负 dt 帧：跳过
            Assert.AreEqual(-1f, collector.Collect().AvgAimSpeedDegPerSec, "无效帧不应产生样本");
            collector.Record(0.016f, new Vector2(1.6f, 0f));   // yawVel = 100 deg/s
            collector.Record(0.016f, new Vector2(1.6f, 0f));   // yawVel = 100 deg/s
            var s = collector.Collect();
            Assert.AreEqual(100f, s.AvgAimSpeedDegPerSec, 0.001f, "yawVel = lookDelta.x / dt");
            Assert.AreEqual(1f, s.AimSmoothness01, 0.0001f, "恒速序列平滑度满分");
            collector.BeginSession();   // 新开局清缓冲
            Assert.AreEqual(-1f, collector.Collect().AvgAimSpeedDegPerSec, "BeginSession 应清空上一局样本");
        }
    }
}
