using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Aim
{
    /// <summary>
    /// 瞄准指标纯函数聚合器（M3，与 MirrorBehavior/AggressiveFireModel 同风格）：
    /// 输入帧序列 → 输出三指标汇总，无状态无 IO，便于门禁直接断言。
    ///
    /// 指标定义（AimMetricsAggregatorTests 固化）：
    /// - 幅值 = sqrt(yawVel² + pitchVel²)；活跃帧 = 幅值 > 0.01（静止帧剔除，
    ///   避免瞄准间歇把均值/方差拉向"完全没动"造成失真）；
    /// - 平均角速度 = 活跃帧幅值均值；峰值 = 活跃帧幅值最大值（甩枪瞬间速度）；
    /// - 平滑度 = 1/(1+方差/10000)：角速度总体方差（deg²/s²）越大越抖，
    ///   恒速跟踪 → 1.0，均值 200 全幅摆动（方差 10000）→ 0.5。
    /// 无活跃帧（空样本/纯观察局）→ 全哨兵 -1。
    /// </summary>
    public static class AimMetricsAggregator
    {
        /// <summary>活跃帧判定阈值（deg/s）：低于此值视为未移动鼠标（含手抖噪声）。</summary>
        private const float ActiveThreshold = 0.01f;
        /// <summary>平滑度归一化分母（deg²/s²）：方差达到此值时平滑度降到 0.5。</summary>
        private const float SmoothnessNorm = 10000f;

        public static AimMetricsSummary Aggregate(IReadOnlyList<AimFrameSample> frames)
        {
            if (frames == null || frames.Count == 0) return AimMetricsSummary.Sentinel();

            int active = 0;
            float sum = 0f, peak = 0f;
            foreach (var f in frames)
            {
                float mag = Magnitude(f);
                if (mag <= ActiveThreshold) continue;
                active++;
                sum += mag;
                if (mag > peak) peak = mag;
            }
            if (active == 0) return AimMetricsSummary.Sentinel();

            float avg = sum / active;
            // 总体方差（除以 N 而非 N-1）：衡量"这局整体抖不抖"，非样本估计
            float varAcc = 0f;
            foreach (var f in frames)
            {
                float mag = Magnitude(f);
                if (mag <= ActiveThreshold) continue;
                float d = mag - avg;
                varAcc += d * d;
            }
            float variance = varAcc / active;
            float smoothness = 1f / (1f + variance / SmoothnessNorm);

            return new AimMetricsSummary
            {
                AvgAimSpeedDegPerSec = avg,
                AimSmoothness01 = smoothness,
                PeakAimSpeedDegPerSec = peak,
            };
        }

        private static float Magnitude(AimFrameSample f)
        {
            return Mathf.Sqrt(f.YawVel * f.YawVel + f.PitchVel * f.PitchVel);
        }
    }
}
