using System;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.TrainingPlans
{
    /// <summary>
    /// 训练计划执行器接口
    /// </summary>
    public interface ITrainingPlanRunner
    {
        void StartPlan(TrainingPlanDefinition plan);
        void NextStep();
        void Abort();
        TrainingPlanDefinition CurrentPlan { get; }
        int CurrentStepIndex { get; }
        bool IsRunning { get; }
        event Action<TrainingPlanStep> OnStepStarted;
        event Action<TrainingPlanDefinition> OnPlanCompleted;
    }
}
