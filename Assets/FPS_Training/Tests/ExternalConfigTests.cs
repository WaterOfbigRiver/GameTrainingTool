using System.IO;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// T4 配置外置第一刀门禁（2026-10-16）：
    /// ① 随包 JSON 与模型契约（25 条场景 / 4 套计划，手改 JSON 坏了立刻红）；
    /// ② 损坏 / 版本不符 / 缺关键字段的回落行为（T4 判据）。
    /// </summary>
    [TestFixture]
    public class ExternalConfigTests
    {
        private static string ReadShipped(string file)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "config", file);
            Assert.IsTrue(File.Exists(path), $"随包配置缺失: {path}");
            return File.ReadAllText(path);
        }

        [Test]
        public void ShippedScenariosJson_ParsesTo25Entries()
        {
            var ok = ExternalScenarioConfig.TryParse(ReadShipped("scenarios.json"), out var list, out var error);
            Assert.IsTrue(ok, $"随包 scenarios.json 应可解析: {error}");
            // 22 = 前 19 条 + 2026-10-19 三张地图场景；25 = 22 + 新兵/老兵/精英三个乱斗场景。
            Assert.AreEqual(25, list.Count, "外置场景库应与内置表同为 25 条");
            foreach (var mapId in new[] { "desert_town", "symmetric_range", "ruin_outpost" })
            {
                var sc = list.Find(s => s.MapId == mapId);
                Assert.IsTrue(sc != null, "随包 scenarios.json 缺地图绑定条目: " + mapId);
            }
        }

        [Test]
        public void LegacyV1Json_WithoutMapIdField_KeepsDefaultLayout()
        {
            var json = "{\"version\": 1, \"scenarios\": [{\"modeId\": \"track\", \"displayName\": \"旧条目\", \"category\": \"Track\"}]}";
            ExternalScenarioConfig.TryParse(json, out var list, out _);
            Assert.AreEqual("", list[0].MapId, "缺 mapId 的 v1 文件 = 空 = 沿用模式默认布局（自定义地图不 bump 版本）");
        }

        [Test]
        public void ShippedScenariosJson_KeepsMirrorBehaviorField()
        {
            ExternalScenarioConfig.TryParse(ReadShipped("scenarios.json"), out var list, out _);
            var mirror = list.Find(s => s.DisplayName == "镜像跟枪靶");
            var anti = list.Find(s => s.DisplayName == "反镜像跟枪靶");
            Assert.IsTrue(mirror != null, "镜像跟枪靶应存在");
            Assert.IsTrue(anti != null, "反镜像跟枪靶应存在");
            Assert.AreEqual("mirror", mirror.TargetBehavior, "镜像场景应带 behavior=mirror");
            Assert.AreEqual("antimirror", anti.TargetBehavior, "反镜像场景应带 behavior=antimirror");
            Assert.AreEqual(ScenarioCategory.Track, mirror.Category, "两条新场景应进跟枪分类");
            Assert.AreEqual(ScenarioCategory.Track, anti.Category);
        }

        [Test]
        public void LegacyV1Json_WithoutBehaviorField_KeepsModeDefault()
        {
            var json = "{\"version\": 1, \"scenarios\": [{\"modeId\": \"track\", \"displayName\": \"旧条目\", \"category\": \"Track\"}]}";
            var ok = ExternalScenarioConfig.TryParse(json, out var list, out _);
            Assert.IsTrue(ok, "缺 targetBehavior 的 v1 文件仍应解析——新字段不 bump 版本，旧文件零行为变更");
            Assert.AreEqual("", list[0].TargetBehavior, "缺字段 = 空 = 沿用模式默认");
        }

        [Test]
        public void ShippedScenariosJson_KeepsReflexScenarioFields()
        {
            ExternalScenarioConfig.TryParse(ReadShipped("scenarios.json"), out var list, out _);
            var reflex = list.Find(s => s.DisplayName == "瞬现反应靶");
            Assert.IsTrue(reflex != null, "瞬现反应靶应存在");
            Assert.AreEqual(1.4f, reflex.ReflexWindowSec, 0.001f, "反射窗字段应随外置迁移");
            Assert.AreEqual(45f, reflex.SpawnArcHalfDeg, 0.001f);
        }

        [Test]
        public void ShippedPlansJson_ParsesTo4PlansWithOverrides()
        {
            var ok = ExternalPlanConfig.TryParse(ReadShipped("plans.json"), out var dict, out var error);
            Assert.IsTrue(ok, $"随包 plans.json 应可解析: {error}");
            Assert.AreEqual(4, dict.Count, "外置计划应与内置表同为 4 套");
            Assert.IsTrue(dict.ContainsKey("plan_building"), "plan_building 应存在");
            var building = dict["plan_building"];
            Assert.IsTrue(building.Steps[1].ParameterOverrides != null, "建筑攻坚第 2 步应带参数覆盖");
            Assert.AreEqual(16f, building.Steps[1].ParameterOverrides["TargetCount"]);
        }

        [Test]
        public void CorruptJson_FailsWithReadableError()
        {
            var ok = ExternalScenarioConfig.TryParse("{{{ 这不是 JSON", out var list, out var error);
            Assert.IsFalse(ok, "损坏 JSON 应解析失败");
            Assert.IsTrue(list == null, "失败时不应产出数据");
            Assert.IsTrue(!string.IsNullOrEmpty(error), "应给出可读错误供回落日志");
        }

        [Test]
        public void UnsupportedVersion_Rejected()
        {
            var json = "{\"version\": 99, \"scenarios\": [{\"modeId\": \"static\", \"displayName\": \"x\", \"category\": \"Click\"}]}";
            var ok = ExternalScenarioConfig.TryParse(json, out _, out var error);
            Assert.IsFalse(ok, "未来版本应拒绝并走回落（迁移逻辑落地前不放行）");
            Assert.IsTrue(error != null && error.Contains("version"), $"错误应提及 version: {error}");
        }

        [Test]
        public void MissingDisplayName_Rejected()
        {
            var json = "{\"version\": 1, \"scenarios\": [{\"modeId\": \"static\", \"category\": \"Click\"}]}";
            var ok = ExternalScenarioConfig.TryParse(json, out _, out var error);
            Assert.IsFalse(ok, "缺 displayName 的条目应拒绝");
            Assert.IsTrue(error != null && error.Contains("modeId"), $"错误应提及 modeId: {error}");
        }

        // ===== M2 按游戏预设联动（Game Profile）外置配置 =====

        [Test]
        public void ShippedGameProfilesJson_ParsesTo4Entries()
        {
            var ok = ExternalGameProfileConfig.TryParse(ReadShipped("gameprofiles.json"), out var list, out var error);
            Assert.IsTrue(ok, $"随包 gameprofiles.json 应可解析: {error}");
            Assert.AreEqual(4, list.Count, "随包游戏预设应含 cs2/apex/valorant/deltaforce 4 条");
            var df = list.Find(p => p.GameId == "deltaforce");
            Assert.IsTrue(df != null, "deltaforce 预设应存在");
            Assert.AreEqual(103f, df.FovSuggested, 0.001f, "deltaforce 建议水平 FOV 应为 103");
            Assert.AreEqual("plan_advanced", df.RecommendedPlanId, "deltaforce 应推荐进阶计划");
            Assert.AreEqual(45f, df.DefaultScenario.spawnArcHalfDeg, 0.001f,
                "deltaforce 默认场景应收窄生成扇形（0=不覆盖语义下非 0 才生效）");
        }

        [Test]
        public void UnknownGameId_Lenient_KeptNotRejected()
        {
            var json = "{\"version\": 1, \"profiles\": [" +
                       "{\"gameId\": \"future_game\", \"displayName\": \"未来游戏\", \"fovSuggested\": 100, \"cmPer360Suggested\": 40, \"recommendedPlanId\": \"plan_beginner\"}," +
                       "{\"gameId\": \"cs2\", \"displayName\": \"CS2\", \"fovSuggested\": 90, \"cmPer360Suggested\": 50}]}";
            var ok = ExternalGameProfileConfig.TryParse(json, out var list, out var error);
            Assert.IsTrue(ok, "未知 gameId 仅告警不拒绝（宽松解析，损坏整文件才回落）");
            Assert.AreEqual(2, list.Count, "未知 gameId 条目应保留，由消费层（换算器/库）自行校验");
        }

        [Test]
        public void CorruptGameProfilesJson_FailsWithReadableError()
        {
            var ok = ExternalGameProfileConfig.TryParse("{{{ 这不是 JSON", out var list, out var error);
            Assert.IsFalse(ok, "损坏 gameprofiles.json 应解析失败（调用方回落内置表）");
            Assert.IsTrue(list == null, "失败时不应产出数据");
            Assert.IsTrue(!string.IsNullOrEmpty(error), "应给出可读错误供回落日志");
        }
    }
}
