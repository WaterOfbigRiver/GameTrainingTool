using System;
using System.IO;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// JSON 文件仓库实现（原子写入：先写临时文件再 rename）
    /// </summary>
    public class JsonRepository<T> : IRepository<T> where T : class, new()
    {
        private readonly string _filePath;

        public JsonRepository(string fileName)
        {
            _filePath = Path.Combine(Application.persistentDataPath, fileName);
        }

        public T Load()
        {
            if (!File.Exists(_filePath)) return new T();
            try
            {
                var json = File.ReadAllText(_filePath);
                if (string.IsNullOrEmpty(json)) return new T();
                var obj = JsonUtility.FromJson<T>(json);
                if (obj == null) throw new Exception("反序列化结果为空");
                // Z3（2026-10-21）：存档版本软检测——实现 ISaveData 的根对象在 Load 时自动按版本迁移。
                // 旧档（无 SaveVersion 字段）反序列化后为 0 → 触发 Migrate(0)；高于程序的档仅告警、容错读取。
                // 注：Data 层不引用 Debugging 程序集，故此处用 UnityEngine.Debug 而非 GameDebugger。
                if (obj is ISaveData sd)
                {
                    int fv = sd.GetSaveVersion();
                    if (fv < sd.CurrentSaveVersion)
                    {
                        sd.Migrate(fv);
                        sd.SetSaveVersion(sd.CurrentSaveVersion);
                        UnityEngine.Debug.Log($"[Repository] [{Path.GetFileName(_filePath)}] 存档已从版本 {fv} 迁移至 {sd.CurrentSaveVersion}");
                    }
                    else if (fv > sd.CurrentSaveVersion)
                    {
                        UnityEngine.Debug.LogWarning($"[Repository] [{Path.GetFileName(_filePath)}] 存档版本 {fv} 高于程序版本 {sd.CurrentSaveVersion}，尝试兼容读取");
                    }
                }
                return obj;
            }
            catch (Exception)
            {
                // 坏档保护（对应参考文档 D45/D46）：不静默丢失数据——
                // 把损坏的原文件保留为 .bak，便于排查/恢复，再返回默认值。
                try
                {
                    var bak = _filePath + ".bak";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(_filePath, bak);
                }
                catch { /* 备份失败不影响返回默认值 */ }
                return new T();
            }
        }

        public void Save(T data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var tmpPath = _filePath + ".tmp";
            var json = JsonUtility.ToJson(data, true);
            File.WriteAllText(tmpPath, json);
            // 2026-10-20 修复（F2）：伪原子写——旧实现 WriteAllText+Delete+Move 在 Delete 与 Move 之间崩溃会整档丢失。
            // 改为先把旧档保留为 .bak 再原子 Move（同名覆盖），任何时刻磁盘上至少有一份（旧 .bak 或新档）；
            // 跨盘时 File.Move 文件复制非瞬时仍留 .tmp 兜底（下次 Save 会先清旧 .bak 再覆盖）。
            var bakPath = _filePath + ".bak";
            if (File.Exists(bakPath)) File.Delete(bakPath);
            if (File.Exists(_filePath)) File.Move(_filePath, bakPath);
            File.Move(tmpPath, _filePath);
        }

        public void Clear()
        {
            if (File.Exists(_filePath)) File.Delete(_filePath);
        }

        public bool Exists() => File.Exists(_filePath);
    }
}
