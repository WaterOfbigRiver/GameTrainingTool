using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 直线移动跟枪模式
    /// </summary>
    public class TrackTargetMode : TrainingModeBase
    {
        public override string ModeId => "track";
        public override string DisplayName => "直线跟枪";

        protected override TargetProfile ModeProfile() => TargetProfile.Moving;

        private int _spawned;

        public TrackTargetMode(ITargetSpawner spawner, IScoringSystem scoring,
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
