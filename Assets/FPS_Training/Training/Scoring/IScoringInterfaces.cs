using System.Collections.Generic;
using FPS_Training.Core.Combat;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Targets;

namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 计分系统接口
    /// </summary>
    public interface IScoringSystem
    {
        void Reset();
        void RegisterHit(ITarget target, HitResult hit);
        void RegisterMiss();
        void RegisterKill();
        /// <summary>
        /// 手雷击杀（2026-10-20 战术对抗）。**只计击杀、不计入命中率分母**——
        /// 手雷不是"射击"，塞进 TotalShots 会把命中率稀释成不可比的口径（历史 PB 全部失真）。
        /// </summary>
        void RegisterGrenadeKill();
        TrainingScore GetScore();
    }

    /// <summary>
    /// 训练会话接口
    /// </summary>
    public interface ITrainingSession
    {
        void Start(ITrainingMode mode, TrainingModeConfig config);
        void Tick(float deltaTime);
        void End();
        TrainingSessionResult Result { get; }
        bool IsRunning { get; }
        event System.Action<ITrainingMode> OnSessionStarted;
        event System.Action<TrainingSessionResult> OnSessionEnded;
        /// <summary>当前训练模式（供死亡通知等访问）</summary>
        ITrainingMode Mode { get; }
    }
}
