using System;

namespace FPS_Training.Core.Time
{
    /// <summary>
    /// 时间服务接口
    /// </summary>
    public interface ITimeService
    {
        float ElapsedSeconds { get; }
        bool IsPaused { get; }
        void StartTimer();
        void StopTimer();
        void ResetTimer();
        void Pause();
        void Resume();
        void Tick(float deltaTime);
        /// <summary>到时则停止计时（到时判定本身由 TrainingModeBase.Tick 轮询 ElapsedSeconds 完成，
        /// 事件式通知已移除：OnTimerEnd 全工程无订阅者，属死代码）。</summary>
        void CheckEnd(float durationSec);
    }
}
