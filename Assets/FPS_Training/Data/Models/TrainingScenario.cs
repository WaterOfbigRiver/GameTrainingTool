using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 训练场景（任务）技能分类
    /// </summary>
    public enum ScenarioCategory
    {
        Click,   // 点击定位
        Flick,   // 快速甩枪
        Track,   // 跟枪
        Micro,   // 微操
        Comprehensive // 综合战术（整体多样训练）
    }

    /// <summary>
    /// 训练场景（任务库条目）。
    /// 纯数据模型，只持有基元字段与模式标识，避免 Data 层反向依赖 Training 层。
    /// 实际 TrainingModeConfig 由 Boot 层在启动时按这些字段组装。
    /// </summary>
    [Serializable]
    public class TrainingScenario
    {
        public string ModeId;        // static / flick / track / longrange
        public string DisplayName;   // 中文显示名
        public ScenarioCategory Category;
        public int Difficulty;       // 1~5
        public string Description;   // 任务说明
        public string Author;        // 作者（内置为 "FPS_Training Tool"）
        public int TargetCount;      // 0 表示沿用模式默认
        public float DurationSec;    // 0 表示沿用模式默认
        public float TargetSpeed;    // 0 表示沿用模式默认
        public float TargetSize;     // 0 表示沿用模式默认
        public float SpawnDistance;  // 0 表示沿用模式默认
        // ---- 生成手感参数（与 SpawnDistance 同风格：0 表示沿用模式默认）----
        // 为什么：默认生成扇形半角 70° 超出 90° FOV（±45°）的视野范围，约 1/3 靶在屏外，
        // 反应靶 1.2s 窗口内来不及找；按场景收窄扇形/放宽窗口才能同时保住难度与公平。
        public float SpawnArcHalfDeg;  // 生成扇形半角（度）；0 表示沿用模式默认
        public float ReflexWindowSec;  // 反应靶停留窗口（秒）；仅 reflex 模式消费，0 表示沿用模式默认
        // ---- 波浪补靶（2026-10-18 自测精度项）：默认全 0 = 旧行为（击杀即补满）----
        // 由 Boot 层 ScenarioToConfig 透传为 CustomParams，模式层（TrainingModeBase）写入 SpawnConfig。
        /// <summary>波浪补靶节奏（秒）：>0 时靶死后按该间隔逐个补回（带随机抖动），场上会有看得见的消长；
        /// 场上活靶 ≤ MinAlive 时跳过延迟立即补。0 = 击杀即补满（旧行为）。</summary>
        public float RespawnDelaySec;
        /// <summary>波浪补靶保底：场上活靶数低于该值时立即快速补（保证始终有靶可打）。仅 RespawnDelaySec>0 生效。</summary>
        public int MinAlive;
        /// <summary>本局投放总额度（含初始投放）：投满后不再新增靶，"打完额度即清场"。0 = 不限。</summary>
        public int DeployQuota;
        /// <summary>
        /// 靶行为覆盖（M1 镜像靶）："mirror" = 位移与玩家移动同向、"antimirror" = 反向；
        /// 空 = 沿用模式默认（既有 17 条场景不填此字段，行为零变更）。
        /// Data 层不依赖 Training 层，故存字符串由 Boot 层解析（与 EndType/GoalKind 同风格）。
        /// </summary>
        public string TargetBehavior;
        /// <summary>
        /// 地图绑定（2026-10-19 自定义地图系统）：地图 ID（MapLibrary 里的 id）；
        /// 空 = 沿用现状（comprehensive 模式→综合战场布局，其余→标准竞技场布局）。
        /// ID 查不到时回落默认布局并告警，绝不黑屏（与 TargetBehavior 同风格：Data 层存字符串）。
        /// </summary>
        public string MapId;
        /// <summary>
        /// 乱斗敌人档位（2026-10-20 战术对抗）："recruit" / "veteran" / "elite"。
        /// 空 = 沿用模式默认（老兵档）。Data 层不依赖 Training 层，故存字符串由 Boot 层解析
        /// （与 TargetBehavior / MapId 同风格），外置 scenarios.json 缺此字段时行为不变。
        /// </summary>
        public string EnemyTier;

        // ---- 统一结束规则（三分法）基元字段 ----
        // Data 层不依赖 Training 层（见类注释），故此处只存基元；由 Boot 层 ScenarioToConfig 解析为 TrainingEndRule。
        /// <summary>"Timed"(默认) / "Goal" / "Survival"；空或无法识别一律按 Timed 处理（旧行为不变）</summary>
        public string EndType;
        /// <summary>Goal 用目标类型："Kills" / "Accuracy" / "Combo" / "ReactionUnder" / "TimedKills"</summary>
        public string GoalKind;
        /// <summary>Goal 阈值：Kills 个数 / Accuracy 0~1 / Combo 数 / ReactionUnder(ms) / TimedKills 个数</summary>
        public float GoalValue;
        /// <summary>Timed/Goal 时限（秒）；0 = 沿用 DurationSec 兜底</summary>
        public float TimeLimit;
        /// <summary>Survival 命数（复活次数）；0 = 单命即死。复活已实装（B7：阵亡消耗命数，回满血+回出生点+清场），命数耗尽即结算</summary>
        public int Lives;
        /// <summary>Survival 兜底最长时长（秒）；0 = 不兜底（建议配 1800 防无限局）</summary>
        public float SoftCapSec;

        public static string CategoryLabel(ScenarioCategory c)
        {
            switch (c)
            {
                case ScenarioCategory.Click: return "点击定位";
                case ScenarioCategory.Flick: return "快速甩枪";
                case ScenarioCategory.Track: return "跟枪";
                case ScenarioCategory.Micro: return "微操";
                case ScenarioCategory.Comprehensive: return "综合战术";
                default: return "其他";
            }
        }
    }
}
