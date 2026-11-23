using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Training.Environment;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 自定义地图系统门禁（2026-10-19，见《自定义地图系统设计文档_20261019.md》）：
    /// 1) MapLibrary：内置表 ≥9 条且 id 唯一；3 新图 + 4 模板齐备；旧双布局数据化转录的 prop 数
    ///    与代码布局逐值一致（防转录回归锚点）。
    /// 2) ExternalMapConfig：合法 JSON 解析；version 错误 / 缺 maps / 全非法 → 拒绝（调用方回落内置表）；
    ///    单条 kind 非法 / id 重复 / 空图 → 跳过该条但整体成功。
    /// 3) MapPropMapper：kind/motion 大小写不敏感、垃圾输入拒绝；dynamic 仅 vehicle/horse；
    ///    种子按 ID 稳定（散布可复现）。
    /// 4) 随包文件：maps.template.json 注释模板存在（自定义地图的复制源）。
    /// 环境物实际摆放（层归属/贴地/爬登）依赖 Unity 物理与场景，留给实机走查。
    /// </summary>
    [TestFixture]
    public class CustomMapTests
    {
        // ---- 1) MapLibrary 内置表 ----
        [Test]
        public void Builtin_HasNineUniqueIds_IncludingNewMapsAndTemplates()
        {
            var maps = MapLibrary.BuildBuiltin();
            Assert.GreaterOrEqual(maps.Count, 9, "内置表应 ≥9 条（2 旧布局 + 3 新图 + 4 模板）");
            var seen = new HashSet<string>();
            foreach (var m in maps)
                Assert.IsTrue(seen.Add(m.Id), "地图 id 必须唯一，重复: " + m.Id);

            foreach (var id in new[] { "standard", "comprehensive", "desert_town", "symmetric_range", "ruin_outpost" })
                Assert.IsTrue(MapLibrary.BuildBuiltin().Find(m => m.Id == id) != null, "缺内置地图: " + id);
            foreach (var id in new[] { "arena_template", "town_template", "field_template", "minimal_template" })
                Assert.IsTrue(MapLibrary.BuildBuiltin().Find(m => m.Id == id) != null, "缺内置模板: " + id);
        }

        [Test]
        public void Builtin_TemplateEntries_AreMarkedAsTemplates()
        {
            foreach (var id in new[] { "arena_template", "town_template", "field_template", "minimal_template" })
            {
                var m = MapLibrary.BuildBuiltin().Find(x => x.Id == id);
                Assert.IsTrue(m.IsTemplate, "模板条目应被 _template 后缀标记: " + id);
            }
            Assert.IsFalse(MapLibrary.BuildBuiltin().Find(x => x.Id == "desert_town").IsTemplate,
                "新地图不是模板");
        }

        [Test]
        public void Builtin_StandardLayout_DatafiedTranscription_MatchesCodeLayoutShape()
        {
            // 数据化转录锚点：EnvironmentField.BuildStandard = 22 props + 3 scatterRing
            var m = MapLibrary.BuildBuiltin().Find(x => x.Id == "standard");
            Assert.AreEqual(22, m.Props.Count, "standard props 数须与代码布局一致");
            Assert.AreEqual(3, m.Scatter.Count, "standard scatter 数须与代码布局一致");
            // 逐值抽查（转录易错点：动态物参数与 faceCenter 朝向）
            var vehicle = m.Props.Find(p => p.Kind == "vehicle");
            Assert.AreEqual("patrol", vehicle.Motion);
            Assert.AreEqual(6f, vehicle.Speed, 0.0001f, "标准场车辆巡逻速度须为 6");
            Assert.AreEqual(14f, vehicle.Range, 0.0001f);
            var window = m.Props.Find(p => p.Kind == "window");
            Assert.IsTrue(window.FaceCenter, "窗墙须 faceCenter（正面朝向玩家）");
        }

        [Test]
        public void Builtin_ComprehensiveLayout_DatafiedTranscription_MatchesCodeLayoutShape()
        {
            // 数据化转录锚点：EnvironmentField.BuildComprehensive = 31 props + 4 scatterRing
            var m = MapLibrary.BuildBuiltin().Find(x => x.Id == "comprehensive");
            Assert.AreEqual(31, m.Props.Count, "comprehensive props 数须与代码布局一致");
            Assert.AreEqual(4, m.Scatter.Count, "comprehensive scatter 数须与代码布局一致");
            Assert.AreEqual(4, m.Props.FindAll(p => p.Kind == "vehicle").Count, "综合战场 4 台车");
            Assert.AreEqual(2, m.Props.FindAll(p => p.Kind == "horse").Count, "综合战场 2 匹马");
            Assert.AreEqual(3, m.Props.FindAll(p => p.Kind == "window").Count, "综合战场 3 面窗墙");
        }

        [Test]
        public void Find_UnknownOrNullId_ReturnsNull()
        {
            Assert.IsTrue(MapLibrary.Find("no_such_map") == null, "未知 id 应返回 null（调用方回落默认布局）");
            Assert.IsTrue(MapLibrary.Find(null) == null, "null id 应返回 null");
            Assert.IsTrue(MapLibrary.Find("") == null, "空 id 应返回 null");
        }

        // ---- 2) ExternalMapConfig 解析 ----
        [Test]
        public void Parse_ValidJson_YieldsMaps()
        {
            var json = @"{""version"":1,""maps"":[
                {""id"":""m1"",""displayName"":""图一"",""props"":[{""kind"":""cover"",""angle"":0,""dist"":16,""size"":[5,1.2,1]}]},
                {""id"":""m2"",""scatter"":[{""kind"":""tree"",""minDist"":10,""maxDist"":30,""count"":8,""size"":[0.8,3,0.8]}]}
            ]}";
            Assert.IsTrue(ExternalMapConfig.TryParse(json, out var maps, out var error), "合法 JSON 应解析成功: " + error);
            Assert.AreEqual(2, maps.Count);
            Assert.AreEqual(1, maps[0].Props.Count);
            Assert.AreEqual(1, maps[1].Scatter.Count);
        }

        [Test]
        public void Parse_RejectsBadVersion_MissingMaps_AndAllInvalid()
        {
            ExternalMapConfig.TryParse(@"{""version"":2,""maps"":[{""id"":""x"",""props"":[{""kind"":""cover"",""size"":[1,1,1]}]}]}",
                out _, out var err1);
            Assert.IsTrue(err1 != null, "version 不符必须拒绝");
            ExternalMapConfig.TryParse(@"{""version"":1}", out _, out var err2);
            Assert.IsTrue(err2 != null, "缺 maps 必须拒绝");
            ExternalMapConfig.TryParse(@"{""version"":1,""maps"":[{""id"":""empty"",""props"":[],""scatter"":[]}]}",
                out _, out var err3);
            Assert.IsTrue(err3 != null, "空地图条目应被跳过 → 全非法时整体拒绝");
        }

        [Test]
        public void Parse_SkipsInvalidEntries_ButKeepsValidOnes()
        {
            var json = @"{""version"":1,""maps"":[
                {""id"":""a"",""props"":[{""kind"":""cover"",""size"":[1,1,1]},{""kind"":""cover"",""size"":[1,1]}]},
                {""id"":""a"",""props"":[{""kind"":""cover"",""size"":[1,1,1]}]},
                {""id"":""b"",""props"":[{""kind"":""cover"",""size"":[1,1,1]}]}
            ]}";
            Assert.IsTrue(ExternalMapConfig.TryParse(json, out var maps, out _), "存在合法条目时整体应成功");
            Assert.AreEqual(2, maps.Count, "重复 id 与坏 size 条目跳过，其余保留");
            Assert.AreEqual(1, maps[0].Props.Count, "地图内 size 长度非法的单条 prop 跳过");
        }

        [Test]
        public void TemplateFile_ShippedWithGame()
        {
            var path = System.IO.Path.Combine(Application.streamingAssetsPath, "config", "maps.template.json");
            Assert.IsTrue(System.IO.File.Exists(path), "随包须有 maps.template.json 注释模板（自定义地图复制源）");
        }

        // ---- 3) MapPropMapper ----
        [Test]
        public void Mapper_TryKind_CaseInsensitive_AndRejectsGarbage()
        {
            Assert.IsTrue(MapPropMapper.TryKind("cover", out var k1));
            Assert.AreEqual(PropKind.Cover, k1);
            Assert.IsTrue(MapPropMapper.TryKind("HOUSE", out var k2));
            Assert.AreEqual(PropKind.House, k2);
            Assert.IsFalse(MapPropMapper.TryKind("tank", out _), "未知类型拒绝");
            Assert.IsFalse(MapPropMapper.TryKind("", out _), "空串拒绝");
            Assert.IsFalse(MapPropMapper.TryKind(null, out _), "null 拒绝");
            Assert.IsFalse(MapPropMapper.TryKind("2", out _), "数字垃圾拒绝");
        }

        [Test]
        public void Mapper_DynamicOnlyForVehicleAndHorse()
        {
            Assert.IsTrue(MapPropMapper.IsDynamicAllowed(PropKind.Vehicle));
            Assert.IsTrue(MapPropMapper.IsDynamicAllowed(PropKind.Horse));
            Assert.IsFalse(MapPropMapper.IsDynamicAllowed(PropKind.Cover), "静态类型不支持 patrol/circular");
            Assert.IsFalse(MapPropMapper.IsDynamicAllowed(PropKind.Tree));
        }

        [Test]
        public void Mapper_SeedIsStablePerMapId()
        {
            Assert.AreEqual(MapPropMapper.SeedOf("desert_town"), MapPropMapper.SeedOf("desert_town"),
                "同 ID 种子必须稳定（散布可复现）");
            MapPropMapper.SeedOf(null);   // 不抛异常即可
            MapPropMapper.SeedOf("");
        }

        [Test]
        public void Mapper_ToSize_FallbacksToUnit_OnBadInput()
        {
            var s = MapPropMapper.ToSize(new[] { 2f, 1f, 0.5f });
            Assert.AreEqual(2f, s.x, 0.0001f);
            Assert.AreEqual(0.5f, s.z, 0.0001f);
            Assert.AreEqual(Vector3.one, MapPropMapper.ToSize(null), "null 兜底 (1,1,1)");
            Assert.AreEqual(Vector3.one, MapPropMapper.ToSize(new[] { 1f, 1f }), "长度不对兜底 (1,1,1)");
        }

        // ---- 4) 环境物摆放：Props/Scatter 缺失（手改 maps.json）不 NRE（F3，2026-10-20）----
        [Test]
        public void BuildArena_NullPropsOrScatter_DoesNotThrow()
        {
            var parent = new GameObject("EnvParentF3").transform;
            try
            {
                var field = new EnvironmentField(parent);
                // 手改 maps.json 时 props / scatter 字段可能缺失（null）——修复前直接 foreach NRE
                var nullDef = new MapDefinition { Id = "f3_null", Props = null, Scatter = null };
                Assert.DoesNotThrow(() => field.BuildArena(Vector3.zero, 0f, nullDef),
                    "Props/Scatter 缺失不应 NRE（F3）");

                // 空列表（非 null）同样应安全
                var emptyDef = new MapDefinition { Id = "f3_empty" };
                Assert.DoesNotThrow(() => field.BuildArena(Vector3.zero, 0f, emptyDef),
                    "空 Props/Scatter 不应异常");
            }
            finally
            {
                Object.DestroyImmediate(parent.gameObject);
            }
        }
    }
}
