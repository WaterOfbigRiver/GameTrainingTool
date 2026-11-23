using FPS_Training.Core.Character;
using FPS_Training.Training.Scoring;
using FPS_Training.Tests;

namespace FPS_Training.Tests
{
    [TestFixture]
    public class ComprehensiveOutcomeTests
    {
        private static TrainingSessionResult MakeResult(int kills)
            => new TrainingSessionResult { ModeId = "comprehensive", Score = new TrainingScore { Kills = kills } };

        [Test]
        public void Defeat_WhenPlayerDead_RegardlessOfKills()
        {
            var r = MakeResult(50); // 超额击杀也救不回阵亡
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(0f, 100f));
            Assert.AreEqual(OutcomeState.Defeat, outcome);
        }

        [Test]
        public void Victory_WhenFullHpAndEnoughKills()
        {
            // merit = 1.0*0.5 + (25/25)*0.5 = 1.0 >= 0.6
            var r = MakeResult(25);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(100f, 100f));
            Assert.AreEqual(OutcomeState.Victory, outcome);
        }

        [Test]
        public void Pass_WhenSurvivedButLowMerit()
        {
            // 满血但 0 杀：merit = 0.5*1 + 0 = 0.5 < 0.6 => 通过
            var r = MakeResult(0);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(100f, 100f));
            Assert.AreEqual(OutcomeState.Completed, outcome);
        }

        [Test]
        public void Pass_WhenSurvivedWithHalfHpAndFewKills()
        {
            // 50% 血 + 5 杀：merit = 0.5*0.5 + (5/25)*0.5 = 0.25 + 0.1 = 0.35 < 0.6 => 通过
            var r = MakeResult(5);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(50f, 100f));
            Assert.AreEqual(OutcomeState.Completed, outcome);
        }

        [Test]
        public void Victory_AtExactThreshold()
        {
            // merit 恰为 0.6：hpRatio=0.2(20/100) + killScore=1.0(25杀/25) => 0.5*0.2 + 0.5*1.0 = 0.6
            // 验证 ">= 阈值即胜利"
            var r = MakeResult(25);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(20f, 100f));
            Assert.AreEqual(OutcomeState.Victory, outcome);
        }

        [Test]
        public void Pass_JustBelowThreshold()
        {
            // merit=0.5：hpRatio=0.2 + killScore=0.6(15杀/25)=0.1+0.3=0.4 < 0.6 => 通过（非失败）
            var r = MakeResult(15);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, new StubPlayerHealth(20f, 100f));
            Assert.AreEqual(OutcomeState.Completed, outcome);
        }

        [Test]
        public void Defeat_WhenPlayerHealthNull_TreatedAsDead()
        {
            var r = MakeResult(30);
            var outcome = ComprehensiveOutcomeEvaluator.Evaluate(r, null);
            Assert.AreEqual(OutcomeState.Defeat, outcome);
        }

        [Test]
        public void MeritThreshold_ConstantIsSixTenths()
        {
            Assert.AreEqual(0.6f, ComprehensiveOutcomeEvaluator.MeritThreshold);
            Assert.AreEqual(25f, ComprehensiveOutcomeEvaluator.KillTarget);
        }
    }
}
