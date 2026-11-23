using System;

namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 计分快照
    /// </summary>
    public struct TrainingScore
    {
        public int TotalShots;
        public int Hits;
        public int Kills;      // 击杀数（靶体被消灭；综合战术胜负判定用）
        /// <summary>手雷击杀数（2026-10-20 战术对抗；不进命中率分母，单独展示）</summary>
        public int GrenadeKills;
        public float Accuracy;
        public float AvgReactionMs;
        public int Score;
        public int Combo;      // 当前连击（连续命中未中断）
        public int MaxCombo;   // 本局最高连击
        public float Kps;       // 击杀效率（Kills/DurationSec，每秒击杀数）

        public static TrainingScore Zero => new TrainingScore
        {
            TotalShots = 0, Hits = 0, Kills = 0, GrenadeKills = 0, Accuracy = 0, AvgReactionMs = 0,
            Score = 0, Combo = 0, MaxCombo = 0, Kps = 0
        };
    }

    /// <summary>
    /// 训练会话结果
    /// </summary>
    public struct TrainingSessionResult
    {
        public string ModeId;
        public TrainingScore Score;
        public float DurationSec;
        public DateTime Timestamp;
        public OutcomeState OutcomeState; // 统一结果状态（三分法；默认 Completed；综合战术胜负亦由 Evaluate 直接给出）
        // ---- 细粒度瞄准指标（M3；struct 默认 0，但只在 TrainingSession.End 构造并
        // 由采集器显式赋值（无数据写 -1），结算面板读 Result 前必有 End 赋值）----
        public float AvgAimSpeedDegPerSec;   // 平均瞄准角速度（deg/s）；-1 = 无数据
        public float AimSmoothness01;        // 瞄准平滑度 0~1；-1 = 无数据
        public float PeakAimSpeedDegPerSec;  // 峰值角速度（deg/s）；-1 = 无数据
    }
}
