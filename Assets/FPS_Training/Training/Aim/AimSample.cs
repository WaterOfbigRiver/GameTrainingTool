using System;
using System.Collections.Generic;

namespace FPS_Training.Training.Aim
{
    /// <summary>
    /// 单帧瞄准样本（M3 细粒度瞄准数据）。
    /// 角速度 = 帧鼠标增量 / 帧时长（deg/s），与 FPSController.TickMovement 同源同帧：
    /// yaw 取 lookDelta.x/dt（右转为正）、pitch 取 -lookDelta.y/dt（抬头为正，与 Euler X 同号）。
    /// 指标全部基于合成幅值统计，符号不影响结果，保留符号便于后续刀位扩展。
    /// </summary>
    public struct AimFrameSample
    {
        public float YawVel;    // 水平角速度 deg/s（右转为正）
        public float PitchVel;  // 垂直角速度 deg/s（抬头为正）
    }

    /// <summary>
    /// 一局瞄准指标汇总（三项均可落盘/展示；-1 = 无数据哨兵：空会话/纯观察局，
    /// 展示层显示 "--"、趋势图过滤该记录。注意 0 是合法数据，判有效用 >= 0）。
    /// </summary>
    [Serializable]
    public class AimMetricsSummary
    {
        public float AvgAimSpeedDegPerSec = -1f;    // 活跃帧合成幅值均值
        public float AimSmoothness01 = -1f;         // 瞄准平滑度 0~1（1/(1+方差/10000)，方差 0 → 1.0）
        public float PeakAimSpeedDegPerSec = -1f;   // 活跃帧合成幅值最大值（甩枪峰值）

        public static AimMetricsSummary Sentinel()
        {
            return new AimMetricsSummary { AvgAimSpeedDegPerSec = -1f, AimSmoothness01 = -1f, PeakAimSpeedDegPerSec = -1f };
        }
    }

    /// <summary>聚合器输入契约：只读帧序列（已换算为 deg/s）。</summary>
    public interface IAimSampleSource
    {
        IReadOnlyList<AimFrameSample> Frames { get; }
    }
}
