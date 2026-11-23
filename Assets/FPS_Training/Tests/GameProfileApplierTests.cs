using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Features.GameProfiles;
using FPS_Training.Features.Sensitivity;

namespace FPS_Training.Tests
{
    /// <summary>
    /// M2 按游戏预设联动：应用漏斗门禁。
    /// 套用 = 灵敏度（cm/360 + DPI 反推，经既有 SensitivityConverter 系数表）+ FOV
    /// + 推荐计划 + TargetGameProfileId 持久化；
    /// 场景叠加只填「0 = 沿用默认」的字段，场景显式值不触碰，且不得改写场景库注册表实例。
    /// </summary>
    [TestFixture]
    public class GameProfileApplierTests
    {
        private readonly SensitivityConverter _converter = new SensitivityConverter();

        [Test]
        public void Apply_WritesSensitivityFovPlanAndProfileId()
        {
            var settings = new GameSettings { DPI = 800 };
            var profile = new GameProfile
            {
                GameId = "deltaforce",
                FovSuggested = 103f,
                CmPer360Suggested = 42f,
                RecommendedPlanId = "plan_advanced",
            };
            GameProfileApplier.Apply(profile, settings, _converter);
            // 与设置页 ApplySensPreset 同公式：sens = 914.4 / (cm × 0.022 × DPI)（经 Convert 同游戏反推）
            var expected = 914.4f / (42f * 0.022f * 800f);
            Assert.AreEqual(expected, settings.MouseSensitivity, 0.0001f, "灵敏度应由 cm/360 + 当前 DPI 反推");
            Assert.AreEqual(settings.MouseSensitivity, settings.MouseSensitivityY, 0.0001f, "Y 灵敏度应与 X 同步");
            Assert.AreEqual(103f, settings.FOV, 0.001f, "FOV 应写入预设建议值");
            Assert.AreEqual("plan_advanced", settings.RecommendedPlanId, "推荐计划应记录为当前选中计划");
            Assert.AreEqual("deltaforce", settings.TargetGameProfileId, "目标游戏应持久化（进局叠加依据）");
            Assert.AreEqual("deltaforce", settings.SensitivityGameId, "灵敏度换算口径应切到该游戏");
        }

        [Test]
        public void Apply_UnsupportedGameId_SkipsSensitivityButWritesRest()
        {
            var settings = new GameSettings { DPI = 800, MouseSensitivity = 1.5f, MouseSensitivityY = 1.5f };
            var profile = new GameProfile
            {
                GameId = "future_game",
                FovSuggested = 100f,
                CmPer360Suggested = 40f,
                RecommendedPlanId = "plan_beginner",
            };
            GameProfileApplier.Apply(profile, settings, _converter);
            Assert.AreEqual(1.5f, settings.MouseSensitivity, 0.0001f, "换算器不支持的游戏应跳过灵敏度（不写坏值）");
            Assert.AreEqual(1.5f, settings.MouseSensitivityY, 0.0001f);
            Assert.AreEqual(100f, settings.FOV, 0.001f, "FOV 照常写入");
            Assert.AreEqual("plan_beginner", settings.RecommendedPlanId, "推荐计划照常写入");
            Assert.AreEqual("future_game", settings.TargetGameProfileId, "目标游戏照常持久化");
        }

        [Test]
        public void ApplyScenarioOverride_FillsOnlyZeroFields_AndDoesNotTouchRegistryInstance()
        {
            Assert.IsTrue(GameProfileLibrary.TryGet("deltaforce", out var profile),
                "deltaforce 预设应可获取（随包 JSON 或内置表）");
            var settings = new GameSettings { TargetGameProfileId = "deltaforce" };
            var sc = new TrainingScenario
            {
                ModeId = "flick",
                TargetCount = 8,
                DurationSec = 90f,
                TargetSpeed = 0f,      // 预设也未配 → 保持 0
                SpawnArcHalfDeg = 0f,  // 场景未配 → 应被预设 45° 填充
            };
            var merged = GameProfileApplier.ApplyScenarioOverride(sc, settings);
            Assert.AreEqual(8, merged.TargetCount, "场景显式值不得被预设覆盖");
            Assert.AreEqual(90f, merged.DurationSec, 0.001f, "场景显式值不得被预设覆盖");
            Assert.AreEqual(0f, merged.TargetSpeed, 0.001f, "预设 0 值 = 不覆盖");
            Assert.AreEqual(45f, merged.SpawnArcHalfDeg, 0.001f, "场景 0 值字段应被预设填充");
            Assert.AreEqual(45f, profile.DefaultScenario.spawnArcHalfDeg, 0.001f);
            Assert.AreEqual(0f, sc.SpawnArcHalfDeg, 0.001f, "叠加必须产新实例，不得改写场景库注册表对象");
            Assert.AreEqual(8, sc.TargetCount, "注册表原实例任何字段都不得被改动");
        }

        [Test]
        public void ApplyScenarioOverride_NoProfileSelected_ZeroChange()
        {
            var settings = new GameSettings { TargetGameProfileId = "" };
            var sc = new TrainingScenario { ModeId = "flick", TargetSpeed = 0f, SpawnArcHalfDeg = 0f };
            var merged = GameProfileApplier.ApplyScenarioOverride(sc, settings);
            Assert.IsTrue(ReferenceEquals(sc, merged), "未选目标游戏时应原样返回同一实例，零改动");
        }

        // ===== 拯救人质 · 劫匪人数（2026-10-20 训练库自定义） =====

        [Test]
        public void CloneScenario_GoalValueOverride_LeavesOriginalUntouched()
        {
            // ScenarioToConfig 劫匪数覆盖链路：ApplyScenarioOverride 未选预设时原样返回注册表对象，
            // 覆盖 GoalValue 必须先 CloneScenario——本用例锁死「克隆后改、原实例零污染」契约。
            var sc = new TrainingScenario { ModeId = "hostage", GoalValue = 3f, TargetCount = 9 };
            var copy = GameProfileApplier.CloneScenario(sc);
            copy.GoalValue = 6f;
            Assert.AreEqual(6f, copy.GoalValue, 0.001f, "克隆副本应承载覆盖值");
            Assert.AreEqual(3f, sc.GoalValue, 0.001f, "场景库注册表对象的 GoalValue 不得被覆盖污染");
            Assert.AreEqual(9, copy.TargetCount, "克隆应保留 TargetCount（无辜者 = TargetCount − 劫匪数）");
        }

        [Test]
        public void HostageScenarios_GoalValueIsTerroristCount_AndBelowTargetCount()
        {
            // HostageRescueMode 口径：匪徒数 = EndRule.GoalValue、无辜者 = TargetCount − 匪徒数。
            // 训练库 UI 按 TargetCount−1 钳制上限，依赖「场景默认 GoalValue < TargetCount」成立。
            int hostageCount = 0;
            foreach (var sc in ScenarioLibrary.All)
            {
                if (sc.ModeId != "hostage") continue;
                hostageCount++;
                Assert.IsTrue(sc.GoalValue > 0f, $"人质场景「{sc.DisplayName}」应带 GoalValue（劫匪数）");
                Assert.IsTrue(sc.TargetCount > sc.GoalValue,
                    $"人质场景「{sc.DisplayName}」默认劫匪数({sc.GoalValue})必须小于总靶数({sc.TargetCount})，保证无辜者 ≥1");
            }
            Assert.Greater(hostageCount, 0, "任务库应存在人质模式场景");
        }
    }
}
