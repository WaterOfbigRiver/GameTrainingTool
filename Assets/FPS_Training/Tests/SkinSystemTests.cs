using System;
using System.Collections.Generic;
using System.IO;
using FPS_Training.Data.Content;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 皮肤换装系统门禁（2026-10-20）：
    /// ① 解析器版本门 / 必填 / 命名规范 / 枚举封闭集 / tint 解析 / sizeScale 钳制；
    /// ② 随包 base 包契约（manifest 声明皮肤 id、skins.json 解析出 2 套示例）；
    /// ③ SkinStore 加载 base + 覆盖链可追溯（Provenance）+ 回落。
    /// 视觉白名单约束（只换视觉，不动判定）由设计文档 §9.7 强制，本测试覆盖解析层拦截。
    /// </summary>
    [TestFixture]
    public class SkinSystemTests
    {
        private static string ReadShippedBase(string file)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "Content", "base", file);
            Assert.IsTrue(File.Exists(path), $"随包内容缺失: {path}");
            return File.ReadAllText(path);
        }

        // ========== ① 解析器 ==========

        [Test]
        public void Parser_ValidSkins_ParsesAndSkipsTemplate()
        {
            var json = @"{""version"":1,""skins"":[
                {""id"":""a"",""category"":""character"",""character"":{""tint"":""#ff0000""}},
                {""id"":""a_template"",""category"":""character""},
                {""id"":""b"",""category"":""weapon"",""weapon"":{""skinId"":""x""}}
            ]}";
            var ok = SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.IsTrue(ok);
            Assert.AreEqual(2, skins.Count, "模板条目（_template 后缀）不应进入注册表");
            Assert.IsFalse(skins.Exists(s => s.Id == "a_template"));
        }

        [Test]
        public void Parser_VersionMismatch_RejectsWholeFile()
        {
            var json = @"{""version"":2,""skins"":[{""id"":""a"",""category"":""character""}]}";
            var ok = SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.IsFalse(ok, "version!=1 应整份回落");
            Assert.AreEqual(0, skins.Count);
            Assert.IsTrue(errors.Count > 0);
        }

        [Test]
        public void Parser_InvalidCategory_SkipsThatSkinOnly()
        {
            var json = @"{""version"":1,""skins"":[
                {""id"":""good"",""category"":""character""},
                {""id"":""bad"",""category"":""spaceship""}
            ]}";
            var ok = SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.IsTrue(ok, "单条非法只跳过该条");
            Assert.AreEqual(1, skins.Count);
            Assert.AreEqual("good", skins[0].Id);
        }

        [Test]
        public void Parser_ReservedDefaultId_Rejected()
        {
            var json = @"{""version"":1,""skins"":[{""id"":""default"",""category"":""character""}]}";
            var ok = SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.IsTrue(ok);
            Assert.AreEqual(0, skins.Count, "default 为保留字，玩家/Mod 包不得声明");
        }

        [Test]
        public void Parser_BadIdNaming_Rejected()
        {
            var json = @"{""version"":1,""skins"":[{""id"":""Bad Id"",""category"":""character""}]}";
            var ok = SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.IsTrue(ok);
            Assert.AreEqual(0, skins.Count, "id 必须符合 ^[a-z][a-z0-9_]*$");
        }

        [Test]
        public void Parser_TintParse_SetsHasTintAndClampsSizeScale()
        {
            var json = @"{""version"":1,""skins"":[{""id"":""c"",""category"":""character"",""character"":{""tint"":""#2a3b4c"",""sizeScale"":9.0}}]}";
            SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.AreEqual(1, skins.Count, string.Join(";", errors));
            var s = skins[0];
            Assert.IsTrue(s.HasTint, "tint 应被解析为 HasTint=true");
            Assert.AreEqual(2.0f, s.SizeScale, 0.001f, "sizeScale 应被钳制到 2.0");
            Assert.IsTrue(Math.Abs(s.Tint.b - (0x4c / 255f)) < 0.02f, "tint 蓝色分量应≈0.298");
        }

        [Test]
        public void Parser_InvalidTint_FallsBackNoTint()
        {
            var json = @"{""version"":1,""skins"":[{""id"":""c"",""category"":""character"",""character"":{""tint"":""notacolor""}}]}";
            SkinParser.TryParseSkins(json, out var skins, out var errors);
            Assert.AreEqual(1, skins.Count);
            Assert.IsFalse(skins[0].HasTint, "非法 tint 应回落默认（不丢弃整条）");
        }

        // ========== ② 随包 base 契约 ==========

        [Test]
        public void ShippedBaseManifest_DeclaresSkinIds()
        {
            var ok = ContentParser.TryParseManifest(ReadShippedBase("manifest.json"), out var mf, out var error);
            Assert.IsTrue(ok, error);
            Assert.Contains(mf.provides, "builtin_swat");
            Assert.Contains(mf.provides, "builtin_gold");
        }

        [Test]
        public void ShippedBaseSkins_ParsesTwoSkins()
        {
            var ok = SkinParser.TryParseSkins(ReadShippedBase("skins.json"), out var skins, out var errors);
            Assert.IsTrue(ok, string.Join(";", errors));
            Assert.IsTrue(skins.Exists(s => s.Id == "builtin_swat" && s.Category == SkinCategory.Character));
            Assert.IsTrue(skins.Exists(s => s.Id == "builtin_gold" && s.Category == SkinCategory.Weapon));
        }

        // ========== ③ SkinStore 加载 + 覆盖链 ==========

        [Test]
        public void SkinStore_LoadsBaseAndResolves()
        {
            var baseDir = Path.Combine(Application.streamingAssetsPath, "Content", "base");
            var modsRoot = Path.Combine(Path.GetTempPath(), "aimdojo_skinmods_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(modsRoot);
            try
            {
                var reg = SkinStore.Load(baseDir, modsRoot, out var errors);
                Assert.IsTrue(reg.Has("builtin_swat"), "base 皮肤应被注册");
                Assert.IsTrue(reg.Has("builtin_gold"));
                Assert.AreEqual("base", reg.Provenance("builtin_swat"));
                var swat = reg.GetOrDefault("builtin_swat");
                Assert.IsTrue(swat.HasTint);
                Assert.IsTrue(swat.Tint.b > swat.Tint.r, "特警套装应为深色（蓝>红）");
            }
            finally
            {
                Directory.Delete(modsRoot, true);
            }
        }

        [Test]
        public void SkinStore_PlayerPackOverridesBase_AndProvenanceTraces()
        {
            var baseDir = Path.Combine(Application.streamingAssetsPath, "Content", "base");
            var modsRoot = Path.Combine(Path.GetTempPath(), "aimdojo_skinmods_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(modsRoot);
            // 玩家包：覆盖 builtin_swat 为一个不同 tint，并新增一个武器皮肤
            var packDir = Path.Combine(modsRoot, "my_mod");
            Directory.CreateDirectory(packDir);
            File.WriteAllText(Path.Combine(packDir, "manifest.json"),
                "{\"id\":\"my_mod\",\"version\":\"1.0.0\",\"schema\":1,\"dependencies\":[],\"provides\":[\"builtin_swat\",\"mod_red\"]}");
            File.WriteAllText(Path.Combine(packDir, "skins.json"),
                "{\"version\":1,\"skins\":[{\"id\":\"builtin_swat\",\"category\":\"character\",\"character\":{\"tint\":\"#ff0000\"}},{\"id\":\"mod_red\",\"category\":\"weapon\",\"weapon\":{\"skinId\":\"red\"}}]}");
            try
            {
                var reg = SkinStore.Load(baseDir, modsRoot, out var errors);
                Assert.IsTrue(reg.Has("builtin_swat"));
                Assert.IsTrue(reg.Has("mod_red"), "玩家包新增皮肤应被注册");
                Assert.AreEqual("base → my_mod", reg.Provenance("builtin_swat"), "覆盖链应可追溯 base → my_mod");
                Assert.IsTrue(reg.GetOrDefault("builtin_swat").Tint.r > 0.8f, "玩家包应覆盖为红色");
            }
            finally
            {
                Directory.Delete(modsRoot, true);
            }
        }
    }
}
