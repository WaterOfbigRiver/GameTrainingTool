namespace FPS_Training.Training.Scoring
{
    /// <summary>
    /// 统一训练结果状态（取代仅综合战术使用的 WinLoseState，覆盖三类结束语义）。
    /// </summary>
    public enum OutcomeState
    {
        /// <summary>正常完成（限时到 / 对抗软上限到，中性结束）</summary>
        Completed = 0,
        /// <summary>达成目标 / 生存达标 → 胜利</summary>
        Victory,
        /// <summary>未达标 / 非对抗模式阵亡 → 失败</summary>
        Defeat,
        /// <summary>限时到但未达成目标 → 超时失败</summary>
        Timeout,
        /// <summary>对抗中被击杀（命数耗尽）→ 阵亡</summary>
        Killed,
        /// <summary>主动退出 / 放弃（不弹结算）</summary>
        Abandoned
    }
}
