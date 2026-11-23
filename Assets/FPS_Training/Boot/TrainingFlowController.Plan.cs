using System;
using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Debugging;
using FPS_Training.Data.Models;
using FPS_Training.Training.Modes;

namespace FPS_Training.Boot
{
    /// <summary>
    /// TrainingFlowController 的训练计划（串场）推进：StartPlan（装载并启动计划，按配装开局）/
    /// OnPlanStepStarted（每节开局，独立小节收口）/ ApplyParameterOverrides·ApplyEndRuleOverrides
    /// （步骤参数与结束规则覆盖解析，Data 层不依赖 Training 层故在 Boot 层做字典透传）/
    /// OnPlanCompleted（整计划完成回菜单）。字段、Init 与暂停/死亡/退出流程定义在主文件，
    /// 开局管线在 TrainingFlowController.SessionStart.cs，会话结束结算在 TrainingFlowController.SessionEnd.cs。
    /// </summary>
    public partial class TrainingFlowController
    {
        public void StartPlan(string planId)
        {
            if (_configLoader == null) return;
            var plan = _configLoader.LoadPlan(planId);
            if (plan == null)
            {
                GameDebugger.Error("Boot", $"StartPlan('{planId}'): LoadPlan 返回 null");
                return;
            }
            GameDebugger.Section($"StartPlan: planId={planId} 步骤数={plan.Steps?.Count.ToString() ?? "?"} planName='{plan.Name}' planDifficulty={plan.Difficulty} sessionRunning={_session != null && _session.IsRunning}");
            _inPlan = true;
            // 2026-10-12 修复"训练计划开局是手枪 7 发"：计划路径此前从不 Equip，
            // 玩家拿的是 WeaponService 构造函数默认装备的手枪（MagSize=7）。
            // 与 StartTraining 对齐：开局按配装装备长枪槽 1、补满备弹、槽位栏复位；
            // 步骤之间仍由 OnPlanStepStarted 的 RefreshHudSlots 保留玩家手动切枪的结果。
            _weaponSwitch?.ApplyAmmoPolicy();
            _weapon?.RefillReserves();
            var planStartWeapon = (_settings != null && _settings.Loadout != null)
                ? _settings.Loadout.SlotAt(0)
                : WeaponCatalog.Get("rifle");
            _weapon?.Equip(planStartWeapon ?? WeaponCatalog.Get("pistol"));
            _weaponSwitch?.ResetSlotState();
            _planRunner.StartPlan(plan);
        }

        public void OnPlanStepStarted(TrainingPlanStep step)
        {
            if (step == null) return;
            var mode = ResolveMode(step.ModeId);
            if (mode == null) { GameDebugger.Error("Boot", $"计划步骤 mode='{step.ModeId}' 解析失败，跳过该步"); _planRunner.NextStep(); return; }
            _currentModeId = step.ModeId;
            var config = TrainingModeConfig.Default;
            if (step.DurationSec > 0) config.DurationSec = step.DurationSec;
            // 方案 C 增强：消费计划步骤的参数覆盖（如综合战术步骤精确套用场景库标准场景的靶量/尺寸/速度/距离）
            ApplyParameterOverrides(ref config, step.ParameterOverrides);
            ApplyEndRuleOverrides(ref config, step.ParameterOverrides);   // C13：串场每节可自带结束规则
            GameDebugger.Section($"[OnPlanStepStarted] 初始化: mode={step.ModeId} duration={step.DurationSec}s inPlan={_inPlan} sessionRunning={_session != null && _session.IsRunning} 计划已走步数=待PlanRunner统计");
            // 2026-10-12 修复：计划步骤切换时若旧会话还在跑（极少：手动推进/极短步骤时间到了），
            // 强停必须抑制结算——否则上一步的结算面板会漏进新一步的开局过程。
            if (_session.IsRunning)
            {
                _suppressResult = true;
                _session.End();
            }
            // 串场每一步是独立小节：重置生命值，避免上一节（尤其含攻击型靶的步骤）残血进入下一节。
            // 注：串场共享同一片场地，故此处不重建 Arena / 不重置配装（与 StartTraining 的完整准备有意区分）。
            // 2026-10-18 补满备弹：StartPlan 只在计划开局补一次，多步长计划后程弹尽只剩匕首
            // （用户反馈"已经没有任何子弹了，只有一个匕首了"）。只补备弹不动玩家手动切枪的选择。
            _registry.Resolve<IPlayerHealth>()?.Reset();
            _weapon?.RefillReserves();
            _session.Start(mode, config);
            // 2026-10-12 修复：训练计划第一次进入时底部武器栏（"枪的背包"）不显示——
            // 根因是 OnPlanStepStarted 从未调过 _weaponSwitch.ResetSlotState()（它是唯一调
            // SetWeaponSlots 铺底部槽位栏的方法），而"第二次进去才有"是因为玩家先做过
            // 非计划训练调用过 ResetSlotState，残留的 _weaponSlotDefs 让 BuildUI 在语言切换
            // 重建时得以回填。改用 RefreshHudSlots 推槽位但不重置 _lastSlotIndex，保留玩家
            // 步骤间手动切枪的结果。
            _weaponSwitch?.RefreshHudSlots();
            // 顶部"武器: X"标签：计划步骤不重置当前装备，但保险刷新一次文本（保持 HUD 同步）
            _hud?.SetWeapon(_weapon != null && _weapon.CurrentWeapon != null ? _weapon.CurrentWeapon.DisplayName : "手枪");
            // 统一 UI 收尾：与 StartTraining 走同一路径，确保"一进新局"是干净的
            // （清掉缓存的上局结果、重置 paused、刷新 HUD 计时/提示/准星/输入锁）。
            ApplySessionUiStart(config, LocalizedModeLabel(step.ModeId), "OnPlanStepStarted");
            _navigator?.NavigateTo("TrainingHUD");
        }

