using FPS_Training.Training.Scoring;
using FPS_Training.Tests;

namespace FPS_Training.Tests
{
    [TestFixture]
    public class ScoringSystemTests
    {
        private ScoringSystem _scoring;

        [SetUp]
        public void SetUp() => _scoring = new ScoringSystem();

        [Test]
        public void Reset_ClearsAll()
        {
            _scoring.RegisterHit(null, default);
            _scoring.Reset();
            var s = _scoring.GetScore();
            Assert.AreEqual(0, s.Hits);
            Assert.AreEqual(0, s.TotalShots);
            Assert.AreEqual(0, s.Kills);
            Assert.AreEqual(0f, s.Accuracy);
        }

        [Test]
        public void RegisterHit_UpdatesCountsAndCombo()
        {
            _scoring.RegisterHit(null, default);
            _scoring.RegisterHit(null, default);
            var s = _scoring.GetScore();
            Assert.AreEqual(2, s.Hits);
            Assert.AreEqual(2, s.TotalShots);
            Assert.AreEqual(2, s.Combo);
            Assert.AreEqual(2, s.MaxCombo);
        }

        [Test]
        public void RegisterMiss_ResetsComboAndCountsShot()
        {
            _scoring.RegisterHit(null, default);
            _scoring.RegisterHit(null, default);
            _scoring.RegisterMiss();
            var s = _scoring.GetScore();
            Assert.AreEqual(3, s.TotalShots);
            Assert.AreEqual(2, s.Hits);
            Assert.AreEqual(0, s.Combo, "落空应清零连击");
        }

        [Test]
        public void RegisterKill_IncrementsKills()
        {
            _scoring.RegisterKill();
            Assert.AreEqual(1, _scoring.GetScore().Kills);
        }

        [Test]
        public void Score_Formula_HitsTimes100PlusAccuracyBonus()
        {
            // 2 命中 / 2 射击：accuracy=1 => accuracyBonus=500；无反应时间 => speedBonus=0
            // score = 2*100 + 500 = 700
            _scoring.RegisterHit(null, default);
            _scoring.RegisterHit(null, default);
            Assert.AreEqual(700, _scoring.GetScore().Score);
        }

        [Test]
        public void Accuracy_ComputedFromHitsOverShots()
        {
            _scoring.RegisterHit(null, default);
            _scoring.RegisterMiss();
            Assert.AreEqual(0.5f, _scoring.GetScore().Accuracy, 1e-4f);
        }

        [Test]
        public void RegisterHit_ReactionSampled_OnlyFirstHitPerTarget()
        {
            // 多血靶需多发命中：同一靶 3 发只采首次（100ms），另一靶首中采 300ms。
            // 修复后期望 avg=(100+300)/2=200；旧实现按每次命中采样会得 (100*3+300)/4=150。
            var t1 = new StubTarget(100f);
            var t2 = new StubTarget(300f);
            _scoring.RegisterHit(t1, default);
            _scoring.RegisterHit(t1, default);
            _scoring.RegisterHit(t1, default);
            _scoring.RegisterHit(t2, default);
            Assert.AreEqual(200f, _scoring.GetScore().AvgReactionMs, 1e-4f);
        }

        [Test]
        public void RegisterHit_ReactionClearedAfterReset()
        {
            // 同一靶实例跨 Reset：若去重集合未清空，第二局首中不再采样 -> avg=0
            var t = new StubTarget(500f);
            _scoring.RegisterHit(t, default);
            _scoring.Reset();
            _scoring.RegisterHit(t, default);
            Assert.AreEqual(500f, _scoring.GetScore().AvgReactionMs, 1e-4f);
        }
    }
}
