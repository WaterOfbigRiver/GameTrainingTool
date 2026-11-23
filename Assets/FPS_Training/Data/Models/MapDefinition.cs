using System;
using System.Collections.Generic;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 地图定义（2026-10-19 自定义地图系统，见《自定义地图系统设计文档_20261019.md》）。
    /// 纯数据模型：kind/motion 存字符串（Data 层不依赖 Training 层的 PropKind/PropMotion），
    /// 由 Training.Environment.MapPropMapper 负责字符串 → 枚举映射与非法值过滤。
    /// </summary>
    [Serializable]
    public class MapDefinition
    {
        public string Id;                // 唯一 ID，场景 MapId 引用；"_template" 后缀为模板条目
        public string DisplayName;       // 展示名（2026-10-20 起由地图下拉直接消费）
        public string Description;       // 布局说明（预留）
        public string Author;
        public List<MapProp> Props = new List<MapProp>();       // 精确摆放的环境物（对应 Spawn）
        public List<MapScatter> Scatter = new List<MapScatter>(); // 环形散布（对应 ScatterRing）

        /// <summary>
        /// 适用模式白名单（2026-10-20 地图下拉，见《战术对抗系统设计文档_20261020.md》§7.1）：
        /// 逗号分隔的 modeId 列表（如 "comprehensive,skirmish,hostage"）。
        /// **空/null = 全模式通用**（默认值 = 旧行为，既有 maps.json 无需改字段即保持通用）。
        /// 用途：下拉里只列出对当前场景适用的地图（对称靶场不出现在乱斗里——无掩体的乱斗会退化成对枪）。
        /// </summary>
        public string Modes;

        /// <summary>模板条目（id 以 _template 结尾）：仅作为 maps.json 的复制源，不参与场景绑定校验。</summary>
        public bool IsTemplate =>
            !string.IsNullOrEmpty(Id) && Id.EndsWith("_template", StringComparison.Ordinal);

        /// <summary>
        /// 该地图是否适用于指定模式。Modes 为空 → 通用（恒 true）。
        /// 大小写不敏感、允许空格（人工改 maps.json 时手抖的容错）。
        /// </summary>
        public bool SupportsMode(string modeId)
        {
            if (string.IsNullOrEmpty(Modes)) return true;
            if (string.IsNullOrEmpty(modeId)) return true;
            foreach (var part in Modes.Split(','))
            {
                var m = part.Trim();
                if (string.Equals(m, modeId, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    /// <summary>单个环境物：极坐标（angle°顺时针，0=玩家正前；dist 米）+ 尺寸 [x,y,z]。</summary>
    [Serializable]
    public class MapProp
    {
        public string Kind;              // PropKind 小写字符串（cover/obstacle/house/...）
        public string Motion = "static"; // static | patrol | circular（仅 vehicle/horse 支持 dynamic）
        public float Speed;              // 巡逻/绕环速度 m/s（static 忽略）
        public float Range;              // 巡逻半程 / 绕环半径（static 忽略）
        public float Angle;              // 方位角（度）
        public float Dist;               // 距玩家出生点距离（m；<2 将被出生点护栏拒绝）
        public bool FaceCenter;          // true=正面朝向玩家（窗墙/夹缝用）；false=朝向 angle 方向
        public float[] Size = { 1f, 1f, 1f }; // [x, y, z] 米
    }

    /// <summary>环形散布：minDist~maxDist 米环带内均匀撒 count 个（布局种子固定 → 同版本可复现）。</summary>
    [Serializable]
    public class MapScatter
    {
        public string Kind;
        public float MinDist;
        public float MaxDist;
        public int Count;
        public float[] Size = { 1f, 1f, 1f };
    }
}
