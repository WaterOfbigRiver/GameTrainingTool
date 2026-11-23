using FPS_Training.Data.Models;

namespace FPS_Training.Tests
{
    /// <summary>
    /// M2：GameSettings 净化对「目标游戏预设 id」的完整性校验——
    /// 存档被手改 / 外置 gameprofiles.json 事后被移除时，残留的幽灵 id 不得进入运行时。
    /// </summary>
    [TestFixture]
    public class GameSettingsTests
    {
        [Test]
        public void Sanitize_UnknownTargetGameProfileId_Cleared()
        {
            var s = new GameSettings { TargetGameProfileId = "no_such_game" };
            s.Sanitize();
            Assert.AreEqual("", s.TargetGameProfileId, "未知目标游戏 id 应置空（= 未联动）");
        }

        [Test]
        public void Sanitize_KnownTargetGameProfileId_Kept()
        {
            var s = new GameSettings { TargetGameProfileId = "deltaforce" };
            s.Sanitize();
            Assert.AreEqual("deltaforce", s.TargetGameProfileId, "库内存在的目标游戏 id 应保留");
        }

        // ===== 拯救人质 · 劫匪人数（2026-10-20 训练库自定义） =====

        [Test]
        public void HostageTerroristCount_DefaultZero_KeepsScenarioDefault()
        {
            var s = new GameSettings();
            Assert.AreEqual(0, s.HostageTerroristCount, "默认 0 = 沿用场景默认劫匪数（未自定义时不覆盖）");
            s.Sanitize();
            Assert.AreEqual(0, s.HostageTerroristCount, "Sanitize 不得把 0（沿用默认）改写为其它值");
        }

        [Test]
        public void Sanitize_HostageTerroristCount_ClampedToValidRange()
        {
            var lo = new GameSettings { HostageTerroristCount = -5 };
            lo.Sanitize();
            Assert.AreEqual(1, lo.HostageTerroristCount, "非法负值应钳到下限 1（至少 1 名劫匪）");

            var hi = new GameSettings { HostageTerroristCount = 99 };
            hi.Sanitize();
            Assert.AreEqual(60, hi.HostageTerroristCount, "超大值应钳到上限 60（实际生效上限由 UI 按场景 TargetCount−1 再钳）");
        }
    }
}
