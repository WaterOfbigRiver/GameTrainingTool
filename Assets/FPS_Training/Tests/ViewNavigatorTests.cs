using FPS_Training.UI.Views;
using FPS_Training.Tests;

namespace FPS_Training.Tests
{
    [TestFixture]
    public class ViewNavigatorTests
    {
        private ViewNavigator _nav;
        private StubView _main;
        private StubView _settings;
        private StubView _countdown;

        [SetUp]
        public void SetUp()
        {
            _nav = new ViewNavigator();
            _main = new StubView();
            _settings = new StubView();
            _countdown = new StubView();
            _nav.RegisterView("MainMenu", _main);
            _nav.RegisterView("Settings", _settings);
            _nav.RegisterView("Countdown", _countdown);
        }

        [Test]
        public void NavigateTo_ShowsTarget_And_HidesPrevious()
        {
            _nav.NavigateTo("MainMenu");
            _nav.NavigateTo("Settings");
            Assert.IsTrue(_settings.Shown);
            Assert.IsTrue(_main.Hidden, "来源页应被隐藏");
            Assert.AreEqual("Settings", _nav.CurrentViewId);
        }

        [Test]
        public void NavigateTo_UnregisteredView_DoesNotThrow()
        {
            _nav.NavigateTo("MainMenu");
            _nav.NavigateTo("Settings"); // 当前 = Settings
            Assert.DoesNotThrow(() => _nav.NavigateTo("NonExistent"));
            Assert.AreEqual("Settings", _nav.CurrentViewId, "未注册视图不应改变当前页");
        }

        [Test]
        public void GoBack_ReturnsToPrevious()
        {
            _nav.NavigateTo("MainMenu");
            _nav.NavigateTo("Settings");
            _nav.GoBack();
            Assert.IsTrue(_main.Shown, "应返回到 MainMenu");
            Assert.IsTrue(_settings.Hidden);
            Assert.AreEqual("MainMenu", _nav.CurrentViewId);
        }

        [Test]
        public void GoBack_Dedup_AvoidsReturningToCancelledTransient()
        {
            // G3 回归：训练库 -> 倒计时 -> 取消(GoBack) -> 训练库 -> 返回 应回到训练库，而非倒计时
            _nav.NavigateTo("MainMenu");     // 当前 MainMenu
            _nav.NavigateTo("Settings");    // 当前 Settings
            _nav.NavigateTo("Countdown");   // 当前 Countdown（瞬态页）
            _nav.GoBack();                  // 取消倒计时 -> 回 Settings
            Assert.AreEqual("Settings", _nav.CurrentViewId);
            Assert.IsFalse(_countdown.Shown, "倒计时不应再可见");

            // 再次进入倒计时再取消，返回栈不应残留重复 Countdown 导致跳回瞬态页
            _nav.NavigateTo("Countdown");
            _nav.GoBack();
            Assert.AreEqual("Settings", _nav.CurrentViewId);
        }

        [Test]
        public void GoBack_EmptyHistory_FallsBackToMainMenu()
        {
            _nav.NavigateTo("Settings"); // 当前 Settings，历史空
            _nav.GoBack();                // 空历史 -> fallback 到 MainMenu
            Assert.AreEqual("MainMenu", _nav.CurrentViewId);
            Assert.IsTrue(_main.Shown, "应显示 MainMenu");
        }
    }
}