        /// <summary>把计划步骤的参数覆盖（TargetCount/TargetSpeed/TargetSize/SpawnDistance）透传到 config，
        /// 使综合战术等步骤能精确套用场景库具体场景的参数而非模式默认。</summary>
        private static void ApplyParameterOverrides(ref TrainingModeConfig c, Dictionary<string, object> o)
        {
            if (o == null) return;
            if (o.TryGetValue("TargetCount", out var tc) && ToFloat(tc, out var f1) && f1 > 0) c.TargetCount = (int)f1;
            if (o.TryGetValue("TargetSpeed", out var ts) && ToFloat(ts, out var f2)) c.TargetSpeed = f2;
            if (o.TryGetValue("TargetSize", out var tsi) && ToFloat(tsi, out var f3)) c.TargetSize = f3;
            if (o.TryGetValue("SpawnDistance", out var sd) && ToFloat(sd, out var f4)) c.SpawnDistance = f4;
        }

        /// <summary>
        /// C13：训练计划每一步可自带结束规则（与场景库同语义，走 ParameterOverrides 字典），
        /// 使串场每节能独立定义 Goal / Survival / Timed。未配置回落 Timed（沿用步骤时长），既有计划零变更。
        /// 支持键：EndType / GoalKind / GoalValue / TimeLimit / Lives / SoftCapSec。
        /// </summary>
        private static void ApplyEndRuleOverrides(ref TrainingModeConfig c, Dictionary<string, object> o)
        {
            if (o == null) return;
            if (!o.TryGetValue("EndType", out var et)) return;
            string typeRaw = et != null ? et.ToString() : null;
            if (string.IsNullOrEmpty(typeRaw)) return;
            var t = typeRaw.Trim();

            if (t.Equals("Goal", StringComparison.OrdinalIgnoreCase))
            {
                string kindRaw = null;
                if (o.TryGetValue("GoalKind", out var gk) && gk != null) kindRaw = gk.ToString();
                float goalValue = 0f;
                if (o.TryGetValue("GoalValue", out var gv) && ToFloat(gv, out var gvf)) goalValue = gvf;
                float timeLimit = 0f;
                if (o.TryGetValue("TimeLimit", out var tl) && ToFloat(tl, out var tlf) && tlf > 0f) timeLimit = tlf;
                // TimeLimit 未配则以步骤时长兜底（达标=Victory，超时=Defeat）
                c.EndRule = TrainingEndRule.Goal(ParseGoalKind(kindRaw), goalValue, timeLimit > 0f ? timeLimit : c.DurationSec);
                GameDebugger.Event("Boot", $"计划步骤结束规则=Goal: kind={c.EndRule.GoalKind} 阈值={goalValue} 时限={c.EndRule.TimeLimit}s");
                return;
            }
            if (t.Equals("Survival", StringComparison.OrdinalIgnoreCase))
            {
                int lives = 0;
                if (o.TryGetValue("Lives", out var lv) && ToFloat(lv, out var lvf)) lives = (int)lvf;
                float cap = 0f;
                if (o.TryGetValue("SoftCapSec", out var sc) && ToFloat(sc, out var scf)) cap = scf;
                c.EndRule = TrainingEndRule.Survival(lives, cap);
                GameDebugger.Event("Boot", $"计划步骤结束规则=Survival: 命数={lives} 软上限={(cap > 0f ? cap.ToString("F0") + "s" : "不兜底")}");
                return;
            }
            float tl2 = 0f;
            if (o.TryGetValue("TimeLimit", out var tl3) && ToFloat(tl3, out var t3) && t3 > 0f) tl2 = t3;
            c.EndRule = TrainingEndRule.Timed(tl2);   // 0 -> 基类回落 DurationSec（旧行为）
        }

        private static bool ToFloat(object v, out float f)
        {
            if (v is float ff) { f = ff; return true; }
            if (v is int ii) { f = ii; return true; }
            if (v is double dd) { f = (float)dd; return true; }
            return float.TryParse(v?.ToString(), out f);
        }

        public void OnPlanCompleted(TrainingPlanDefinition plan)
        {
            _inPlan = false;
            _crosshairSvc?.Hide();
            _input?.SetLockState(false);
            _navigator?.NavigateTo("MainMenu");
        }

        /// <summary>
        /// 计划串场（2026-10-18）：玩家在步结算面板点"下一步"后推进。
        /// 非计划局"下一步"按钮本就隐藏（ShowResult 每次重置），此处兜底忽略并告警。
        /// 末步推进触发 <see cref="OnPlanCompleted"/> 回主菜单。
        /// </summary>
        public void OnPlanStepAdvanceConfirmed()
        {
            _hud?.SetPlanAdvanceVisible(false);
            if (!_inPlan)
            {
                GameDebugger.Warn("Boot", "下一步推进被忽略：当前不在训练计划中");
                return;
            }
            GameDebugger.Event("Boot", "计划串场：玩家确认下一步，推进 PlanRunner");
            _planRunner.NextStep();
        }
    }
}
