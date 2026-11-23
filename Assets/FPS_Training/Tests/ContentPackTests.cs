using System;
using System.Collections.Generic;
using System.IO;
using FPS_Training.Data.Content;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// T8 内容包骨架 + 枪械参数外置门禁（2026-10-16）：
    /// ① 随包 base 包契约（manifest/weapons 与内置表等值迁移，手改坏了立刻红）；
    /// ② 解析器版本门 / 必填校验 / 可读错误（沿用 T4 范式）；
    /// ③ 玩家包同 ID 覆盖生效 + 覆盖链可追溯（T8 判据）；
    /// ④ 损坏 JSON 按包隔离跳过 / 全不可用回落内置（T8 判据）。
    /// </summary>
    [TestFixture]
    public class ContentPackTests
    {
        private static string ReadShippedBase(string file)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "Content", "base", file);
            Assert.IsTrue(File.Exists(path), $"随包内容缺失: {path}");
            return File.ReadAllText(path);
        }

        // ========== ① 随包 base 契约 ==========

        [Test]
        public void ShippedBaseManifest_ParsesAndDeclaresAllWeapons()
        {
            var ok = ContentParser.TryParseManifest(ReadShippedBase("manifest.json"), out var mf, out var error);
            Assert.IsTrue(ok, $"随包 manifest.json 应可解析: {error}");
            Assert.AreEqual("base", mf.id);
            Assert.AreEqual(ContentParser.CurrentSchema, mf.schema);
            string[] expected = { "pistol", "smg", "rifle", "machinegun", "sniper", "shotgun", "knife" };
            foreach (var id in expected)
                Assert.Contains(mf.provides, id);
        }

        [Test]
        public void ShippedBaseWeapons_ParsesTo7Weapons()
        {
            var ok = ContentParser.TryParseWeapons(ReadShippedBase("weapons.json"), out var defs, out var error);
            Assert.IsTrue(ok, $"随包 weapons.json 应可解析: {error}");
            Assert.AreEqual(7, defs.Count, "base 包应与内置表同为 7 件武器");
        }

        [Test]
        public void ShippedBaseWeapons_KeepsSignatureBallistics()
        {
            ContentParser.TryParseWeapons(ReadShippedBase("weapons.json"), out var defs, out _);
            var map = new Dictionary<string, WeaponDefinition>();
            foreach (var d in defs) map[d.id] = d;

            // 手枪：点射基线参数随迁移保持
            var pistol = map["pistol"].ToWeaponDef();
            Assert.AreEqual(34f, pistol.BaseDamage, 0.001f);
            Assert.AreEqual(0.35f, pistol.SpreadDeg, 0.001f);
            Assert.AreEqual(7, pistol.MagSize);
            Assert.AreEqual(2.6f, pistol.HeadMultiplier, 0.001f);

            // 冲锋枪：随机后坐云团（recoilPattern=random）与幅度保持
            var smg = map["smg"].ToWeaponDef();
            Assert.IsTrue(smg.RandomRecoil, "冲锋枪应保持随机后坐（recoilPattern=random）");
            Assert.AreEqual(4.0f, smg.RecoilPitchDeg, 0.001f);

            // 狙击枪：爆头倍率 + 腹/臂/腿绝对伤害覆盖保持
            var sniper = map["sniper"].ToWeaponDef();
            Assert.AreEqual(4.0f, sniper.HeadMultiplier, 0.001f);
            Assert.AreEqual(50f, sniper.AbdomenDamageOverride, 0.001f);
            Assert.AreEqual(30f, sniper.ArmDamageOverride, 0.001f);
            Assert.AreEqual(40f, sniper.LegDamageOverride, 0.001f);

            // 霰弹枪：弹丸锥角与"通用扩散让位"口径保持
            var shotgun = map["shotgun"].ToWeaponDef();
            Assert.AreEqual(6.0f, shotgun.PelletSpreadDeg, 0.001f);
            Assert.AreEqual(0f, shotgun.SpreadDeg, 0.001f);

            // 匕首：近战 + 显式 0 抖动（不被 DeriveSway 推导覆盖）+ 无冷却 + 突进 1m
            var knife = map["knife"].ToWeaponDef();
            Assert.IsTrue(knife.IsMelee);
            Assert.AreEqual(0f, knife.SwayAmplitudeDeg, 0.001f);
            Assert.AreEqual(0f, knife.MeleeCooldownSec, 0.001f);
            Assert.AreEqual(1.0f, knife.MeleeLungeDistance, 0.001f);
        }

        [Test]
        public void WeaponCatalog_ResolvesFromBasePackInEditor()
        {
            // 编辑器/批处理下 StreamingAssets 可读：目录应由 base 包驱动，值与随包 JSON 一致
            var pistol = WeaponCatalog.Get("pistol");
            Assert.AreEqual("pistol", pistol.WeaponId);
            Assert.AreEqual(34f, pistol.BaseDamage, 0.001f);
            Assert.AreEqual(7, WeaponCatalog.All.Count, "base 包 7 件覆盖内置 7 件，合并后仍 7 件");
        }

        // ========== ② 解析器门禁 ==========

        [Test]
        public void Manifest_WrongSchema_Rejected()
        {
            var ok = ContentParser.TryParseManifest(
                "{\"id\":\"x\",\"version\":\"1.0.0\",\"schema\":99}", out _, out var error);
            Assert.IsFalse(ok, "未来 schema 应拒绝（迁移逻辑落地前不放行）");
            Assert.IsTrue(error != null && error.Contains("schema"), $"错误应提及 schema: {error}");
        }

        [Test]
        public void Manifest_MissingId_Rejected()
        {
            var ok = ContentParser.TryParseManifest(
                "{\"version\":\"1.0.0\",\"schema\":1}", out _, out _);
            Assert.IsFalse(ok, "缺 id 的清单应拒绝");
        }

        [Test]
        public void Weapons_CorruptJson_FailsReadable()
        {
            var ok = ContentParser.TryParseWeapons("{{{ 不是 JSON", out _, out var error);
            Assert.IsFalse(ok);
            Assert.IsTrue(!string.IsNullOrEmpty(error), "应给出可读错误供按包回落");
        }

        [Test]
        public void Weapons_UnknownCategory_RejectedReadable()
        {
            var json = "{\"version\":1,\"weapons\":[{\"id\":\"x\",\"category\":\"LaserGun\"}]}";
            var ok = ContentParser.TryParseWeapons(json, out _, out var error);
            Assert.IsFalse(ok);
            Assert.IsTrue(error != null && error.Contains("category"), $"错误应提及 category: {error}");
        }

        [Test]
        public void Weapons_DuplicateId_Rejected()
        {
            var json = "{\"version\":1,\"weapons\":[" +
                       "{\"id\":\"x\",\"category\":\"Pistol\"},{\"id\":\"x\",\"category\":\"Smg\"}]}";
            var ok = ContentParser.TryParseWeapons(json, out _, out var error);
            Assert.IsFalse(ok);
            Assert.IsTrue(error != null && error.Contains("重复"), $"错误应提及重复: {error}");
        }

        // ========== ③④ 覆盖链与按包隔离（临时目录端到端） ==========

        private static string MakeTempDir()
        {
            var dir = Path.Combine(Path.GetTempPath(), "fps_content_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void WritePackage(string dir, string manifestJson, string weaponsJson)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "manifest.json"), manifestJson);
            if (weaponsJson != null)
                File.WriteAllText(Path.Combine(dir, "weapons.json"), weaponsJson);
        }

        private const string BaseWeaponsJson =
            "{\"version\":1,\"weapons\":[{\"id\":\"pistol\",\"category\":\"Pistol\"," +
            "\"ballistics\":{\"fireRateRpm\":360,\"baseDamage\":34},\"appearance\":{\"displayName\":\"手枪\"}}]}";

        [Test]
        public void Store_ModOverridesBase_AndRecordsProvenanceChain()
        {
            string baseDir = MakeTempDir(), modsRoot = MakeTempDir();
            try
            {
                WritePackage(baseDir,
                    "{\"id\":\"base\",\"version\":\"1.0.0\",\"schema\":1,\"dependencies\":[],\"provides\":[\"pistol\"]}",
                    BaseWeaponsJson);
                WritePackage(Path.Combine(modsRoot, "mod_x"),
                    "{\"id\":\"mod_x\",\"version\":\"0.0.1\",\"schema\":1,\"dependencies\":[\"base\"],\"provides\":[\"pistol\"]}",
                    "{\"version\":1,\"weapons\":[{\"id\":\"pistol\",\"category\":\"Pistol\"," +
                    "\"ballistics\":{\"fireRateRpm\":360,\"baseDamage\":99},\"appearance\":{\"displayName\":\"玩家手枪\"}}]}");

                var reg = ContentStore.Load(baseDir, modsRoot, out var errors);
                Assert.AreEqual(0, errors.Count, "不应有装载错误: " + string.Join(";", errors));
                Assert.IsTrue(reg.TryGetWeapon("pistol", out var def), "覆盖后 pistol 仍应可查");
                Assert.AreEqual(99f, def.BaseDamage, 0.001f, "玩家包同 ID 应覆盖 base 包");
                Assert.AreEqual("base → mod_x", reg.Provenance("pistol"), "应记录完整覆盖链");
            }
            finally { Directory.Delete(baseDir, true); Directory.Delete(modsRoot, true); }
        }

        [Test]
        public void Store_BrokenModJson_SkipsOnlyThatMod()
        {
            string baseDir = MakeTempDir(), modsRoot = MakeTempDir();
            try
            {
                WritePackage(baseDir,
                    "{\"id\":\"base\",\"version\":\"1.0.0\",\"schema\":1,\"dependencies\":[],\"provides\":[\"pistol\"]}",
                    BaseWeaponsJson);
                WritePackage(Path.Combine(modsRoot, "mod_bad"),
                    "{\"id\":\"mod_bad\",\"version\":\"0.0.1\",\"schema\":1,\"dependencies\":[\"base\"],\"provides\":[\"pistol\"]}",
                    "{{{ 损坏");

                var reg = ContentStore.Load(baseDir, modsRoot, out var errors);
                Assert.AreEqual(1, errors.Count, "仅损坏包应报错");
                Assert.IsTrue(reg.TryGetWeapon("pistol", out var def), "base 包武器应不受影响");
                Assert.AreEqual(34f, def.BaseDamage, 0.001f);
                Assert.AreEqual("base", reg.Provenance("pistol"), "覆盖链应保持 base 来源");
            }
            finally { Directory.Delete(baseDir, true); Directory.Delete(modsRoot, true); }
        }

        [Test]
        public void Store_MissingDependency_PackageRejected()
        {
            string baseDir = MakeTempDir(), modsRoot = MakeTempDir();
            try
            {
                WritePackage(baseDir,
                    "{\"id\":\"base\",\"version\":\"1.0.0\",\"schema\":1,\"dependencies\":[],\"provides\":[\"pistol\"]}",
                    BaseWeaponsJson);
                WritePackage(Path.Combine(modsRoot, "mod_orphan"),
                    "{\"id\":\"mod_orphan\",\"version\":\"0.0.1\",\"schema\":1,\"dependencies\":[\"不存在包\"],\"provides\":[]}",
                    null);

                var reg = ContentStore.Load(baseDir, modsRoot, out var errors);
                Assert.AreEqual(1, errors.Count, "缺依赖的包应被拒绝");
                Assert.IsTrue(errors[0].Contains("mod_orphan"), $"错误应指向被拒包: {errors[0]}");
                Assert.AreEqual(1, reg.Count, "base 不受影响");
            }
            finally { Directory.Delete(baseDir, true); Directory.Delete(modsRoot, true); }
        }

        [Test]
        public void Store_NoPackagesAtAll_EmptyRegistryNoThrow()
        {
            string baseDir = MakeTempDir(), modsRoot = MakeTempDir();
            try
            {
                var reg = ContentStore.Load(baseDir, modsRoot, out var errors);
                Assert.AreEqual(0, reg.Count, "无任何内容包应得空注册表（上层回落内置）");
                Assert.AreEqual(1, errors.Count, "应给出可读回落原因");
            }
            finally { Directory.Delete(baseDir, true); Directory.Delete(modsRoot, true); }
        }

        [Test]
        public void Store_WeaponIdNotInProvides_PackageRejected()
        {
            string baseDir = MakeTempDir(), modsRoot = MakeTempDir();
            try
            {
                WritePackage(baseDir,
                    "{\"id\":\"base\",\"version\":\"1.0.0\",\"schema\":1,\"dependencies\":[],\"provides\":[\"pistol\"]}",
                    BaseWeaponsJson);
                WritePackage(Path.Combine(modsRoot, "mod_liar"),
                    "{\"id\":\"mod_liar\",\"version\":\"0.0.1\",\"schema\":1,\"dependencies\":[\"base\"],\"provides\":[]}",
                    "{\"version\":1,\"weapons\":[{\"id\":\"rifle\",\"category\":\"AssaultRifle\"}]}");

                var reg = ContentStore.Load(baseDir, modsRoot, out var errors);
                Assert.AreEqual(1, errors.Count, "provides 未声明的武器 = 清单失实，应整包拒绝");
                Assert.IsTrue(errors[0].Contains("provides"), $"错误应提及 provides: {errors[0]}");
                Assert.IsFalse(reg.TryGetWeapon("rifle", out _), "失实包的武器不得注册");
            }
            finally { Directory.Delete(baseDir, true); Directory.Delete(modsRoot, true); }
        }
    }
}
