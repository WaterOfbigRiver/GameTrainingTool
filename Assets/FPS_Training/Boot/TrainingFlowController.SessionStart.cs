using System;
using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Debugging;
using FPS_Training.Data.Models;
using FPS_Training.Features.GameProfiles;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Environment;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// TrainingFlowController 的开局管线：StartTraining（场景开局）/ ScenarioToConfig（场景→配置组装，
    /// 含游戏预设联动）/ BuildEndRule·ParseGoalKind（结束规则三分法解析）/ EndRuleDisplaySeconds /
    /// MakeFallbackScenario / ResolveMode（模式解析）/ LocalizedModeLabel / ApplySessionUiStart（开局 UI 统一收口）。
    /// 字段、Init 与死亡缓冲/暂停恢复/退出流程定义在主文件，会话结束结算在 TrainingFlowController.SessionEnd.cs，
    /// 训练计划串场在 TrainingFlowController.Plan.cs。
    /// </summary>
    public partial class TrainingFlowController
    {
        /// <summary>
        /// 清掉上一局遗留的战术物件（手雷 / 烟团 / 拾取物）。
        /// 走 IsRegistered 守卫：这两个系统是本次新增的，注册表里缺席时静默跳过，
        /// 不因为漏注册就抛 InvalidOperationException 打断开局。
        /// </summary>
        private void ClearTacticalSystems()
        {
            if (_registry.IsRegistered<IThrowableSystem>())
                _registry.Resolve<IThrowableSystem>()?.Clear();
            if (_registry.IsRegistered<IPickupSystem>())
                _registry.Resolve<IPickupSystem>()?.Clear();
        }

        /// <summary>
        /// 按场景（任务）配置启动一局训练。支持模式：static / flick / track / longrange / reflex
        /// </summary>
        public void StartTraining(TrainingScenario sc)
        {
            if (_session == null || sc == null)
            {
                GameDebugger.Error("Boot", $"StartTraining 被拦截: session={_session != null} scenario={sc != null}");
                return;
            }
            GameDebugger.Phase("Boot", $"开局 StartTraining: scenario='{sc.DisplayName}' mode={sc.ModeId} category={sc.Category} difficulty={sc.Difficulty}");
            if (_session.IsRunning)
            {
                // 2026-10-12 修复"一进新局就弹出上局结算"：强停旧会话必须抑制结算——
                // 否则 End() 同步触发 OnSessionEnded → ShowResult(上局结果) + 结算音，
                // 上局的结算面板/音效会漏进新一局的开局过程。
                GameDebugger.Event("Boot", "新会话启动前旧会话仍在运行，先 End()（抑制结算面板）");
                _suppressResult = true;
                _session.End();
            }
            var mode = ResolveMode(sc.ModeId);
            if (mode == null)
            {
                GameDebugger.Error("Boot", $"ResolveMode('{sc.ModeId}') 返回 null，训练无法启动");
                return;
            }
            _currentModeId = sc.ModeId;
            _currentScenario = sc;
            _scope.InitScopes();   // 开局重置倍镜为腰射、按最新设置刷新镜头列表
            // 先布置实战环境（掩体/障碍/房屋/车辆/马匹），再启动会话生成靶体，
            // 避免掩体在靶体之后生成而压在靶上（P1 修复：原顺序为 session.Start → BuildArena）。
            if (_controller != null)
            {
                // 每局（含"重新开始"）先把玩家送回出生点、朝向 +Z：环境始终按 +Z 朝向围绕
                // 出生点铺设，若上一局玩家已走开/转身就重建场地，会出现"场地在身后/侧方、
                // 掩体朝向错位"。传送必须先于 BuildArena（场地以相机位置为锚点）。
                _controller.Teleport(new Vector3(0f, 0.9f, 0f), Quaternion.identity);
                if (_env == null) _env = new EnvironmentField(_ownerTransform);
                // 综合模式铺设密集多样障碍（树/石/箱/坡/窗/坑 + 掩体/房屋/车辆/马）；其余模式用标准稀疏布局
                // 2026-10-19 自定义地图：场景绑定 MapId 时按地图定义布景（MapLibrary 外置优先）；
                // 未绑定/查不到 → 回落旧双布局（comprehensive 判断），既有 17 条场景行为零变更。
                bool comprehensive = _currentModeId == "comprehensive";
                var map = string.IsNullOrEmpty(sc.MapId) ? null : MapLibrary.Find(sc.MapId);
                if (!string.IsNullOrEmpty(sc.MapId) && map == null)
                    Debug.LogWarning($"[TrainingFlow] 地图「{sc.MapId}」未在地图库找到，回落默认布局");
                if (map != null) _env.BuildArena(_controller.CameraTransform.position, 0f, map);
                else _env.BuildArena(_controller.CameraTransform.position, 0f, comprehensive);
            }
            // 2026-10-12 修复：HP 重置原先埋在 if (_controller != null) 块内——控制器引用失效时
            // 上一局残血会带进新局（用户截图：开局得分 0 却显示 HP 99/100）。移出条件块，
            // 并在 ApplySessionUiStart（统一开局收口）再兜底重置一次，保证"开新局 = 满血"。
            _registry.Resolve<IPlayerHealth>()?.Reset();
            // 2026-10-20 战术对抗：换局先给战术系统清场——
            // 否则上一局没炸的手雷 / 还在飘的烟 / 没捡完的血包会整体漏进新一局。
            ClearTacticalSystems();
            var cfg = ScenarioToConfig(sc);
            GameDebugger.Event("Boot", $"环境重建完成，启动会话 | cfg: dur={cfg.DurationSec}s count={cfg.TargetCount} speed={cfg.TargetSpeed} size={cfg.TargetSize} dist={cfg.SpawnDistance} | 玩家起点 pos={GameDebugger.Fmt(_controller?.CameraTransform.position ?? Vector3.zero)} fwd={GameDebugger.Fmt(_controller?.CameraTransform.forward ?? Vector3.zero)}");
            _hud?.SetTimerDuration(EndRuleDisplaySeconds(cfg));   // 先设倒计时（玩家可见"还剩多久结束"），再 Start 会话
            _session.Start(mode, cfg);
            // 2026-10-20 战术对抗：开局发手雷/烟雾。2026-10-22 背包按场景记忆：传入场景名做覆盖键
            if (_registry.IsRegistered<GadgetController>())
                _registry.Resolve<GadgetController>()?.SetupForScenario(cfg, _currentModeId, sc != null ? sc.DisplayName : null);
            // 按配装开局：默认拿长枪槽 1，备弹按设置补满
            _weaponSwitch.ApplyAmmoPolicy();
            _weapon?.RefillReserves();
            var startWeapon = (_settings != null && _settings.Loadout != null)
                ? _settings.Loadout.SlotAt(0)
                : WeaponCatalog.Get("rifle");
            _weapon?.Equip(startWeapon ?? WeaponCatalog.Get("pistol"));
            _weaponSwitch.ResetSlotState();
            _hud?.SetWeapon(_weapon != null ? _weapon.CurrentWeapon.DisplayName : "手枪");
            // 统一 UI 收尾（HUD 提示/准星/输入/清结算/重置 paused），与 OnPlanStepStarted 共用同一路径
            ApplySessionUiStart(cfg, sc != null ? Localization.Tr(sc.DisplayName) : LocalizedModeLabel(_currentModeId), "StartTraining");
        }

        /// <summary>
        /// 由场景配置组装训练参数（基元覆盖项 > 0 时生效，否则沿用模式默认）
        /// </summary>
        private TrainingModeConfig ScenarioToConfig(TrainingScenario sc)
        {
            // M2 按游戏预设联动：进局组装点叠加——已选目标游戏时对场景「0 = 沿用默认」字段
            // 填充预设值（产新实例，不改写场景库注册表对象）；未选/查不到预设时原样返回零改动。
            var effSc = GameProfileApplier.ApplyScenarioOverride(sc, _settings);
            // 2026-10-20 训练库自定义人质局劫匪人数（0=沿用场景默认）。HostageRescueMode 口径：
            // 匪徒数 = EndRule.GoalValue、无辜者 = TargetCount − 匪徒数（UI 侧已按 [1, TargetCount-1] 钳制）。
            // ApplyScenarioOverride 未选游戏预设时原样返回注册表对象——覆盖必须在克隆副本上改，防污染场景库。
            if (_currentModeId == "hostage" && _settings != null && _settings.HostageTerroristCount > 0)
            {
                effSc = GameProfileApplier.CloneScenario(effSc);
                effSc.GoalValue = _settings.HostageTerroristCount;
                GameDebugger.Event("Boot", $"劫匪人数覆盖: {_settings.HostageTerroristCount}（场景默认 {sc.GoalValue}）");
            }
            var c = TrainingModeConfig.Default;
            if (effSc.TargetCount > 0) c.TargetCount = effSc.TargetCount;
            // 时长优先级：
            //  · 综合模式：优先取设置项 ComprehensiveDurationSec（默认 5 分钟，可在设置页自定义）；该值为 0 才回退到场景/默认。
            //  · 其它模式：场景显式配置 > 全局默认设置(TrainingDurationSec) > 模式默认(60s)
            if (_currentModeId == "comprehensive")
            {
                c.DurationSec = (_settings != null && _settings.ComprehensiveDurationSec > 0)
                    ? _settings.ComprehensiveDurationSec
                    : (effSc.DurationSec > 0 ? effSc.DurationSec : TrainingModeConfig.Default.DurationSec);
            }
            else
            {
                c.DurationSec = effSc.DurationSec > 0
                    ? effSc.DurationSec
                    : (_settings != null && _settings.TrainingDurationSec > 0
                        ? _settings.TrainingDurationSec
                        : TrainingModeConfig.Default.DurationSec);
            }
            if (effSc.TargetSpeed > 0) c.TargetSpeed = effSc.TargetSpeed;
            if (effSc.TargetSize > 0) c.TargetSize = effSc.TargetSize;
            if (effSc.SpawnDistance > 0) c.SpawnDistance = effSc.SpawnDistance;
            // 生成手感参数：场景显式配置（>0）时经 CustomParams 下发给模式层——
            // Data 层不依赖 Training 层，故不能直接改 SpawnConfig，只能走字典透传。
            if (effSc.SpawnArcHalfDeg > 0f || effSc.ReflexWindowSec > 0f
                || effSc.RespawnDelaySec > 0f || effSc.MinAlive > 0 || effSc.DeployQuota > 0)
            {
                c.CustomParams = c.CustomParams ?? new Dictionary<string, object>();
                if (effSc.SpawnArcHalfDeg > 0f) c.CustomParams["arc"] = effSc.SpawnArcHalfDeg;
                if (effSc.ReflexWindowSec > 0f) c.CustomParams["window"] = effSc.ReflexWindowSec;
                // 波浪补靶（2026-10-18 自测精度项）：补靶节奏/保底线/投放额度
                if (effSc.RespawnDelaySec > 0f) c.CustomParams["respawnDelay"] = effSc.RespawnDelaySec;
                if (effSc.MinAlive > 0) c.CustomParams["minAlive"] = (float)effSc.MinAlive;
                if (effSc.DeployQuota > 0) c.CustomParams["deployQuota"] = (float)effSc.DeployQuota;
            }
            // M1 镜像靶：靶行为覆盖（mirror / antimirror）。空 = 沿用模式默认，既有场景零行为变更。
            if (!string.IsNullOrEmpty(effSc.TargetBehavior))
            {
                c.CustomParams = c.CustomParams ?? new Dictionary<string, object>();
                c.CustomParams["behavior"] = effSc.TargetBehavior;
                GameDebugger.Event("Boot", $"场景靶行为覆盖: {effSc.TargetBehavior}（镜像/反镜像由玩家移动驱动）");
            }
            // 2026-10-20 战术对抗：乱斗敌人档位（recruit/veteran/elite）。空 = 模式默认（老兵）。
            if (!string.IsNullOrEmpty(effSc.EnemyTier))
            {
                c.CustomParams = c.CustomParams ?? new Dictionary<string, object>();
                c.CustomParams["enemy_tier"] = effSc.EnemyTier;
                GameDebugger.Event("Boot", $"乱斗敌人档位: {effSc.EnemyTier}");
            }
            c.EndRule = BuildEndRule(effSc, c.DurationSec);
            return c;
        }

        /// <summary>
        /// 由场景基元字段组装统一结束规则（三分法）。Data 层不依赖 Training 层，故在 Boot 层解析。
        /// 未配置 / 无法识别一律回落 Timed（沿用旧 DurationSec 行为），保证既有场景零行为变更。
        /// </summary>
        private static TrainingEndRule BuildEndRule(TrainingScenario sc, float fallbackDurationSec)
        {
            string t = (sc.EndType ?? "").Trim();
            if (t.Equals("Goal", StringComparison.OrdinalIgnoreCase))
            {
                var kind = ParseGoalKind(sc.GoalKind);
                // TimeLimit>0 用显式时限；否则以场景时长兜底（达标=Victory，超时=Defeat）
                float limit = sc.TimeLimit > 0f ? sc.TimeLimit : fallbackDurationSec;
                GameDebugger.Event("Boot", $"结束规则=Goal: kind={kind} 阈值={sc.GoalValue} 时限={limit}s");
                return TrainingEndRule.Goal(kind, sc.GoalValue, limit);
            }
            if (t.Equals("Survival", StringComparison.OrdinalIgnoreCase))
            {
                GameDebugger.Event("Boot", $"结束规则=Survival: 命数={sc.Lives} 软上限={(sc.SoftCapSec > 0f ? sc.SoftCapSec.ToString("F0") + "s" : "不兜底")}");
                return TrainingEndRule.Survival(sc.Lives, sc.SoftCapSec);
            }
            // Timed：TimeLimit=0 时基类回落 Config.DurationSec（旧行为完全一致）
            return TrainingEndRule.Timed(sc.TimeLimit > 0f ? sc.TimeLimit : 0f);
        }

        /// <summary>目标类型字符串 -> 枚举；无法识别/未配置回落 Kills（最常用）。</summary>
        private static GoalKind ParseGoalKind(string raw)
        {
            string k = (raw ?? "").Trim();
            if (k.Equals("Accuracy", StringComparison.OrdinalIgnoreCase)) return GoalKind.Accuracy;
            if (k.Equals("Combo", StringComparison.OrdinalIgnoreCase)) return GoalKind.Combo;
            if (k.Equals("ReactionUnder", StringComparison.OrdinalIgnoreCase)) return GoalKind.ReactionUnder;
            if (k.Equals("TimedKills", StringComparison.OrdinalIgnoreCase)) return GoalKind.TimedKills;
            return GoalKind.Kills;
        }

        /// <summary>
        /// HUD 倒计时显示时长：Timed/Goal 显示时限；Survival 有软上限显示软上限，无则传 0
        /// （TrainingHUDView 对 &lt;=0 保持正计时），避免误导玩家"到点会结束"。
        /// </summary>
        public static float EndRuleDisplaySeconds(TrainingModeConfig cfg)
        {
            var r = cfg.EndRule;
            if (r.Type == TrainingEndType.Survival) return r.SoftCapSec > 0f ? r.SoftCapSec : 0f;
            return r.TimeLimit > 0f ? r.TimeLimit : cfg.DurationSec;
        }

        private static TrainingScenario MakeFallbackScenario(string modeId) => new TrainingScenario
        {
            ModeId = modeId,
            DisplayName = modeId,
            Category = ScenarioCategory.Click,
            Difficulty = 1,
            Author = "FPS_Training Tool"
        };

        private ITrainingMode ResolveMode(string modeId)
        {
            switch (modeId)
            {
                case "flick": return _registry.Resolve<FlickTargetMode>();
                case "track": return _registry.Resolve<TrackTargetMode>();
                case "longrange": return _registry.Resolve<LongRangeTrackMode>();
                case "reflex": return _registry.Resolve<ReactionTargetMode>();
                case "comprehensive": return _registry.Resolve<ComprehensiveMode>();
                case "hostage": return _registry.Resolve<HostageRescueMode>();
                // 2026-10-20 战术对抗 · 大乱斗
                case "skirmish": return _registry.Resolve<SkirmishMode>();
                default: return _registry.Resolve<StaticTargetMode>();
            }
        }

        /// <summary>按 ModeId 取场景库首个匹配的本地化显示名（DisplayNames 已是语言包 key）；找不到回退原始 id。</summary>
        private static string LocalizedModeLabel(string modeId)
        {
            var all = ScenarioLibrary.All;
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].ModeId, modeId, StringComparison.Ordinal))
                    return Localization.Tr(all[i].DisplayName);
            return modeId;
        }

        /// <summary>
        /// StartTraining 与 OnPlanStepStarted 共用，杜绝两路开局 HUD 状态漂移。
        /// 2026-10-12：计划步骤切换、计划→新计划、以及任何"上一局结算面板仍可见就开新局"的路径，
        /// 都会让 HideResult 不够（统计页"返回"会再弹出来）。统一在开局收口处 ClearResult。
        /// </summary>
        private void ApplySessionUiStart(TrainingModeConfig cfg, string scenePrompt, string source)
        {
            _hud?.SetTimerDuration(EndRuleDisplaySeconds(cfg));   // Goal/Survival 按结束规则显示（Survival 无软上限 -> 正计时）
            _hud?.SetScenePrompt(scenePrompt ?? _currentModeId);
            _hud?.SetGoalProgress(string.Empty);   // 开局先清空目标进度：新局首帧由主循环按 EndRule 重新下发，避免上一局的"12/30"残留
            // 准星是否显示由 HUD 配置（crosshair 组件开关）决定
            bool crossOn = true;
            if (_settings != null && _settings.HudComponents != null)
                foreach (var c in _settings.HudComponents)
                    if (c.Id == "crosshair") { crossOn = c.Enabled; break; }
            if (_crosshairSvc != null) { if (crossOn) _crosshairSvc.Show(); else _crosshairSvc.Hide(); }
            _input?.SetLockState(true);
            SetPausedState(false);   // 开局强制解冻：杜绝上一局在暂停态退出留下的世界冻结残留
            _time?.Resume();         // 防御：时间服务若残留暂停（上一局暂停态退出路径遗漏 Resume），开局统一恢复
            _suppressResult = false;
            _hud?.ClearResult();
            _hud?.SetPaused(false);
            // 2026-10-12 兜底：任何"开新局"（StartTraining / OnPlanStepStarted）在此统一重置 HP，
            // 杜绝上一局残血/尸血带进新局（重置后日志恒显示 100/100，若不是则说明 Reset 链路断了）。
            _registry.Resolve<IPlayerHealth>()?.Reset();
            var hp = _registry.Resolve<IPlayerHealth>();
            int hpCur = hp != null ? Mathf.CeilToInt(hp.Hp) : 0;
            int hpMax = hp != null ? Mathf.CeilToInt(hp.MaxHp) : 0;
            GameDebugger.Section(
                $"[{source}] 初始化: mode={_currentModeId} dur={cfg.DurationSec}s targets={cfg.TargetCount} speed={cfg.TargetSpeed} size={cfg.TargetSize} dist={cfg.SpawnDistance} 提示='{scenePrompt ?? _currentModeId}' HP={hpCur}/{hpMax} 鼠标锁定=true 暂停={_paused} 准星={crossOn}");
        }
    }
}
