using System;
using UnityEngine;

namespace FPS_Training.Training.Environment
{
    /// <summary>
    /// 地图定义字符串 → 环境物枚举的映射与合法性判定（2026-10-19 自定义地图系统）。
    /// 纯静态、无副作用：EnvironmentField.BuildArena(MapDefinition) 在运行时调用，
    /// 门禁测试直接断言口径（unknown kind 拒绝 / dynamic 仅 vehicle/horse / 种子稳定）。
    /// </summary>
    public static class MapPropMapper
    {
        /// <summary>kind 字符串（不区分大小写）→ PropKind；未知/空/纯数字返回 false。</summary>
        public static bool TryKind(string kind, out PropKind value)
        {
            value = default;
            if (string.IsNullOrWhiteSpace(kind)) return false;
            var s = kind.Trim();
            if (int.TryParse(s, out _)) return false;   // Enum.TryParse 会把 "2" 解析成枚举值 2——垃圾输入必须拒绝
            if (!Enum.TryParse(s, true, out PropKind parsed)) return false;
            if (!Enum.IsDefined(typeof(PropKind), parsed)) return false;
            value = parsed;
            return true;
        }

        /// <summary>motion 字符串（不区分大小写）→ PropMotion；未知/空/纯数字返回 false（调用方回落 Static）。</summary>
        public static bool TryMotion(string motion, out PropMotion value)
        {
            value = default;
            if (string.IsNullOrWhiteSpace(motion)) return false;
            var s = motion.Trim();
            if (int.TryParse(s, out _)) return false;   // 同 TryKind：拒数字垃圾
            if (!Enum.TryParse(s, true, out PropMotion parsed)) return false;
            if (!Enum.IsDefined(typeof(PropMotion), parsed)) return false;
            value = parsed;
            return true;
        }

        /// <summary>动态运动（patrol/circular）仅允许车辆与马匹——其余类型强制 Static。</summary>
        public static bool IsDynamicAllowed(PropKind kind) =>
            kind == PropKind.Vehicle || kind == PropKind.Horse;

        /// <summary>尺寸数组 → Vector3（null/长度不对 → (1,1,1) 兜底；ExternalMapConfig 已先校验长度 3）。</summary>
        public static Vector3 ToSize(float[] size)
        {
            if (size == null || size.Length != 3) return Vector3.one;
            return new Vector3(
                Mathf.Max(0.1f, size[0]),
                Mathf.Max(0.1f, size[1]),
                Mathf.Max(0.1f, size[2]));
        }

        /// <summary>地图 ID → 布局散布种子（FNV-1a 32 位）：同版本同 ID 稳定，散布可复现。</summary>
        public static int SeedOf(string mapId)
        {
            unchecked
            {
                uint hash = 2166136261u;
                var s = mapId ?? "";
                foreach (var c in s)
                {
                    hash ^= c;
                    hash *= 16777619u;
                }
                return (int)hash;
            }
        }
    }
}
