using UnityEngine.TestTools;
using FPS_Training.UI;

namespace FPS_Training.Tests
{
    /// <summary>
    /// UITheme 纯逻辑守护（T2，2026-10-21）：字体套识别 / PackId 回落与幂等 / Version 递增 /
    /// 字体套表与默认 / 语言-字体套联动回落 / 配色板与字号常量。均为确定性、不依赖资源加载。
    /// </summary>
    [TestFixture]
    public class UIThemeTests
    {
        [Test]
        public void IsKnownPack_Known_ReturnsTrue()
        {
            Assert.IsTrue(UITheme.IsKnownPack("sans"));
            Assert.IsTrue(UITheme.IsKnownPack("serif"));
            Assert.IsTrue(UITheme.IsKnownPack("kr_sans"));
        }

        [Test]
        public void IsKnownPack_UnknownOrNullOrEmpty_ReturnsFalse()
        {
            Assert.IsFalse(UITheme.IsKnownPack("not_a_pack"));
            Assert.IsFalse(UITheme.IsKnownPack(null));
            Assert.IsFalse(UITheme.IsKnownPack(string.Empty));
        }

        [Test]
        public void PackId_UnknownFallsBackToDefault()
        {
            UITheme.PackId = "sans";   // 先建立已知基线：setter 对未知 id 直接忽略、不改当前值
            UITheme.PackId = "bogus";  // 未知 id 被忽略，应保持原值 sans
            Assert.AreEqual("sans", UITheme.PackId);
        }

        [Test]
        public void PackId_KnownTakesEffect()
        {
            UITheme.PackId = "serif";
            Assert.AreEqual("serif", UITheme.PackId);
        }

        [Test]
        public void PackId_SameValueIsIdempotent_VersionUnchanged()
        {
            UITheme.PackId = "sans";
            int before = UITheme.Version;
            UITheme.PackId = "sans";
            Assert.AreEqual(before, UITheme.Version);
        }

        [Test]
        public void PackId_SwitchIncrementsVersion()
        {
            UITheme.PackId = "sans";
            int before = UITheme.Version;
            UITheme.PackId = "serif";
            Assert.AreEqual(before + 1, UITheme.Version);
        }

        [Test]
        public void FontPacks_HasSixWithSansDefaultFirst()
        {
            Assert.AreEqual(6, UITheme.FontPacks.Length);
            Assert.AreEqual("sans", UITheme.FontPacks[0].Id);
        }

        [Test]
        public void EnsurePackSupports_NonKoreanFromKrSansFallsBackToDefault()
        {
            UITheme.PackId = "kr_sans";
            UITheme.EnsurePackSupports("en");
            Assert.AreEqual("sans", UITheme.PackId);
        }

        [Test]
        public void PaletteColors_AreNonZeroAlpha()
        {
            Assert.Greater(UITheme.Accent.a, 0f);
            Assert.Greater(UITheme.PanelBg.a, 0f);
        }

        [Test]
        public void FontSizeConstants_ArePositive()
        {
            Assert.Greater(UITheme.FontSizeTitle, 0);
            Assert.Greater(UITheme.FontSizeBody, 0);
        }
    }
}
