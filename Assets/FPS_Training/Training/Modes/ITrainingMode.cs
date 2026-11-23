using FPS_Training.Training.Scoring;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 训练模式接口（策略模式核心扩展点）
    /// </summary>
    public interface ITrainingMode
    {
        string ModeId { get; }
        string DisplayName { get; }
        void Initialize(TrainingModeConfig config);
        void Start();
        void Tick(float deltaTime);
        void End();
        TrainingSessionResult GetResult();
        bool IsCompleted { get; }

        /// <summary>本局总靶额上限（如 flick 的 TargetCount×3）；0 = 无配额限制（HUD 剩余栏不显示分母）</summary>
        int TotalQuota { get; }
        /// <summary>HUD「剩余」分子口径：-1 = 回落瞬时活靶；自管节奏模式（如 Flick）覆写为已投放数（2026-10-20 F1）</summary>
        int DisplayDeployedCount { get; }
        /// <summary>玩家阵亡通知（由 TrainingFlowController 在死亡缓冲前调用，仅置标记，不立即结束）</summary>
        void NotifyPlayerDeath();
        /// <summary>玩家主动结束/放弃（C9）：置 OutcomeState=Abandoned，由调用方 End() 弹结算。仅置标记，不立即结束。</summary>
        void NotifyAbandon();
        /// <summary>
        /// B7 命数/复活：本次阵亡是否还有剩余命数可复活（Survival 且命数未耗尽时消耗一条命并返回 true）。
        /// 返回 false = 命数耗尽或本局非 Survival，由调用方走死亡缓冲 + 结算。
        /// </summary>
        bool TryConsumeRevive();
        /// <summary>剩余可复活命数（Survival）；非 Survival 恒为 0。</summary>
        int LivesRemaining { get; }
        /// <summary>Goal 类目标的进度提示文本（如"目标 击杀 12/30"）；非 Goal 类返回空串（HUD 据此隐藏该行）。</summary>
        string GoalProgressText();
        /// <summary>
        /// 误伤无辜者通知（人质救援模式用）。由 TrainingSession 在玩家命中 Civilian 靶时调用；
        /// 具体判负/容错由模式自己决定（普通模式没有无辜者，基类空实现即可）。
        /// </summary>
        void NotifyCivilianHit();
    }
}
