using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 单轮训练记录（POCO，可 JSON 序列化）
    /// </summary>
    [Serializable]
    public class SessionRecord
    {
        public string Id;
        public string ModeId;
        public int Score;
        public float Accuracy;
        public float AvgReactionMs;
        public int TotalShots;
        public int Hits;
        public int MaxCombo;   // 本局最高连击（连击维度用；旧记录缺省为 0）
        public int Kills;      // 击杀数（效率/KPS 维度用；旧记录缺省为 0）
        public string WeaponId; // 本局使用武器（T8：追溯非基准配置的成绩；旧记录缺省 null，展示层兜底 "-"）
        public float DurationSec;
        public long TimestampUnix;
        // ---- 细粒度瞄准指标（M3；-1 = 无数据哨兵：旧 JSON 无这三字段，JsonUtility 保留
        // 字段初始化器值 -1，展示层判有效用 >= 0；0 是合法数据）----
        public float AvgAimSpeedDegPerSec = -1f;   // 平均瞄准角速度（deg/s，活跃帧均值）
        public float AimSmoothness01 = -1f;        // 瞄准平滑度 0~1（角速度方差归一化）
        public float PeakAimSpeedDegPerSec = -1f;  // 峰值角速度（deg/s，甩枪瞬间）

        public SessionRecord()
        {
            Id = Guid.NewGuid().ToString("N");
            TimestampUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        public DateTime Timestamp => DateTimeOffset.FromUnixTimeSeconds(TimestampUnix).UtcDateTime;
    }
}
