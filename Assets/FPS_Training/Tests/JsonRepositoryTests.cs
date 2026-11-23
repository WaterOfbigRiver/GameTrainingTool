using System.IO;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// JsonRepository 持久化门禁（F2，2026-10-20）：
    /// 旧实现 Save 用 WriteAllText+Delete+Move，Delete 与 Move 之间崩溃会整档丢失。
    /// 修复后 Save 先落 .tmp、再把旧档保留为 .bak 后原子覆盖——任意时刻磁盘至少留存一份。
    /// 另验证坏档 Load 回落默认值而非抛异常、并保留 .bak 便于恢复。
    /// </summary>
    [TestFixture]
    public class JsonRepositoryTests
    {
        [System.Serializable]
        private class RepoSample : SaveDataBase
        {
            public float Value;
            public int Count;
            public bool Migrated;
            public override void Migrate(int fromVersion) { Migrated = true; }
        }

        private string PathOf(string name) => Path.Combine(Application.persistentDataPath, name);

        private void Cleanup(string name)
        {
            var p = PathOf(name);
            foreach (var ext in new[] { "", ".tmp", ".bak" })
            {
                var f = p + ext;
                if (File.Exists(f)) File.Delete(f);
            }
        }

        [Test]
        public void Save_WritesFile_AndKeepsPreviousAsBak()
        {
            var name = "jrepo_save_bak.json";
            Cleanup(name);
            try
            {
                var repo = new JsonRepository<RepoSample>(name);
                repo.Save(new RepoSample { Value = 0.5f, Count = 1 });
                Assert.IsTrue(File.Exists(PathOf(name)), "Save 后主文件应存在");
                Assert.IsFalse(File.Exists(PathOf(name) + ".bak"), "首次 Save 不应产生 .bak（无旧档）");

                repo.Save(new RepoSample { Value = 0.9f, Count = 2 });
                Assert.IsTrue(File.Exists(PathOf(name) + ".bak"), "二次 Save 应把旧档保留为 .bak（F2：防崩溃丢档）");
                Assert.AreEqual(0.9f, repo.Load().Value, 0.0001f, "主文件应为新内容");
            }
            finally
            {
                Cleanup(name);
            }
        }

        [Test]
        public void Load_CorruptFile_ReturnsDefault_AndPreservesBak()
        {
            var name = "jrepo_corrupt.json";
            Cleanup(name);
            try
            {
                var repo = new JsonRepository<RepoSample>(name);
                repo.Save(new RepoSample { Value = 0.3f, Count = 7 });
                // 破坏主文件
                File.WriteAllText(PathOf(name), "{ this is not valid json ");
                var loaded = repo.Load();
                Assert.IsTrue(loaded != null, "坏档应回落默认值而非抛异常");
                Assert.IsTrue(File.Exists(PathOf(name) + ".bak"), "坏档应被保留为 .bak 便于恢复");
            }
            finally
            {
                Cleanup(name);
            }
        }

        [Test]
        public void Save_Null_Throws()
        {
            var name = "jrepo_null.json";
            Cleanup(name);
            try
            {
                var repo = new JsonRepository<RepoSample>(name);
                Assert.Throws<System.ArgumentNullException>(() => repo.Save(null));
            }
            finally
            {
                Cleanup(name);
            }
        }

        [Test]
        public void Load_OldVersion_TriggersMigrate()
        {
            var name = "jrepo_migrate.json";
            Cleanup(name);
            try
            {
                // 模拟旧版存档：显式 SaveVersion=0（旧程序无此字段时反序列化也为 0）
                File.WriteAllText(PathOf(name), "{\"Value\":0.5,\"Count\":3,\"SaveVersion\":0}");
                var repo = new JsonRepository<RepoSample>(name);
                var loaded = repo.Load();
                Assert.IsTrue(loaded.Migrated, "旧版本存档（SaveVersion < 当前）应触发 Migrate 钩子");
                Assert.AreEqual(1, loaded.SaveVersion, "迁移后 SaveVersion 应升级到当前版本");
            }
            finally
            {
                Cleanup(name);
            }
        }
    }
}
