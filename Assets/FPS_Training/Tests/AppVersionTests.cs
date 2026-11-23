using System.Text.RegularExpressions;
using FPS_Training.Data;

namespace FPS_Training.Tests
{
    /// <summary>
    /// T1 版本号体系门禁（2026-10-16）：
    /// Display 必须是 vX.Y.Z+&lt;hash&gt;（hash=出包注入的 7~40 位十六进制，或编辑器占位 unknown），
    /// BuildDate 必须是 ISO 日期——保证玩家日志/关于页可反查提交。
    /// </summary>
    [TestFixture]
    public class AppVersionTests
    {
        [Test]
        public void Display_MatchesSemanticVersionPlusHash()
        {
            Assert.IsTrue(
                Regex.IsMatch(AppVersion.Display, @"^v\d+\.\d+\.\d+\+(unknown|[0-9a-f]{7,40})$"),
                $"AppVersion.Display 格式非法：{AppVersion.Display}（期望 vX.Y.Z+短哈希 或 vX.Y.Z+unknown）");
        }

        [Test]
        public void BuildDate_IsIsoDate()
        {
            Assert.IsTrue(
                Regex.IsMatch(AppVersion.BuildDate, @"^\d{4}-\d{2}-\d{2}$"),
                $"AppVersion.BuildDate 格式非法：{AppVersion.BuildDate}（期望 yyyy-MM-dd）");
        }
    }
}
