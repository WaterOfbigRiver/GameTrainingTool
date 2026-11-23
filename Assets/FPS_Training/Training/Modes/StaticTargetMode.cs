using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 静态靶模式
    /// </summary>
    public class StaticTargetMode : TrainingModeBase
    {
        public override string ModeId => "static";
        public override string DisplayName => "静态靶";

        protected override TargetProfile ModeProfile() => TargetProfile.Static;

        private int _spawned;

        public StaticTargetMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        protected override void OnModeStart()
        {
            _spawned = 0;
            for (int i = 0; i < Config.TargetCount; i++)
            {
                Spawner.SpawnNext();
                _spawned++;
            }
        }
    }
}
