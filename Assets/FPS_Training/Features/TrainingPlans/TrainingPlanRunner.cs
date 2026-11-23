using System;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.TrainingPlans
{
    /// <summary>
    /// 训练计划执行器实现
    /// </summary>
    public class TrainingPlanRunner : ITrainingPlanRunner
    {
        private TrainingPlanDefinition _plan;
        private int _stepIndex;
        private bool _running;

        public TrainingPlanDefinition CurrentPlan => _plan;
        public int CurrentStepIndex => _stepIndex;
        public bool IsRunning => _running;

        public event Action<TrainingPlanStep> OnStepStarted;
        public event Action<TrainingPlanDefinition> OnPlanCompleted;

        public void StartPlan(TrainingPlanDefinition plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (plan.Steps == null || plan.Steps.Count == 0)
                throw new ArgumentException("训练计划无步骤", nameof(plan));

            _plan = plan;
            _stepIndex = 0;
            _running = true;
            StartStep();
        }

        public void NextStep()
        {
            if (!_running) return;
            _stepIndex++;
            if (_stepIndex >= _plan.Steps.Count)
            {
                _running = false;
                OnPlanCompleted?.Invoke(_plan);
                return;
            }
            StartStep();
        }

        public void Abort()
        {
            _running = false;
        }

        private void StartStep()
        {
            var step = _plan.Steps[_stepIndex];
            OnStepStarted?.Invoke(step);
        }
    }
}
