using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 镜像 / 反镜像跟枪靶的位移映射（M1，2026-10-17）。
    ///
    /// 与既有 10 种行为的根本区别：位移的**唯一输入是玩家的移动**，没有自走方向、没有随机换向。
    /// 公式：靶位移 = 玩家水平速度 × 跟随倍率(SpeedScale) × 符号(±1) × dt
    ///  · 符号 +1（<see cref="TargetBehavior.Mirror"/>）：玩家往左它也往左，练"边动边跟"的身法协调；
    ///  · 符号 -1（<see cref="TargetBehavior.AntiMirror"/>）：玩家往左它往右，位移被玩家的移动持续放大，
    ///    逼玩家学会"身体动、手反向补"，否则准星会被自己的移动一路带偏。
    ///
    /// 纯函数、无 Unity 运行时依赖，故门禁可直接断言映射口径（见 Tests/MirrorBehaviorTests）。
    /// 放在独立文件是为了不让 Target.cs（既有 886 行）再被撑大——与 AggressiveFireModel 同风格：
    /// 行为模型自己管口径与默认档，Target 只负责取数与位移。
    /// </summary>
    public static class MirrorBehavior
    {
        /// <summary>
        /// 本帧靶位移。
        /// </summary>
        /// <param name="playerVelocity">玩家水平速度（米/秒，可含 y，内部一律丢弃）</param>
        /// <param name="speedScale">跟随倍率（TargetProfile.SpeedScale）：1 = 与玩家等速</param>
        /// <param name="sign">+1 镜像 / -1 反镜像 / 0 不参与（见 <see cref="SignOf"/>）</param>
        /// <param name="dt">本帧时长（秒）</param>
        public static Vector3 Delta(Vector3 playerVelocity, float speedScale, int sign, float dt)
        {
            if (sign == 0 || dt <= 0f) return Vector3.zero;
            var v = playerVelocity;
            v.y = 0f;   // 竖直分量一律丢弃：玩家跳跃/落地不该让靶跟着起飞
            return v * (speedScale * sign * dt);
        }

        /// <summary>行为 → 映射符号：Mirror=+1、AntiMirror=-1、其余 0（不参与映射）。</summary>
        public static int SignOf(TargetBehavior behavior)
        {
            switch (behavior)
            {
                case TargetBehavior.Mirror: return 1;
                case TargetBehavior.AntiMirror: return -1;
                default: return 0;
            }
        }
    }
}
