using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 烟雾遮蔽的纯数学部分（2026-10-20 战术对抗，设计文档 §3.5）。
    /// 抽出为静态函数是为了 headless 单测：线段-球相交不需要物理引擎，也不需要场景。
    /// 运行期由 ThrowableSystem.BlocksSight 遍历活跃烟团调用本函数。
    /// </summary>
    public static class SmokeMath
    {
        /// <summary>
        /// 线段 a→b 是否与球（center, radius）相交（含端点在球内的情况）。
        /// 做法：求 b-a 上离 center 最近的参数 t（钳到 [0,1]），再比距离。
        /// </summary>
        public static bool SegmentIntersectsSphere(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            if (radius <= 0f) return false;
            var ab = b - a;
            var lenSq = ab.sqrMagnitude;
            Vector3 closest;
            if (lenSq < 1e-8f)
            {
                closest = a;   // 退化线段：退化为点-球判定
            }
            else
            {
                var t = Mathf.Clamp01(Vector3.Dot(center - a, ab) / lenSq);
                closest = a + ab * t;
            }
            var d = closest - center;
            return d.sqrMagnitude <= radius * radius;
        }

        /// <summary>
        /// 反向判定：视线 a→b 是否畅通（不被烟挡）。有烟返回 false（= 看不见）。
        /// 与 EnemyPerception 的可读性一致：BlocksSight=true ⇒ 不可见。
        /// </summary>
        public static bool BlocksSight(Vector3 a, Vector3 b, Vector3 center, float radius)
            => SegmentIntersectsSphere(a, b, center, radius);
    }
}
