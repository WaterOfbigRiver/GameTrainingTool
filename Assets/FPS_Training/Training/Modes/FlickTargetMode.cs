using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 快速闪现靶（甩枪）模式
    /// </summary>
    public class FlickTargetMode : TrainingModeBase
    {
        public override string ModeId => "flick";
        public override string DisplayName => "快速闪现靶";

        // Flick 自带 1.5s 计时补靶逻辑（最多 TargetCount*3），不启用基类"击杀即补"（MaintainSpawnedTargets=false）；
        // 也不让基类 C12 保底在 Goal 制空场即补满 MaxActive（SelfManagedSpawnCycle=true）——
        // 否则闪现靶会被一次性刷满 8 个，抢死"逐次闪现"的节奏（2026-10-20 F1 修复，ReactionTargetMode 同款先例）。
        protected override bool MaintainSpawnedTargets => false;
        protected override bool SelfManagedSpawnCycle => true;

        /// <summary>总靶额 = 目标数 × 3（与 OnModeTick 补靶上限同源），HUD 显示"剩余 已投放/配额"</summary>
        public override int TotalQuota => Config.TargetCount * 3;

        /// <summary>F1：HUD「剩余」分子改用已投放数（而非瞬时活靶），避免"场上最多 8 个、配额却 24"造成误解</summary>
        public override int DisplayDeployedCount => _spawnedCount;

        private float _spawnInterval = 1.5f;
        private float _spawnTimer;
        private int _spawnedCount;

        public FlickTargetMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        protected override void OnModeStart()
        {
            _spawnedCount = 0;
            _spawnTimer = 0;
            // SpawnNext 在池耗尽/无有效落点时返回 null：不计入已生成数，否则配额被空生成占满，
            // 表现为"靶还没出够就提前停止补靶"。
            if (Spawner.SpawnNext() != null) _spawnedCount++;
        }

        protected override void OnModeTick(float deltaTime)
        {
            _spawnTimer += deltaTime;
            if (_spawnTimer >= _spawnInterval && _spawnedCount < Config.TargetCount * 3)
            {
                _spawnTimer = 0;
                if (Spawner.SpawnNext() != null) _spawnedCount++;
            }
            // 配额打满且场上清空 -> 提前结束：限时场景下总靶额（TargetCount*3）耗尽后空场挂机
            // 等倒计时毫无训练价值（2026-10-15 用户实测"剩余:0 怎么还没结束"）。清空即视为完成。
            if (_spawnedCount >= Config.TargetCount * 3 && Spawner.ActiveCount <= 0)
                Completed = true;
        }
    }
}
