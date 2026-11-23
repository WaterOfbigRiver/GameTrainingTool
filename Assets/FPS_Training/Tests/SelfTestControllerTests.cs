using UnityEngine.TestTools;
using FPS_Training.Boot;
using FPS_Training.Data.Models;

namespace FPS_Training.Tests
{
    /// <summary>
    /// SelfTestController 守护（T2，2026-10-21）：构造（null 依赖安全）、常量、默认运行态，
    /// 以及两个确定性静态纯逻辑——反应耗时→分数（单调递减有界）、六维分数换算（ApplyScores）。
    /// ApplyScores 用例用"全满 clamp"策略，不依赖 SelfAssessmentService 内部常量具体值。
    /// </summary>
    [TestFixture]
    public class SelfTestControllerTests
    {
        [Test]
        public void Ctor_WithNullDeps_NotThrow()
        {
            Assert.DoesNotThrow(() => new SelfTestController(null, null, null));
        }

        [Test]
        public void Constants_AreExpected()
        {
            Assert.AreEqual(30, SelfTestController.TargetsPerRound);
            Assert.AreEqual(3, SelfTestController.RoundsPerItem);
            Assert.AreEqual(90f, SelfTestController.RoundTimeCapSec);
            Assert.AreEqual(5f, SelfTestController.SampleWindowSec);
        }

        [Test]
        public void IsRunning_DefaultFalse()
        {
            var c = new SelfTestController(null, null, null);
            Assert.IsFalse(c.IsRunning);
        }

        [Test]
        public void ReactionToScore_NoData_ReturnsZero()
        {
            Assert.AreEqual(0f, SelfTestController.ReactionToScore(0f));
        }

        [Test]
        public void ReactionToScore_MonotonicAndBounded()
        {
            // 反应耗时→分数单调递减（耗时越长分越低）：350ms（最佳附近）< 775ms（中点）< 1200ms（最差附近）
            float best = SelfTestController.ReactionToScore(350f);
            float mid = SelfTestController.ReactionToScore(775f);
            float worst = SelfTestController.ReactionToScore(1200f);
            Assert.Greater(best, mid);
            Assert.Greater(mid, worst);
            Assert.IsTrue(best <= 100f);
            Assert.IsTrue(worst >= 0f);
        }

        [Test]
        public void ApplyScores_AllMax_FormatV2_Overall100()
        {
            var r = new SelfTestRecord
            {
                ReactionMs = 1f,        // 极小耗时 → 反应分 clamp 至 100
                AccuracyRatio = 1f,     // 命中率 100 → 100
                StabilityStd = 0f,      // 零波动 → 稳定分 100
                ComboAvg = 99999f,     // 远超满分 → 连击分 clamp 100
                KpsAvg = 99999f,       // 远超满分 → 效率分 clamp 100
                TacticRaw = 1f,         // 满战术 → 战术分 clamp 100
                FormatVersion = 2
            };
            SelfTestController.ApplyScores(r);
            Assert.AreEqual(100f, r.ReactionScore);
            Assert.AreEqual(100f, r.AccuracyScore);
            Assert.AreEqual(100f, r.StabilityScore);
            Assert.AreEqual(100f, r.ComboScore);
            Assert.AreEqual(100f, r.EfficiencyScore);
            Assert.AreEqual(100f, r.TacticScore);
            Assert.AreEqual(100f, r.Overall);
        }
    }
}
