using FPS_Training.Debugging;

namespace FPS_Training.Core.Time
{
    /// <summary>
    /// 全局「世界冻结」开关（暂停菜单用）。
    ///
    /// 背景：本作暂停只做两件事——停会话计时（<c>ITimeService.Pause</c>）与解锁鼠标，
    /// 且刻意不使用 <c>Time.timeScale = 0</c>（那会连带停掉物理、协程与 HUD 动画）。
    /// 但场上的动态物体（<c>Target</c> 靶体、<c>SceneProp</c> 车辆/马匹）是激活态 MonoBehaviour，
    /// Unity 每帧照调它们的 <c>Update()</c>——结果是按 Esc 打开暂停菜单后：
    /// 移动靶继续跑位、攻击型靶继续转身开火（经 <c>Target.OnPlayerDamaged</c> 扣血）、
    /// 车辆继续行驶并按周期撞人扣血，而玩家鼠标已解锁无法还击，会被活活打死在暂停界面里。
    ///
    /// 故引入本开关：由 <c>TrainingFlowController</c> 在暂停/恢复时唯一维护，
    /// 场上动态物体在 Update 首行读 <see cref="IsPaused"/> 自行挂起。
    /// 使用静态开关（而非往每个物体注入依赖）与既有 <c>Target.PlayerTransform</c> 等
    /// 静态接线同风格——对象池创建的物体在 DI 就绪前就可能已激活，无法依赖容器。
    ///
    /// 注意：<c>SetPaused</c> 必须与 <c>TrainingFlowController</c> 的 <c>_paused</c> 同起同落，
    /// 否则会出现「暂停标志已清、世界却仍冻结」的残留，故那里用统一的 SetPausedState 收口。
    /// </summary>
    public static class GamePause
    {
        private static bool _paused;

        /// <summary>世界是否处于冻结态（暂停菜单打开中）。冻结期间场上动态物体的 Update 应直接返回。</summary>
        public static bool IsPaused => _paused;

        /// <summary>切换冻结态。幂等（同值重复调用不写日志，避免刷屏）。</summary>
        public static void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            GameDebugger.Event("Pause", paused
                ? "世界冻结：靶体 / 车辆 / 马匹等场上动态物体的 Update 挂起（暂停中不再移动、不再开火、不再撞人扣血）"
                : "世界恢复：场上动态物体的 Update 恢复推进");
        }
    }
}
