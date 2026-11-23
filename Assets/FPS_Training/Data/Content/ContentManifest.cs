using System;

namespace FPS_Training.Data.Content
{
    /// <summary>
    /// 内容包清单（T8 内容包骨架，2026-10-16）。
    ///
    /// 约定：每个内容包目录必须含 <c>manifest.json</c>，声明包身份与能力：
    /// <code>
    /// { "id": "base", "version": "1.0.0", "schema": 1,
    ///   "dependencies": [], "provides": ["pistol", "smg", ...] }
    /// </code>
    /// - id：包唯一标识（base = 内置基线包，只读；Mods 下的玩家包更新永不覆盖）。
    /// - schema：内容 schema 版本（版本门，见 <see cref="ContentParser.CurrentSchema"/>；
    ///   字段演进必须在此加迁移逻辑后才放行新版本）。
    /// - dependencies：依赖的其他包 id（base 无依赖；加载顺序按依赖拓扑，依赖先注册）。
    /// - provides：本包提供的内容 ID 列表（当前 = 武器 ID；weapons.json 出现未声明的 ID 视为清单失实，整包拒绝）。
    ///
    /// 铁律：玩家自定义只改 JSON 数据，不做任何脚本 / DLL 加载（IL2CPP AOT 不支持 + 合规红线）。
    /// </summary>
    [Serializable]
    public class ContentManifest
    {
        public string id;
        public string version;
        public int schema;
        public string[] dependencies = new string[0];
        public string[] provides = new string[0];
    }
}
