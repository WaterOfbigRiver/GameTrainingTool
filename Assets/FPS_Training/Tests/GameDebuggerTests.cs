using UnityEngine.TestTools;
using FPS_Training.Debugging;

namespace FPS_Training.Tests
{
    /// <summary>
    /// GameDebugger 守护（T2，2026-10-21）：级别开关（Enabled）对计数与输出路径的影响、
    /// 各级别计数自增、Fmt 格式化确定性。未 Init 时 _writer 为 null，走 Debug.Log 分支，安全无副作用。
    /// 注：本 asmdef 仅全局暴露 [Test]/[TestFixture]/Assert，不提供 [SetUp]/[TearDown]，故状态在各测试内自行设置。
    /// </summary>
    [TestFixture]
    public class GameDebuggerTests
    {
        [Test]
        public void Warn_WhenEnabled_IncrementsWarnCount()
        {
            GameDebugger.Enabled = true;
            GameDebugger.EchoToConsole = false;
            int before = GameDebugger.WarnCount;
            GameDebugger.Warn("UnitTest", "hello");
            Assert.AreEqual(before + 1, GameDebugger.WarnCount);
        }

        [Test]
        public void Warn_WhenDisabled_DoesNotIncrement()
        {
            GameDebugger.Enabled = false;
            GameDebugger.EchoToConsole = false;
            int before = GameDebugger.WarnCount;
            GameDebugger.Warn("UnitTest", "hello");
            Assert.AreEqual(before, GameDebugger.WarnCount);
        }

        [Test]
        public void Error_WhenEnabled_IncrementsErrorCount()
        {
            GameDebugger.Enabled = true;
            GameDebugger.EchoToConsole = false;
            int before = GameDebugger.ErrorCount;
            GameDebugger.Error("UnitTest", "boom");
            Assert.AreEqual(before + 1, GameDebugger.ErrorCount);
        }

        [Test]
        public void Event_WhenEnabled_IncrementsEventCount()
        {
            GameDebugger.Enabled = true;
            GameDebugger.EchoToConsole = false;
            int before = GameDebugger.EventCount;
            GameDebugger.Event("UnitTest", "evt");
            Assert.AreEqual(before + 1, GameDebugger.EventCount);
        }

        [Test]
        public void Trace_WhenDisabled_DoesNotIncrement()
        {
            GameDebugger.Enabled = false;
            GameDebugger.EchoToConsole = false;
            int before = GameDebugger.TraceCount;
            GameDebugger.Trace("UnitTest", "tick");
            Assert.AreEqual(before, GameDebugger.TraceCount);
        }

        [Test]
        public void Fmt_Float_UsesInvariantThreeDecimals()
        {
            Assert.AreEqual("1.235", GameDebugger.Fmt(1.2345f));
            Assert.AreEqual("0.000", GameDebugger.Fmt(0f));
        }
    }
}
