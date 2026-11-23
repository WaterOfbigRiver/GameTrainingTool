using System;
using UnityEngine;

namespace FPS_Training.Core.Time
{
    /// <summary>
    /// 时间服务实现
    /// </summary>
    public class TimeService : ITimeService
    {
        private float _elapsed;
        private bool _running;
        private bool _paused;

        public float ElapsedSeconds => _elapsed;
        public bool IsPaused => _paused;

        public void StartTimer()
        {
            _elapsed = 0f;
            _running = true;
            _paused = false;
        }

        public void StopTimer()
        {
            _running = false;
        }

        public void ResetTimer()
        {
            _elapsed = 0f;
        }

        public void Pause()
        {
            _paused = true;
        }

        public void Resume()
        {
            _paused = false;
        }

        /// <summary>
        /// 每帧推进计时（由外部驱动）
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!_running || _paused) return;
            _elapsed += deltaTime;
        }

        /// <summary>
        /// 到达指定时长则停止计时。到时的业务判定由调用方（TrainingModeBase.Tick）轮询
        /// ElapsedSeconds 完成；原有的 OnTimerEnd 事件全工程无订阅者，已删除（死代码）。
        /// </summary>
        public void CheckEnd(float durationSec)
        {
            if (_running && !_paused && _elapsed >= durationSec)
                _running = false;
        }
    }
}
