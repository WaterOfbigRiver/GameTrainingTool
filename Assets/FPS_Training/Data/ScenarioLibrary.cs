using System.Collections.Generic;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Data
{
    /// <summary>
    /// 内置训练场景（任务）库。
    /// 作为场景浏览器的数据源；新增任务只需在此追加条目，无需改动 UI 与 Boot 接线。
    /// </summary>
    public static class ScenarioLibrary
    {
        // T4 配置外置第一刀（2026-10-16）：此表降级为回落默认；运行时优先读 StreamingAssets/config/scenarios.json
        private static readonly List<TrainingScenario> _builtin = new List<TrainingScenario>
        {
            new TrainingScenario
            {
                ModeId = "static", DisplayName = "静态定位靶", Category = ScenarioCategory.Click,
                Difficulty = 1, Description = "固定靶位，训练基础定位精度与开镜节奏。", Author = "FPS_Training Tool",
                TargetCount = 10, DurationSec = 60, TargetSpeed = 0, TargetSize = 1, SpawnDistance = 15
            },
            new TrainingScenario
            {
                ModeId = "static", DisplayName = "反应急停", Category = ScenarioCategory.Click,
                Difficulty = 3, Description = "小靶快速闪现，训练瞬时反应与急停定位。", Author = "FPS_Training Tool",
                TargetCount = 14, DurationSec = 60, TargetSpeed = 0, TargetSize = 0.6f, SpawnDistance = 18
            },
            new TrainingScenario
            {
                ModeId = "flick", DisplayName = "六目标急停", Category = ScenarioCategory.Flick,
                Difficulty = 2, Description = "靶体在多个点位快速闪现，训练甩枪定位。", Author = "FPS_Training Tool",
                TargetCount = 8, DurationSec = 90, TargetSpeed = 0, TargetSize = 1, SpawnDistance = 16,
                SpawnArcHalfDeg = 55
            },
            new TrainingScenario
            {
                ModeId = "flick", DisplayName = "多角度甩枪", Category = ScenarioCategory.Flick,
                Difficulty = 3, Description = "大跨度角度甩枪，提升大范围转移精度。", Author = "FPS_Training Tool",
                TargetCount = 10, DurationSec = 90, TargetSpeed = 0, TargetSize = 0.8f, SpawnDistance = 20,
                SpawnArcHalfDeg = 55
            },
            new TrainingScenario
            {
                ModeId = "track", DisplayName = "直线跟枪", Category = ScenarioCategory.Track,
                Difficulty = 2, Description = "靶体直线匀速移动，训练持续跟枪稳定性。", Author = "FPS_Training Tool",
                TargetCount = 6, DurationSec = 120, TargetSpeed = 4, TargetSize = 1.2f, SpawnDistance = 16
            },
            new TrainingScenario
            {
                ModeId = "track", DisplayName = "圆周跟枪", Category = ScenarioCategory.Track,
                Difficulty = 3, Description = "靶体绕圈移动，训练曲线轨迹跟随。", Author = "FPS_Training Tool",
                TargetCount = 6, DurationSec = 120, TargetSpeed = 5, TargetSize = 1.1f, SpawnDistance = 16
            },
            // M1 镜像 / 反镜像跟枪靶（2026-10-17）：位移由玩家移动驱动，两处内容须与外置
            // scenarios.json 完全一致（外置缺失/损坏时回落本表，行为不变）。
            new TrainingScenario
            {
                ModeId = "track", DisplayName = "镜像跟枪靶", Category = ScenarioCategory.Track,
                Difficulty = 3, Description = "靶体按你的移动同向位移：你动它动、你停它停，练边移动边跟枪的身法协调。", Author = "FPS_Training Tool",
                TargetCount = 6, DurationSec = 120, TargetSpeed = 4, TargetSize = 1.2f, SpawnDistance = 16,
                TargetBehavior = "mirror"
            },
            new TrainingScenario
            {
                ModeId = "track", DisplayName = "反镜像跟枪靶", Category = ScenarioCategory.Track,
                Difficulty = 4, Description = "靶体按你的移动反向位移：你往左它往右，逼你练身体移动时手部反向补枪的精细控制。", Author = "FPS_Training Tool",
                TargetCount = 6, DurationSec = 120, TargetSpeed = 4, TargetSize = 1.2f, SpawnDistance = 16,
                TargetBehavior = "antimirror"
            },
            new TrainingScenario
            {
                ModeId = "longrange", DisplayName = "长距离变速跟枪", Category = ScenarioCategory.Track,
                Difficulty = 4, Description = "三角洲专项：超远距离变速目标，极限跟枪。", Author = "FPS_Training Tool",
                TargetCount = 5, DurationSec = 150, TargetSpeed = 0, TargetSize = 0.5f, SpawnDistance = 0
            },
            new TrainingScenario
            {
                ModeId = "static", DisplayName = "微操点射", Category = ScenarioCategory.Micro,
                Difficulty = 2, Description = "密集小靶点射，训练精细微调控制。", Author = "FPS_Training Tool",
                TargetCount = 16, DurationSec = 90, TargetSpeed = 0, TargetSize = 0.5f, SpawnDistance = 14
            },
            new TrainingScenario
            {
                ModeId = "reflex", DisplayName = "瞬现反应靶", Category = ScenarioCategory.Click,
                Difficulty = 3, Description = "靶体逐个瞬现、短暂停留后消失，训练瞬时反应与急停定位（命中即记反应时）。", Author = "FPS_Training Tool",
                TargetCount = 1, DurationSec = 90, TargetSpeed = 0, TargetSize = 0.8f, SpawnDistance = 14,
                SpawnArcHalfDeg = 45, ReflexWindowSec = 1.4f
            },
            new TrainingScenario
            {
                ModeId = "reflex", DisplayName = "极限反应靶", Category = ScenarioCategory.Flick,
                Difficulty = 4, Description = "更短停留窗口的瞬现靶，逼近人类反应极限，适合反应专项突破。", Author = "FPS_Training Tool",
                TargetCount = 1, DurationSec = 90, TargetSpeed = 0, TargetSize = 0.7f, SpawnDistance = 18,
                SpawnArcHalfDeg = 45, ReflexWindowSec = 1.0f
            },
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "综合战术·标准", Category = ScenarioCategory.Comprehensive,
                Difficulty = 3, TargetCount = 16, DurationSec = 0, TargetSpeed = 5f, TargetSize = 0.7f,
                SpawnDistance = 26, Author = "FPS_Training Tool",
                Description = "综合多样战场：站/蹲/趴 + 移动/快速/横向/探头/攻击型靶混编，配合树木·岩石·箱子·斜坡·窗框·地坑等密集障碍，整体实战感知训练。时长在设置中可调（默认5分钟）。"
            },
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "综合战术·高强度", Category = ScenarioCategory.Comprehensive,
                Difficulty = 5, TargetCount = 24, DurationSec = 0, TargetSpeed = 7f, TargetSize = 0.6f,
                SpawnDistance = 28, Author = "FPS_Training Tool",
                Description = "高强度综合：靶更多更快更小，攻击型占比提升，障碍密布，强调走位·占位·压制与火力对抗。时长在设置中可调（默认5分钟）。"
            },
            // ---- 三张新地图场景（2026-10-19 自定义地图系统：MapId 绑定 MapLibrary 内置地图） ----
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "综合战术·沙漠小镇", Category = ScenarioCategory.Comprehensive,
                Difficulty = 3, TargetCount = 16, DurationSec = 0, TargetSpeed = 5f, TargetSize = 0.7f,
                SpawnDistance = 26, Author = "FPS_Training Tool", MapId = "desert_town",
                Description = "城镇 CQB：正西房屋群形成窄巷（夹缝穿行·借窗射击），正前开阔靶区仅矮墙两道，车辆一静一动堵巷口。时长在设置中可调（默认5分钟）。"
            },
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "综合战术·对称靶场", Category = ScenarioCategory.Comprehensive,
                Difficulty = 2, TargetCount = 14, DurationSec = 0, TargetSpeed = 4f, TargetSize = 0.9f,
                SpawnDistance = 24, Author = "FPS_Training Tool", MapId = "symmetric_range",
                Description = "规则竞技：全周每 60° 一组矮墙+石柱+木箱对称铺开，无动态物、视线干净——最接近纯瞄准训练的综合场。时长在设置中可调（默认5分钟）。"
            },
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "综合战术·废墟前哨", Category = ScenarioCategory.Comprehensive,
                Difficulty = 4, TargetCount = 18, DurationSec = 0, TargetSpeed = 5f, TargetSize = 0.7f,
                SpawnDistance = 26, Author = "FPS_Training Tool", MapId = "ruin_outpost",
                Description = "野战综合：弹坑与土丘起伏地形为主，车辆 3 台 + 马 2 匹多速巡环，障碍密度高、视线碎，考验移动中索敌。时长在设置中可调（默认5分钟）。"
            },
            // ---- 三分法示例场景（Goal / Survival），用于验收统一结束规则 ----
            new TrainingScenario
            {
                ModeId = "static", DisplayName = "击杀达标·30杀", Category = ScenarioCategory.Click,
                Difficulty = 3, Author = "FPS_Training Tool",
                TargetCount = 10, DurationSec = 120, TargetSpeed = 0, TargetSize = 1, SpawnDistance = 15,
                EndType = "Goal", GoalKind = "Kills", GoalValue = 30,
                Description = "目标型：120 秒内击杀 30 个靶即达成（胜利），达标瞬间出结果；时限到仍未达标判未达成。"
            },
            new TrainingScenario
            {
                ModeId = "flick", DisplayName = "限时击杀·90秒20杀", Category = ScenarioCategory.Flick,
                Difficulty = 4, Author = "FPS_Training Tool",
                TargetCount = 8, DurationSec = 0, TargetSpeed = 0, TargetSize = 1, SpawnDistance = 16,
                SpawnArcHalfDeg = 55,
                EndType = "Goal", GoalKind = "TimedKills", GoalValue = 20, TimeLimit = 90,
                Description = "目标+时限双触发：90 秒内击杀 20 个闪现靶即胜利，时间到未达标判未达成。"
            },
            new TrainingScenario
            {
                ModeId = "comprehensive", DisplayName = "生存对抗·3命", Category = ScenarioCategory.Comprehensive,
                Difficulty = 5, Author = "FPS_Training Tool",
                TargetCount = 16, DurationSec = 0, TargetSpeed = 5f, TargetSize = 0.7f, SpawnDistance = 26,
                EndType = "Survival", Lives = 3, SoftCapSec = 1800,
                Description = "对抗型（无限时）：按命数结算，阵亡后回出生点复活（命数-1），命数耗尽即结算；软上限 30 分钟兜底强制结算。"
            },
            // ---- 拯救人质（战术识别）：匪徒混在人群中，标记会阶段性消失 ----
            new TrainingScenario
            {
                ModeId = "hostage", DisplayName = "拯救人质·标准", Category = ScenarioCategory.Comprehensive,
                Difficulty = 4, Author = "FPS_Training Tool",
                TargetCount = 9, DurationSec = 300, TargetSpeed = 0, TargetSize = 1f, SpawnDistance = 18,
                EndType = "Goal", GoalKind = "Kills", GoalValue = 3,
                Description = "战术识别：3 名匪徒混在 6 名无辜者中，匪徒标记会阶段性消失（隐藏时与无辜者同色）、部分会劫持人质当肉盾，且会朝你开火。5 分钟内击杀全部匪徒且零误伤即胜利；误伤无辜或超时未清剿即失败。"
            },
            new TrainingScenario
            {
                ModeId = "hostage", DisplayName = "拯救人质·高压", Category = ScenarioCategory.Comprehensive,
                Difficulty = 5, Author = "FPS_Training Tool",
                TargetCount = 15, DurationSec = 300, TargetSpeed = 0, TargetSize = 0.9f, SpawnDistance = 20,
                EndType = "Goal", GoalKind = "Kills", GoalValue = 5,
                Description = "高压版：5 名匪徒混入 10 名无辜者，人群更密集、分辨更难、火力更凶。同样要求 5 分钟内清剿且零误伤。"
            },
            // ---- 战术对抗 · 大乱斗（2026-10-20）：全员战术 AI 敌人，会躲掩体/扔雷/丢烟/抢血包/包抄 ----
            new TrainingScenario
            {
                ModeId = "skirmish", DisplayName = "战术对抗·新兵场", Category = ScenarioCategory.Comprehensive,
                Difficulty = 3, Author = "FPS_Training Tool",
                EndType = "Time", DurationSec = 180, TargetCount = 5, TargetSpeed = 3.5f, TargetSize = 1f, SpawnDistance = 24,
                EnemyTier = "recruit", MapId = "desert_town",
                Description = "全员战术敌人（新兵档）：会找掩体、边打边走位，但反应慢、枪法一般、不用道具。场上撒有血包与手雷补给，3 分钟内尽可能多清剿。"
            },
            new TrainingScenario
            {
                ModeId = "skirmish", DisplayName = "战术对抗·老兵场", Category = ScenarioCategory.Comprehensive,
                Difficulty = 4, Author = "FPS_Training Tool",
                EndType = "Time", DurationSec = 180, TargetCount = 6, TargetSpeed = 4f, TargetSize = 1f, SpawnDistance = 26,
                EnemyTier = "veteran", MapId = "ruin_outpost",
                Description = "全员战术敌人（老兵档）：会朝你扔手雷逼位、残血会丢烟撤退、未被发现时绕侧翼包抄，边打边横向走位。场上撒有血包与补给，3 分钟内尽可能多清剿。"
            },
            new TrainingScenario
            {
                ModeId = "skirmish", DisplayName = "战术对抗·精英场", Category = ScenarioCategory.Comprehensive,
                Difficulty = 5, Author = "FPS_Training Tool",
                TargetCount = 7, DurationSec = 0, TargetSpeed = 4.5f, TargetSize = 1f, SpawnDistance = 28,
                EnemyTier = "elite", MapId = "ruin_outpost",
                EndType = "Survival", Lives = 3, SoftCapSec = 1800,
                Description = "全员战术敌人（精英档）：手雷 + 烟雾 + 残血抢血包 + 包抄全套手段，反应极快、枪法准。生存制：3 条命，阵亡消耗一条并回出生点复活，命数耗尽即结算。"
            }
        };

        /// <summary>全部训练场景（外置 JSON 优先，缺失/损坏/版本不符回落内置默认表）。</summary>
        public static IReadOnlyList<TrainingScenario> All
        {
            get
            {
                if (_all != null) return _all;
                // 异步平台（WebGL/Android）：优先用启动预载结果（见 ExternalConfigPreloader）
                if (StreamingAssetsReader.IsAsyncPlatform)
                {
                    _all = ExternalConfigCache.Scenarios ?? _builtin;
                    if (ExternalConfigCache.Scenarios == null)
                        Debug.LogWarning($"[ScenarioLibrary] 异步平台未预载到 scenarios.json，回落内置默认表（{_builtin.Count} 条）");
                    return _all;
                }
                if (ExternalScenarioConfig.TryLoadFromFile(out var external, out var error))
                {
                    _all = external;
                    Debug.Log($"[ScenarioLibrary] 已加载外置场景库 {external.Count} 条（StreamingAssets/config/scenarios.json）");
                }
                else
                {
                    _all = _builtin;
                    Debug.LogWarning($"[ScenarioLibrary] 外置场景库不可用，回落内置默认表（{_builtin.Count} 条）：{error}");
                }
                return _all;
            }
        }

        private static List<TrainingScenario> _all;
    }
}
