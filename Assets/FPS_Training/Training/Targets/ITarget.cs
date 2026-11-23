using System;
using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 靶体移动/行为类型
    /// </summary>
    public enum TargetBehavior
    {
        Static,  // 静态（不动）
        Linear,  // 直线移动
        Wander,  // 随机游走的移动
        Fast,    // 快速移动（直线，速度更高）
        Peek,    // 探头（上下起伏，模拟从掩体后探头；配合 ExposedUpperOnly 只露头/躯干）
        Strafe,  // 横向走位（垂直于视线左右平移，模拟侧向移动靶）
        Aggressive, // 攻击型：周期性朝玩家射击并造成伤害（综合训练用）
        Jump,    // 跳跃（2026-10-19 重做节奏：站定→助跑→起跳的跑跳循环，滞空≈两成时间，不再原地连跳）
        Zigzag,  // 变向奔跑（快速移动 + 不规则急变向，"蛇皮走位"）
        Hide,    // 躲藏（找掩体蹲藏 → 定时起身探头暴露 → 换掩体，躲猫猫型）
        // ---- M1 镜像 / 反镜像（2026-10-17）：唯一"位移由玩家移动驱动"的两个行为 ----
        // 既有 10 种行为的位移都与玩家无关（玩家站住靶照样跑）；这两个行为把玩家的
        // 水平位移当成唯一输入：玩家动它动、玩家停它停。位移映射见 MirrorBehavior。
        Mirror,      // 镜像：与玩家同向位移，练"边动边跟"的身法协调
        AntiMirror,  // 反镜像：与玩家反向位移，练"身体动、手反向补"的精细控制
        // ---- 动作混合（2026-10-19）：站/走为主（约七成时间），偶尔趴下、偶尔原地小跳 ----
        // 趴靶不再全程趴着（玩家反馈"不要一直躺着；移动与静止是大部分时间，跳跃/躺着是小比例"）。
        // 权重与时长口径见 TargetActionModel；开局按档案 Stance（趴靶=Prone）先趴一小段再轮换。
        Mixed,
        // ---- 战术 AI（2026-10-20 大乱斗）----
        // 唯一"由 EnemyBrain 驱动"的行为：位移/朝向/开火/投掷/抢血包全部在脑内决策，
        // Target.Update 的 switch 对它什么都不做（只留一个 case 占位）。
        // 追加在末尾 —— 既有 13 个枚举值不变，旧存档/外置配置零影响。
        Tactical
    }

    /// <summary>
    /// 靶体阵营（人质救援模式用：决定"该不该打"）。
    /// 命中 <see cref="Civilian"/> 即误伤（不计命中/击杀，由模式按规则判负）。
    /// </summary>
    public enum TargetRole
    {
        /// <summary>匪徒：可击杀，计入击杀数（默认，既有模式全部走此值）</summary>
        Enemy = 0,
        /// <summary>无辜者（人质/平民）：禁止命中，命中即误伤</summary>
        Civilian
    }

    /// <summary>
    /// 靶体配置档案（驱动一种"靶型"的全部特性：姿态/行为/血量/暴露部位/攻击性）
    /// </summary>
    public struct TargetProfile
    {
        public TargetBehavior Behavior;
        public float Hp;               // 血量（被击中按武器伤害扣减，<=0 死亡）
        public bool ExposedUpperOnly;  // 暴露部位：仅头/躯干可命中，腿部命中视为无效（被掩体挡）
        public float SpeedScale;       // 速度倍率（相对 SpawnConfig.Speed）
        public Stance Stance;          // 姿态：站/蹲/趴（影响命中体积，趴下最小最难打）
        public bool Aggressive;        // 是否攻击玩家（朝玩家射击并造成伤害）

        // —— 攻击型靶调参（2026-10-12 平衡，见计划 6.4-1）——
        // 均为「<=0 取默认」口径：默认档常量集中在 AggressiveFireModel，档案可整体覆盖。
        public float DamageMin;           // 单发伤害下限
        public float DamageMax;           // 单发伤害上限
        public float FireIntervalMin;     // 开火间隔下限（秒）
        public float FireIntervalMax;     // 开火间隔上限（秒）
        public float FirstShotDelayMin;   // 生成后首发宽限下限（秒）：给玩家反应时间
        public float FirstShotDelayMax;   // 生成后首发宽限上限（秒）
        // 攻击型靶是否「边移动边开火」（2026-10-20 人质局）：false=站桩（既有 Aggressor/AggressiveCrouch
        // 全部默认 false，存量模式零回归）；true=按 SpawnConfig.Speed 随机游走。劫持贴身者换回站桩档案。
        public bool FireOnTheMove;
        /// <summary>
        /// 战术 AI 档案（2026-10-20 大乱斗）。
        /// 零值（Tier=None）= 不启用 AI —— 既有 12 个预设全部落在这里，行为零变更。
        /// 单独成结构而不展开成平铺字段：TargetProfile 已被 12 个预设共享，
        /// 再堆 10 个 AI 参数会让"只想改移动行为"的调用方被迫填一堆无关字段。
        /// </summary>
        public EnemyAiProfile Ai;

        public static TargetProfile Default => new TargetProfile
        {
            Behavior = TargetBehavior.Static,
            Hp = 100f,
            ExposedUpperOnly = false,
            SpeedScale = 1f,
            Stance = Stance.Stand,
            Aggressive = false
        };

        // 常用预设
        public static TargetProfile Static => new TargetProfile { Behavior = TargetBehavior.Static, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };
        public static TargetProfile Moving => new TargetProfile { Behavior = TargetBehavior.Linear, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };
        public static TargetProfile FastMoving => new TargetProfile { Behavior = TargetBehavior.Fast, Hp = 100f, SpeedScale = 2.4f, Stance = Stance.Stand };
        public static TargetProfile Peek => new TargetProfile { Behavior = TargetBehavior.Peek, Hp = 100f, ExposedUpperOnly = true, SpeedScale = 1f, Stance = Stance.Stand };
        public static TargetProfile Crouching => new TargetProfile { Behavior = TargetBehavior.Static, Hp = 100f, SpeedScale = 1f, Stance = Stance.Crouch };
        // 趴靶（2026-10-19 改动作混合）：不再全程趴着——站/走为主、偶尔趴下、偶尔小跳（权重见 TargetActionModel）。
        // Stance=Prone 仅决定开局姿态（先趴 1.5~3.5s 保持"趴靶"辨识度，随后由 Mixed 状态机轮换）。
        public static TargetProfile Prone => new TargetProfile { Behavior = TargetBehavior.Mixed, Hp = 100f, SpeedScale = 1f, Stance = Stance.Prone };
        public static TargetProfile Strafing => new TargetProfile { Behavior = TargetBehavior.Strafe, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };
        // 2026-10-12 状态多样性扩充：跳跃 / 变向奔跑 / 躲藏（躲猫猫）
        public static TargetProfile Jumper => new TargetProfile { Behavior = TargetBehavior.Jump, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };
        public static TargetProfile Zigzagger => new TargetProfile { Behavior = TargetBehavior.Zigzag, Hp = 100f, SpeedScale = 1.8f, Stance = Stance.Stand };
        public static TargetProfile Hider => new TargetProfile { Behavior = TargetBehavior.Hide, Hp = 100f, SpeedScale = 1.3f, Stance = Stance.Stand };
        // 攻击型靶：调参见 AggressiveFireModel 默认档（伤害 4~8 / 间隔 2.0~3.5 / 首发宽限 2.5~4.0）。
        // 蹲姿攻击靶命中体积更小，故单发伤害略降（上限 7）、首发宽限更宽，避免"蹲着的更难打还更疼"。
        public static TargetProfile Aggressor => new TargetProfile
        {
            Behavior = TargetBehavior.Aggressive, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand, Aggressive = true,
            DamageMin = 4f, DamageMax = 8f,
            FireIntervalMin = 2.0f, FireIntervalMax = 3.5f,
            FirstShotDelayMin = 2.5f, FirstShotDelayMax = 4.0f
        };
        // 游走攻击型（2026-10-20 人质局）：边随机游走边朝玩家开火，不再站桩。
        // 速度来自 SpawnConfig.Speed（人质局配 2.5 m/s，慢于玩家步行 5），经 ClampSpeed 统一封顶；
        // 劫持贴身者开局换回站桩 Aggressor（UpdateShields 每帧瞬移拉回，与位移逻辑天然互斥）。
        public static TargetProfile AggressorMover => new TargetProfile
        {
            Behavior = TargetBehavior.Aggressive, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand, Aggressive = true,
            DamageMin = 4f, DamageMax = 8f,
            FireIntervalMin = 2.0f, FireIntervalMax = 3.5f,
            FirstShotDelayMin = 2.5f, FirstShotDelayMax = 4.0f,
            FireOnTheMove = true
        };
        // M1 镜像 / 反镜像（2026-10-17）：位移由玩家水平速度驱动，
        // 故 SpeedScale 的语义是"跟随倍率"（1 = 玩家走多快靶就走多快），
        // 而 SpawnConfig.Speed（靶自身速度）对这两个行为不生效（写成多少都不影响）。
        public static TargetProfile MirrorTarget => new TargetProfile
        { Behavior = TargetBehavior.Mirror, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };
        public static TargetProfile AntiMirrorTarget => new TargetProfile
        { Behavior = TargetBehavior.AntiMirror, Hp = 100f, SpeedScale = 1f, Stance = Stance.Stand };

        public static TargetProfile AggressiveCrouch => new TargetProfile
        {
            Behavior = TargetBehavior.Aggressive, Hp = 100f, SpeedScale = 1f, Stance = Stance.Crouch, Aggressive = true,
            DamageMin = 4f, DamageMax = 7f,
            FireIntervalMin = 2.2f, FireIntervalMax = 3.5f,
            FirstShotDelayMin = 3.0f, FirstShotDelayMax = 4.5f
        };

        // ---- 大乱斗三档战术敌人（2026-10-20）----
        // Aggressive 仍置 true：供 TargetSpawner 的攻击靶限流与人质局"蓝色身份不允许开火"等
        // 既有标识逻辑复用；真正的开火在 Target.Update 里被 Tactical 分支排除后由 EnemyBrain 接管。
        // 开火间隔按档收紧（新兵最慢、精英最快），伤害与既有攻击靶同档（4~8）。
        public static TargetProfile SkirmishRecruit => Tactical(EnemyTier.Recruit, 100f, 2.6f, 3.8f);
        public static TargetProfile SkirmishVeteran => Tactical(EnemyTier.Veteran, 120f, 2.0f, 3.0f);
        public static TargetProfile SkirmishElite => Tactical(EnemyTier.Elite, 140f, 1.6f, 2.6f);

        private static TargetProfile Tactical(EnemyTier tier, float hp, float fireMin, float fireMax)
            => new TargetProfile
            {
                Behavior = TargetBehavior.Tactical,
                Hp = hp,
                SpeedScale = 1f,
                Stance = Stance.Stand,
                Aggressive = true,
                DamageMin = 4f, DamageMax = 8f,
                FireIntervalMin = fireMin, FireIntervalMax = fireMax,
                FirstShotDelayMin = 2.2f, FirstShotDelayMax = 3.6f,
                Ai = EnemyAiProfile.Of(tier)
            };
    }

    /// <summary>
    /// 靶体接口
    /// </summary>
    public interface ITarget
    {
        string TargetId { get; }
        bool IsActive { get; }

        /// <summary>靶体当前世界坐标（供生成器做间距去重、调试与 HUD 使用）</summary>
        Vector3 Position { get; }

        /// <summary>下发会话时钟（须在 Spawn 之前调用）：反应计时改用会话时钟而非 Time.time，
        /// 暂停（GamePause 冻结、不动 timeScale）期间不再把暂停时长算进反应时（2026-10-18）。
        /// null = 沿用 Time.time 旧口径（测试/手工构造兜底）。</summary>
        void SetReactionClock(ITimeService time);

        /// <summary>应用靶型档案（须在 Spawn 之前调用）</summary>
        void SetProfile(TargetProfile profile);

        /// <summary>
        /// 生成靶体。roamRadius &gt; 0 时启用活动半径：超出即在边界折返，
        /// 超出半径 1.6 倍（硬边界）则回收并由生成器补靶（修"移动靶一路跑没了"）。
        /// characterSkin（角色皮肤，Tier A 服装材质/tint）：null 或 default = 沿用内置程序化外观（零回归）。
        /// </summary>
        void Spawn(Vector3 position, float size, float speed, float roamRadius = 0f, SkinDef characterSkin = null);
        void Despawn();

        /// <summary>命中处理；返回是否计入"有效命中"（暴露部位打中腿部返回 false）</summary>
        bool OnHit(HitResult hit);

        /// <summary>按世界命中点判定身体部位（头/躯干/腿）</summary>
        BodyPart GetZone(Vector3 worldPoint);

        /// <summary>设置靶体基础色（须在 Spawn 之前调用；受击血色以此为基准插值）</summary>
        void SetColor(Color color);

        /// <summary>阵营（匪徒 / 无辜者）。人质救援据此分流命中：打到无辜者即误伤。</summary>
        TargetRole Role { get; }
        /// <summary>设置阵营（须在 Spawn 之前调用）。默认 Enemy，既有模式无需关心。</summary>
        void SetRole(TargetRole role);
        /// <summary>把靶体瞬移到指定位置（劫持贴身用：把匪徒拉到人质身侧当肉盾）。会同步更新活动圆心。</summary>
        void SetPosition(Vector3 position);

        float Health { get; }
        float MaxHealth { get; }
        bool IsDead { get; }

        /// <summary>
        /// 按量回血（2026-10-20 战术对抗：敌人 AI 抢血包）。
        /// 钳到 MaxHealth；对非激活 / 濒死中的靶无效（不给尸体回血）。
        /// </summary>
        void Heal(float amount);

        /// <summary>从靶体生成到当前的反应耗时（毫秒）。计分仅对每个靶的首次命中采样一次，
        /// 避免同一多血靶的多发命中把 avgReaction 污染成"持续时间"。</summary>
        float GetReactionMs();

        /// <summary>
        /// 本次生成的序号（每次 <c>Spawn()</c> 自增，同一帧内连续两次生成也必然不同）。
        /// 用途：计分系统按"每次生成采样一次"给反应时去重。
        /// 关键：<c>TargetPool</c> 会复用同一个 Target 实例（击杀回收后再次投放），
        /// 若按实例去重，reflex 这类 MaxActive=1 的循环复用场景整局只采得到第 1 个样本，
        /// 平均反应时、速度奖励与 ReactionUnder 类目标从此冻结；
        /// 反过来若把"是否已采样"记在靶自身，<c>ScoringSystem.Reset()</c>（每局一次）就无法
        /// 重新开放采样，跨局复用同一实例的第二局会漏采。故只暴露序号，去重账本留在计分侧。
        /// </summary>
        int SpawnSeq { get; }

        /// <summary>是否为攻击型靶（会朝玩家开火）。供生成器按 SpawnConfig.AggressiveRatio 限流
        /// （同屏攻击靶过多会让玩家在开阔地几乎无法生存）。</summary>
        bool IsAggressive { get; }

        event Action<ITarget, HitResult> OnTargetHit;
        event Action<ITarget> OnTargetDespawned;
        /// <summary>攻击型靶每次扣火（朝天/被掩体拦截/打偏的曳光也算）：人质局据此在标记
        /// 隐藏期强制把开火的匪徒变红——「蓝色身份不允许开火」。</summary>
        event Action<ITarget> OnTargetFired;
    }

    /// <summary>
    /// 生成配置
    /// </summary>
    public struct SpawnConfig
    {
        public int MaxActive;
        public float MinDistance;
        public float MaxDistance;
        public float MinSize;
        public float MaxSize;
        public float Speed;
        public TargetProfile Profile;   // 靶型档案（决定行为/血量/暴露部位）

        /// <summary>靶型多样性池：非空时每次生成随机抽一个档案（综合训练用，制造"站/蹲/趴/移动/攻击"混编）。
        /// 为空则统一使用 Profile。</summary>
        public List<TargetProfile> ProfilePool;

        /// <summary>移动靶相对生成点的活动半径（米）；0=不限制（沿用旧的"一路走到底"行为）</summary>
        public float RoamRadius;
        /// <summary>超出硬边界（RoamRadius×1.6）时回收并补靶，避免靶越跑越远甚至跑出场地</summary>
        public bool RecycleOutOfRange;

        /// <summary>同屏攻击型靶占比上限（0~1）。>0 时：活跃攻击靶达到 floor(MaxActive*ratio)
        /// （至少 1）后，后续补靶只抽非攻击型档案；<=0 表示不限（沿用纯随机抽签）。
        /// 攻击型占比是综合战术的核心难度参数（计划 6.4-1）。</summary>
        public float AggressiveRatio;

        /// <summary>生成时的阵营（人质救援用：匪徒 / 无辜者）。默认 Enemy(=0)，既有模式不受影响。</summary>
        public TargetRole Role;

        /// <summary>生成扇形半角（度）：靶体只在生成原点朝向前方 ±该角度内落点。
        /// 70 = 历史默认值；C# 9 结构体不允许字段初始化器，默认值统一由 <see cref="Default"/> 提供，
        /// 经 TargetSpawner.Configure 对 <=0 兜底（`new SpawnConfig{...}` 直接构造也能拿到 70）。</summary>
        public float SpawnArcHalfDeg;

        // ---- 波浪补靶（2026-10-18 自测精度项）：默认 0 = 旧行为（击杀即补满），既有模式零变更 ----
        /// <summary>波浪补靶节奏（秒）：>0 时不再"击杀即补满"——场上高于保底线时空位按该间隔逐个补
        /// （带随机抖动），场面有消长感；≤ MinAlive 时跳过延迟立即补。</summary>
        public float RespawnDelaySec;
        /// <summary>波浪补靶保底：场上活靶数 ≤ 该值时立即快速补（保证始终有靶可打）。仅 RespawnDelaySec>0 生效。</summary>
        public int MinAlive;
        /// <summary>本局投放总额度（含初始）：投满后不再新增靶（"打完额度即清场"，如自测精度项每轮 30 个）。
        /// 0 = 不限（旧行为）。</summary>
        public int DeployQuota;

        public static SpawnConfig Default => new SpawnConfig
        {
            MaxActive = 5,
            MinDistance = 5,
            MaxDistance = 30,
            MinSize = 0.5f,
            MaxSize = 2f,
            Speed = 3,
            Profile = TargetProfile.Default,
            RoamRadius = 18f,
            RecycleOutOfRange = true,
            AggressiveRatio = 0f,
            SpawnArcHalfDeg = 70f   // 生成扇形半角历史默认：±70°
        };
    }
}
