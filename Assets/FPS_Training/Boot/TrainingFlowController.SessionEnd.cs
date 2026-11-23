using FPS_Training.Core.Character;
using FPS_Training.Debugging;
using FPS_Training.Data.Persistence;
using FPS_Training.Training.Scoring;
using FPS_Training.Data.Models;

namespace FPS_Training.Boot
{
    /// <summary>
    /// TrainingFlowController 的会话收尾与结算：OnSessionEnded（结算面板/本局总结/综合胜负判定/
    /// 计划串场推进钩子）与 ReleaseSessionUi（会话 UI 收尾，供抑制结算流程——标准化自测——
    /// 在整轮结束后自行调用）。开局管线在 TrainingFlowController.SessionStart.cs，
    /// 暂停恢复/退出流程定义在主文件，训练计划串场在 TrainingFlowController.Plan.cs。
    /// </summary>
    public partial class TrainingFlowController
    {
        /// <summary>
        /// 会话 UI 收尾（解锁鼠标+藏准星+倍镜复位+HUD 恢复）。
        /// 供抑制结算的流程（标准化自测）在整轮结束后自行调用：抑制场景下 OnSessionEnded
        /// 不做收尾（2026-10-14 修复），责任转移到整轮结束点。幂等，可与 OnSessionEnded 的
        /// 非抑制收尾重复执行而不产生副作用。
        /// </summary>
        public void ReleaseSessionUi()
        {
            _crosshairSvc?.Hide();
            _input?.SetLockState(false);
            SetPausedState(false);
            _scope.Reset();
            _hud?.SetPaused(false);
            GameDebugger.Event("Boot", "会话收尾 ReleaseSessionUi: 准星隐藏+鼠标解锁+倍镜复位（抑制结算流程的整轮结束点）");
        }

        public void OnSessionEnded(TrainingSessionResult result)
        {
            GameDebugger.Phase("Boot", $"会话结束 OnSessionEnded: mode={result.ModeId} 时长={result.DurationSec.ToString("F1")}s inPlan={_inPlan} suppressResult={_suppressResult} suppressExternal={SuppressResultExternal}");
            // 【修复 2026-10-14】"解锁+藏准星+倍镜复位"这套收尾本服务于"回菜单/弹结算"场景，
            // 必须只在真正回到非会话 UI 时执行。原实现无条件先执行，而 SuppressResultExternal
            // 只挡结算面板——自测/计划段间切换时事件顺序是"上一段结束处理"晚于"下一段开局"，
            // 迟到的收尾会把刚开好的新局砸成无输入状态：日志实锤（FPS_Training_debug_20261014_195946）
            // t=45.083s 精度段开局同帧 SetLockState(True->False) → 玩家不能转向、准星消失。
            // 抑制场景下跳过收尾：新开局的 ApplySessionUiStart 会完整重设 锁定/准星/倍镜/HUD。
            bool suppressed = _suppressResult || SuppressResultExternal;
            if (!suppressed)
            {
                _crosshairSvc?.Hide();
                _input?.SetLockState(false);
                SetPausedState(false);
                _scope.Reset();   // 会话结束复位倍镜，避免菜单仍处放大状态
                _hud?.SetPaused(false);
            }
            if (_inPlan)
            {
                // 2026-10-18 修复"计划串场每步结束直接跳下一步、结算面板永不见"：
                // 旧实现 _suppressResult=true + 同帧 NextStep()，玩家只看到"倒计时结束又重新倒计时"
                // （000740 日志实锤：track 240s 结束与 longrange 开局同一时间戳）。
                // 现改为：先弹本步结算（上方非抑制收尾已解锁鼠标），玩家点"下一步"才推进。
                ShowPlanStepResult(result);
                return;
            }
            // 综合战术：按剩余血量 + 击杀数判定胜负（仅该模式；直接产出统一 OutcomeState，T5⑤ 删 WinLoseState 双轨）
            if (result.ModeId == "comprehensive")
            {
                result.OutcomeState = ComprehensiveOutcomeEvaluator.Evaluate(result, _registry.Resolve<IPlayerHealth>());
            }

            // 本局总结（训练后排查的主入口）：一局一行，含全程关键指标与本局异常计数。
            // ERROR/WARN 计数非 0 时，回日志搜 [ERROR] / [WARN ] 即可定位出问题的那一帧。
            GameDebugger.Event("Boot",
                $"【本局总结】mode={result.ModeId} 时长={result.DurationSec.ToString("F1")}s | "
                + $"命中 {result.Score.Hits}/{result.Score.TotalShots} 命中率={(result.Score.Accuracy * 100f).ToString("F1")}% "
                + $"连击最高={result.Score.MaxCombo} 击杀={result.Score.Kills} 反应={result.Score.AvgReactionMs.ToString("F0")}ms 得分={result.Score.Score} | "
                + $"结果={result.OutcomeState} | 累计 ERROR={GameDebugger.ErrorCount} WARN={GameDebugger.WarnCount}（进程内，非本局） | 日志={GameDebugger.LogPath}");

            if (!_suppressResult && !SuppressResultExternal)
            {
                _audio?.PlayResult();
                int? prevBest = PreviousBestOf(result);
                GameDebugger.Event("Boot", $"展示结算面板: mode={result.ModeId} 本局={result.Score.Score} 此前最佳={(prevBest.HasValue ? prevBest.Value.ToString() : "无记录")}");
                _hud?.ShowResult(result, prevBest);
            }
            _suppressResult = false;
        }

        /// <summary>计算「此前」最佳（排除本局刚写入的记录）：同模式历史最高分。</summary>
        private int? PreviousBestOf(TrainingSessionResult result)
        {
            int? prevBest = null;
            var repo = _registry.Resolve<ISessionRepository>();
            var byMode = repo.GetByMode(result.ModeId);
            foreach (var r in byMode)
                if (r.Timestamp < result.Timestamp && (prevBest == null || r.Score > prevBest.Value))
                    prevBest = r.Score;
            return prevBest;
        }

        /// <summary>
        /// 计划串场（2026-10-18）：弹出本步结算面板并显示"下一步"按钮。
        /// 推进由 <see cref="OnPlanStepAdvanceConfirmed"/>（结算面板按钮回调）触发，
        /// 不再同帧自动 NextStep——玩家能看到每步成绩，配装/备弹维持到点"下一步"为止。
        /// </summary>
        private void ShowPlanStepResult(TrainingSessionResult result)
        {
            int? prevBest = PreviousBestOf(result);
            GameDebugger.Event("Boot", $"计划步结算: mode={result.ModeId} 本局={result.Score.Score} 此前最佳={(prevBest.HasValue ? prevBest.Value.ToString() : "无记录")}");
            _hud?.ShowResult(result, prevBest);
            _hud?.SetPlanAdvanceVisible(true);
        }
    }
}
