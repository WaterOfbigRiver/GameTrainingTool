using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 战术对抗 · 大乱斗（2026-10-20，设计文档 §6）。
    ///
    /// 与综合战术的区别：综合是"靶型混编 + 部分会还击"，乱斗是"全员都是会思考的战术敌人"——
    /// 会躲掩体、会扔手雷逼位、残血会丢烟撤退、会去抢血包、未被发现会包抄。
    /// 敌人全部由 EnemyBrain 驱动（Behavior = Tactical），难度靠 EnemyTier 三档调节。
    /// </summary>
    public class SkirmishMode : TrainingModeBase
    {
        /// <summary>不做"攻击靶占比限流"：本模式全场都是攻击型，限流会把敌人降级成不会开火的靶。</summary>
        public const float AggressiveRatio = 0f;

        private const int DefaultHealthPacks = 3;
        private const int DefaultGrenadeCrates = 2;
        private const int DefaultSmokeCrates = 1;
        private const int DefaultAmmoCrates = 3;
        private const float ScatterMinDist = 6f;
        private const float ScatterMaxDist = 26f;
        private const int DefaultSeed = 20261020;

        private int _healthPacks = DefaultHealthPacks;
        private int _grenadeCrates = DefaultGrenadeCrates;
        private int _smokeCrates = DefaultSmokeCrates;
        private int _ammoCrates = DefaultAmmoCrates;
        private int _seed = DefaultSeed;

        public override string ModeId => "skirmish";
        public override string DisplayName => "战术对抗 · 大乱斗";

        public SkirmishMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        public override void Initialize(TrainingModeConfig config)
        {
            base.Initialize(config);

            var tier = ResolveTier(config);
            // 单一档案池：整局敌人档位一致，玩家能从敌人行为读出难度档（三档手感差异明显）
            var pool = new List<TargetProfile> { ProfileOf(tier) };

            var spawnCfg = new SpawnConfig
            {
                MaxActive = Mathf.Max(1, config.TargetCount),
                // 乱斗的敌人会主动接近玩家，故生成距离比综合战术更远一点，留出接敌过程
                MinDistance = config.SpawnDistance * 0.7f,
                MaxDistance = config.SpawnDistance * 1.5f,
                // 战术敌人会自己走位/包抄，尺寸不再做 ±50% 抖动（避免"忽然冒出一个巨大敌人"）
                MinSize = config.TargetSize * 0.9f,
                MaxSize = config.TargetSize * 1.1f,
                Speed = config.TargetSpeed,
                ProfilePool = pool,
                RoamRadius = 32f,
                RecycleOutOfRange = true,
                AggressiveRatio = AggressiveRatio
            };
            Spawner.Configure(spawnCfg);

            if (config.CustomParams != null)
            {
                if (config.CustomParams.TryGetValue("healthPacks", out var hp) && hp is float hpf)
                    _healthPacks = Mathf.Max(0, Mathf.FloorToInt(hpf));
                if (config.CustomParams.TryGetValue("grenadeCrates", out var gc) && gc is float gcf)
                    _grenadeCrates = Mathf.Max(0, Mathf.FloorToInt(gcf));
                if (config.CustomParams.TryGetValue("smokeCrates", out var sc) && sc is float scf)
                    _smokeCrates = Mathf.Max(0, Mathf.FloorToInt(scf));
                if (config.CustomParams.TryGetValue("ammoCrates", out var ac) && ac is float acf)
                    _ammoCrates = Mathf.Max(0, Mathf.FloorToInt(acf));
                if (config.CustomParams.TryGetValue("pickupSeed", out var sd) && sd is float sdf)
                    _seed = Mathf.FloorToInt(sdf);
            }
        }

        /// <summary>模式默认靶型（乱斗默认老兵档；场景可经 enemy_tier 覆盖）。</summary>
        protected override TargetProfile ModeProfile() => TargetProfile.SkirmishVeteran;

        private static TargetProfile ProfileOf(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Recruit: return TargetProfile.SkirmishRecruit;
                case EnemyTier.Elite: return TargetProfile.SkirmishElite;
                default: return TargetProfile.SkirmishVeteran;
            }
        }

        private static EnemyTier ResolveTier(TrainingModeConfig config)
        {
            if (config.CustomParams == null
                || !config.CustomParams.TryGetValue("enemy_tier", out var raw)
                || !(raw is string s))
                return EnemyTier.Veteran;
            switch (s)
            {
                case "recruit": return EnemyTier.Recruit;
                case "elite": return EnemyTier.Elite;
                default: return EnemyTier.Veteran;
            }
        }

        protected override void OnModeStart()
        {
            base.OnModeStart();
            // 场上撒血包/补给：乱斗里"还能捡血"是玩家敢打敢冲的前提，
            // 也是敌人 AI 抢血包（狡诈行为之一）的舞台。
            var pickups = EnemyDirector.Pickups;
            if (pickups == null) return;
            pickups.Scatter(GetSpawnOrigin(), _healthPacks, _grenadeCrates, _smokeCrates, _ammoCrates,
                ScatterMinDist, ScatterMaxDist, _seed);
            // 定时随机补投：每 12~24s 在场地随机空位补一个补给（子弹 40%/血包 25%/手雷 20%/烟雾 15%），
            // 场上总数上限 14，首投 ≤8s 即出现，避免战局中后期无补给或"游戏结束前都没刷出来"。
            pickups.EnableTimedSpawn(GetSpawnOrigin(), 12f, 24f, 8f, 36f, 14f, _seed + 7);
        }

        /// <summary>
        /// HUD 进度行：乱斗是 Timed/Survival，基类对非 Goal 类返回空串，
        /// 这里补一行"击杀 / 手雷击杀"——手雷战绩单独列，玩家才知道自己的道具用得值不值。
        /// </summary>
        public override string GoalProgressText()
        {
            var s = Scoring.GetScore();
            return Localization.Tr("击杀 {0} · 手雷 {1}", s.Kills, s.GrenadeKills);
        }
    }
}
