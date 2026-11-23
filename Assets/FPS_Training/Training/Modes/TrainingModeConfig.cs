using System.Collections.Generic;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 训练模式配置
    /// </summary>
    public struct TrainingModeConfig
    {
        public int TargetCount;
        public float DurationSec;
        public float TargetSpeed;
        public float TargetSize;
        public float SpawnDistance;
        public Dictionary<string, object> CustomParams;
        /// <summary>统一结束规则（三分法）。默认 Timed；TimeLimit=0 时回落 DurationSec，旧行为不变。</summary>
        public TrainingEndRule EndRule;

        public static TrainingModeConfig Default => new TrainingModeConfig
        {
            TargetCount = 10,
            DurationSec = 60,
            TargetSpeed = 3,
            TargetSize = 1,
            SpawnDistance = 15,
            CustomParams = null
        };
    }
}
