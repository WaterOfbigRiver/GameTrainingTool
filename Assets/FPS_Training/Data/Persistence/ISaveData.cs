using System;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// 存档数据契约（Z3，2026-10-21）：所有持久化到磁盘的 JSON 根对象实现此接口，
    /// 以获得「版本字段 + 迁移钩子」能力，避免旧档在不同程序版本间被静默误读。
    ///
    /// 设计要点：接口刻意用 <see cref="GetSaveVersion"/> / <see cref="SetSaveVersion"/> 方法桥，
    /// 而非 <c>int SaveVersion { get; set; }</c> 属性——因为 JsonUtility 只序列化公共字段、不序列化
    /// 属性，version 必须落在可被序列化 / 反序列化的公共字段上。具体载体见 <see cref="SaveDataBase"/>
    /// （它持有 <c>public int SaveVersion</c> 字段并桥接到本接口方法），各根类继承它即可，无需重复样板。
    ///
    /// <see cref="JsonRepository{T}.Load"/> 在反序列化后软检测（<c>is ISaveData</c>），不强制泛型约束，
    /// 以免波及未实现该接口的历史 / 测试类型。
    /// </summary>
    public interface ISaveData
    {
        /// <summary>读取存档文件中的版本号（缺失该字段的旧档反序列化后为 0）</summary>
        int GetSaveVersion();

        /// <summary>写回当前版本号（迁移完成后调用，使下次落盘带新版本）</summary>
        void SetSaveVersion(int v);

        /// <summary>程序当前期望版本；Load 时若 <c>GetSaveVersion() &lt; CurrentSaveVersion</c> 即触发 <see cref="Migrate"/></summary>
        int CurrentSaveVersion { get; }

        /// <summary>
        /// 从 <paramref name="fromVersion"/> 迁移到当前版本。缺字段已由 JsonUtility 补默认值，
        /// 此方法仅做真正需要代码介入的口径转换，保持幂等。
        /// </summary>
        void Migrate(int fromVersion);
    }

    /// <summary>
    /// Z3（2026-10-21）：<see cref="ISaveData"/> 的默认实现载体。持有可被 JsonUtility 序列化的
    /// 公共字段 <c>SaveVersion</c>，并桥接到接口方法，使各存档根类只需继承本类即可获得版本能力，
    /// 不必重复样板。未来某存档需要差异化迁移时，override <see cref="Migrate"/> 即可。
    /// </summary>
    [Serializable]
    public abstract class SaveDataBase : ISaveData
    {
        /// <summary>存档版本号（公共字段，被 JsonUtility 序列化进磁盘；旧档缺此字段反序列化后为 0）</summary>
        public int SaveVersion = 1;

        public int GetSaveVersion() => SaveVersion;
        public void SetSaveVersion(int v) => SaveVersion = v;
        public int CurrentSaveVersion => 1;
        public virtual void Migrate(int fromVersion) { /* 暂无历史迁移；未来按 fromVersion 逐版本转换 */ }
    }
}
