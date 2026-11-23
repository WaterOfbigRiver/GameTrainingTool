using System;
using System.Collections.Generic;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 训练计划单步
    /// </summary>
    [Serializable]
    public class TrainingPlanStep
    {
        public string ModeId;
        public float DurationSec;
        public Dictionary<string, object> ParameterOverrides;
    }

    /// <summary>
    /// 训练计划定义
    /// </summary>
    [Serializable]
    public class TrainingPlanDefinition
    {
        public string Id;
        public string Name;
        public string Description;
        public List<TrainingPlanStep> Steps;
        public int Difficulty;

        public TrainingPlanDefinition()
        {
            Steps = new List<TrainingPlanStep>();
        }
    }
}
