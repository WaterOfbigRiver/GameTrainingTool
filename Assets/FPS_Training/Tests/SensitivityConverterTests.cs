using FPS_Training.Data.Models;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Tests;

namespace FPS_Training.Tests
{
    [TestFixture]
    public class SensitivityConverterTests
    {
        private readonly SensitivityConverter _conv = new SensitivityConverter();

        [Test]
        public void Convert_RoundTrip_ReturnsToOriginal()
        {
            // cs2 sens=2, dpi=800 -> valorant -> 回到 cs2 应≈ 2
            var from = new SensitivityProfile("cs2", 2f, 800);
            float toValorant = _conv.Convert(from, "valorant");
            Assert.Greater(toValorant, 0f);

            var back = new SensitivityProfile("valorant", toValorant, 800);
            float toCs2 = _conv.Convert(back, "cs2");
            Assert.AreEqual(2f, toCs2, 1e-3f, "往返换算应回到原始灵敏度");
        }

        [Test]
        public void GetCmPer360_UsesFormula()
        {
            // cm/360 = 2.54*360 / (dpi * sens * coef); cs2 系数为 Source 引擎 yaw 系数 0.022
            // （2026-10-14 系数修正：原为 1.0，与设置页 ApplySensPreset 写死的 0.022 矛盾，已统一为 0.022）
            var p = new SensitivityProfile("cs2", 2f, 800);
            float expected = (2.54f * 360f) / (800f * 2f * 0.022f);
            Assert.AreEqual(expected, _conv.GetCmPer360(p), 1e-4f);
        }

        [Test]
        public void Normalize_FillsCmPer360()
        {
            var p = new SensitivityProfile("cs2", 1f, 800); // CmPer360=0
            _conv.Normalize(p);
            Assert.Greater(p.CmPer360, 0f);
        }

        [Test]
        public void Convert_UnsupportedGame_Throws()
        {
            var from = new SensitivityProfile("cs2", 1f, 800);
            Assert.Throws<System.ArgumentException>(() => _conv.Convert(from, "not_a_game"));
        }

        [Test]
        public void Convert_NullProfile_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(() => _conv.Convert(null, "valorant"));
        }

        [Test]
        public void SupportedGames_ContainsFourTitles()
        {
            Assert.AreEqual(4, _conv.SupportedGames.Count);
            Assert.Contains(_conv.SupportedGames, "cs2");
            Assert.Contains(_conv.SupportedGames, "apex");
        }
    }
}
