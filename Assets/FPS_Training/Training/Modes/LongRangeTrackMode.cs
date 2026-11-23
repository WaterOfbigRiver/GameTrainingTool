using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 长距离变速跟枪模式（三角洲行动专项，差异化核心）
    /// 通过 CustomParams 传递专项参数：
    ///   distanceMin / distanceMax — 生成距离范围（默认 50~150）
    ///   speedMin / speedMax — 移动速度范围（默认 1~8）
    ///   speedChangeInterval — 变速间隔秒（默认 3）
    ///   targetScale — 靶体缩放（默认 0.5）
    /// </summary>
    public class LongRangeTrackMode : TrainingModeBase
    {
        public override string ModeId => "longrange";
        public override string DisplayName => "长距离跟枪";

        protected override TargetProfile ModeProfile() => TargetProfile.Moving;

        private float _speedChangeInterval = 3f;
        private float _speedTimer;
        private float _speedMin = 1f;
        private float _speedMax = 8f;
        /// <summary>
        /// 解析后的生成配置（距离 / 尺寸 / 靶型 / 活动半径…）。
        /// 变速时只改它的 Speed 再下发——旧实现在变速处直接 new 了一个硬编码 SpawnConfig
        /// （50~150m / 0.5 尺寸），把 ApplyCustomSpawnConfig 辛苦解析出的 distanceMin/Max、
        /// targetScale 全部覆盖回去，场景自定义参数开局几秒就失效。
        /// </summary>
        private SpawnConfig _baseCfg;

        public LongRangeTrackMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        protected override void ApplyCustomSpawnConfig(ref SpawnConfig spawnCfg, TrainingModeConfig config)
        {
            var p = config.CustomParams;
            if (p == null)
            {
                spawnCfg.MinDistance = 50;
                spawnCfg.MaxDistance = 150;
                spawnCfg.MinSize = 0.5f;
                spawnCfg.MaxSize = 0.5f;
                spawnCfg.Speed = 4f;
                _baseCfg = spawnCfg;
                return;
            }

            spawnCfg.MinDistance = GetFloat(p, "distanceMin", 50);
            spawnCfg.MaxDistance = GetFloat(p, "distanceMax", 150);
            var scale = GetFloat(p, "targetScale", 0.5f);
            spawnCfg.MinSize = scale;
            spawnCfg.MaxSize = scale;
            spawnCfg.Speed = GetFloat(p, "speedMin", 1f);

            _speedMin = GetFloat(p, "speedMin", 1f);
            _speedMax = GetFloat(p, "speedMax", 8f);
            _speedChangeInterval = GetFloat(p, "speedChangeInterval", 3f);
            _baseCfg = spawnCfg;   // 保留自定义距离/尺寸，供后续变速复用
        }

        protected override void OnModeStart()
        {
            _speedTimer = 0;
            for (int i = 0; i < Config.TargetCount; i++)
                Spawner.SpawnNext();
        }

        protected override void OnModeTick(float deltaTime)
        {
            _speedTimer += deltaTime;
            if (_speedTimer >= _speedChangeInterval)
            {
                _speedTimer = 0;
                // 变速：只改速度，其余沿用解析出的配置（距离区间 / 靶体尺寸 / 靶型 / 活动半径）。
                // 旧实现在这里 new 了一份硬编码 SpawnConfig，等于把 CustomParams 解析结果整个丢掉。
                var newSpeed = UnityEngine.Random.Range(_speedMin, _speedMax);
                // D8（2026-10-21）：只改速度，不再整份 Configure——Configure 的语义是"新局新账本"
                // （清零 _deployedTotal 与补靶时钟），每 3s 调一次会让本局投放额度被反复清零、
                // 额度永不生效（表现为整局投不满或投超额）。已在场靶按配置读取速度，无需重建。
                _baseCfg.Speed = newSpeed;
                Spawner.SetSpeed(newSpeed);
            }
        }

        private static float GetFloat(System.Collections.Generic.Dictionary<string, object> p, string key, float def)
        {
            if (p.TryGetValue(key, out var v) && v is float f) return f;
            if (p.TryGetValue(key, out var v2) && v2 is int i) return i;
            if (p.TryGetValue(key, out var v3) && v3 is double d) return (float)d;
            return def;
        }
    }
}
