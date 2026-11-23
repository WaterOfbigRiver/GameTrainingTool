using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 综合战术训练：把"站/蹲/趴 + 移动/快速/横向/探头 + 攻击型"混编成一片战场，
    /// 配合 EnvironmentField 的密集障碍（树/石/箱/坡/窗/坑 + 掩体/房屋/车辆/马），
    /// 训练"整体多样"的实战感知，区别于各单项（static/flick/track…）的针对性训练。
    /// </summary>
    public class ComprehensiveMode : TrainingModeBase
    {
        /// <summary>同屏攻击型靶占比上限（难度参数）。12 种档案里 2 种是攻击型，纯随机期望约 17%；
        /// 这里再压一道配额：MaxActive=5 时同屏最多 1 个攻击靶，避免开阔地开局即被集火。
        /// 场景可用 CustomParams["aggressive_ratio"]（0~1）覆盖，便于后续做难度档。</summary>
        public const float DefaultAggressiveRatio = 0.2f;

        public override string ModeId => "comprehensive";
        public override string DisplayName => "综合战术训练";

        public ComprehensiveMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        public override void Initialize(TrainingModeConfig config)
        {
            base.Initialize(config);

            // 靶型混编池：覆盖 站立/蹲/趴 三种姿态 与 静止/移动/快速/横向/探头/跳跃/变向奔跑/躲藏/攻击 多种行为
            // （Jumper 2026-10-19 改跑跳循环不再原地连跳；Prone 改 Mixed 动作混合——站/走为主，偶尔趴/跳）
            var pool = new List<TargetProfile>
            {
                TargetProfile.Static,
                TargetProfile.Crouching,
                TargetProfile.Prone,
                TargetProfile.Moving,
                TargetProfile.FastMoving,
                TargetProfile.Strafing,
                TargetProfile.Peek,
                TargetProfile.Jumper,
                TargetProfile.Zigzagger,
                TargetProfile.Hider,
                TargetProfile.Aggressor,
                TargetProfile.AggressiveCrouch
            };

            var spawnCfg = new SpawnConfig
            {
                MaxActive = Mathf.Max(1, config.TargetCount),
                MinDistance = config.SpawnDistance * 0.5f,
                MaxDistance = config.SpawnDistance * 1.5f,
                MinSize = config.TargetSize * 0.5f,
                MaxSize = config.TargetSize * 1.5f,
                Speed = config.TargetSpeed,
                ProfilePool = pool,        // 每次生成随机抽一种靶型
                RoamRadius = 22f,
                RecycleOutOfRange = true,
                AggressiveRatio = ResolveAggressiveRatio(config)
            };
            Spawner.Configure(spawnCfg);
        }

        /// <summary>攻击型占比：场景 CustomParams["aggressive_ratio"] 可覆盖（0~1），未配置用默认档。</summary>
        private static float ResolveAggressiveRatio(TrainingModeConfig config)
        {
            if (config.CustomParams != null
                && config.CustomParams.TryGetValue("aggressive_ratio", out var raw)
                && raw is float ratio && ratio > 0f)
                return Mathf.Clamp01(ratio);
            return DefaultAggressiveRatio;
        }
    }
}
