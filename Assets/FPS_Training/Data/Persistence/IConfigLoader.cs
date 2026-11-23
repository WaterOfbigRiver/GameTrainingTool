using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 配置加载器接口
    /// </summary>
    public interface IConfigLoader
    {
        GameSettings LoadSettings();
        void SaveSettings(GameSettings settings);
        TrainingPlanDefinition LoadPlan(string planId);
        IReadOnlyList<TrainingPlanDefinition> LoadAllPlans();
    }
}
