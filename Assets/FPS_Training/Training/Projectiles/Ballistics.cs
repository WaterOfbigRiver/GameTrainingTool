using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 投掷物弹道（2026-10-20 战术对抗）。纯静态函数，零 MonoBehaviour、零物理引擎，headless 可单测。
    ///
    /// 为什么自己算而不用 Rigidbody：
    /// ① 项目的 GamePause 是"自定义世界冻结"（不改 timeScale），Rigidbody 会在暂停菜单后面照样飞、照样炸；
    /// ② 自定义积分是纯逻辑，可在自研 TestFramework 里精确断言落点；
    /// ③ 不需要新 Layer / 物理层碰撞矩阵 / PhysicMaterial，编辑器 ProjectSettings 零改动。
    ///
    /// 重力放大 1.6 倍（15.7 而非 9.81）：真实重力的抛物线在游戏尺度下过于"飘"
    /// （手雷在空中滞留太久、落点难预判）。放大后节奏更接近主流 FPS。
    /// 倍数不能贪：射程 = v²/g，倍率越大射程越短——取 1.6 是"arc 够利落"与
    /// "22m/s 出手还能扔到 30m"之间的平衡点（2 倍时 18m/s 只剩 16m 射程，不够用）。
    /// </summary>
    public static class Ballistics
    {
        /// <summary>游戏重力加速度（m/s²），= 9.81 × 1.6。</summary>
        public const float Gravity = 15.7f;

        /// <summary>
        /// 求低弧发射速度向量：给定起点/终点/速率，返回能命中终点的初速（水平朝向 + 上仰分量）。
        /// 无解（速率不够、距离太远）返回 false —— 敌人据此放弃投掷，
        /// 避免"扔到天上炸自己脚"的滑稽场面（设计文档 §5.6 护栏）。
        /// </summary>
        public static bool SolveLowArc(Vector3 from, Vector3 to, float speed, out Vector3 velocity)
            => SolveLowArc(from, to, speed, Gravity, out velocity);

        /// <inheritdoc cref="SolveLowArc(Vector3,Vector3,float,out Vector3)"/>
        public static bool SolveLowArc(Vector3 from, Vector3 to, float speed, float gravity, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            var delta = to - from;
            var x = new Vector2(delta.x, delta.z).magnitude;
            if (x < 0.001f)
            {
                // 正上/正下抛：无水平位移，只有竖直上抛
                if (speed <= 0f) return false;
                velocity = Vector3.up * speed;
                return true;
            }
            var angle = LowArcTan(x, delta.y, speed, gravity);
            if (float.IsNaN(angle)) return false;      // 判别式 < 0：够不着
            var flat = new Vector3(delta.x, 0f, delta.z).normalized;
            velocity = (flat + Vector3.up * angle).normalized * speed;
            return true;
        }

        /// <summary>
        /// 低弧解的正切值（tanθ = (v² − √(v⁴ − g(g·x² + 2y·v²))) / (g·x)）。
        /// 够不着时返回 NaN —— 判别式为负。
        /// </summary>
        public static float LowArcTan(float horizontalDist, float heightDiff, float speed, float gravity)
        {
            if (horizontalDist < 0.001f || speed <= 0f || gravity <= 0f) return float.NaN;
            var v2 = speed * speed;
            var disc = v2 * v2 - gravity * (gravity * horizontalDist * horizontalDist + 2f * heightDiff * v2);
            if (disc < 0f) return float.NaN;
            return (v2 - Mathf.Sqrt(disc)) / (gravity * horizontalDist);
        }

        /// <summary>
        /// 低弧弹道的水平飞行时间（秒）：t = x / (v·cosθ) = x / 水平分速。够不着时返回 -1。
        /// </summary>
        public static float FlightTime(Vector3 from, Vector3 to, float speed)
            => FlightTime(from, to, speed, Gravity);

        /// <inheritdoc cref="FlightTime(Vector3,Vector3,float)"/>
        public static float FlightTime(Vector3 from, Vector3 to, float speed, float gravity)
        {
            var delta = to - from;
            var x = new Vector2(delta.x, delta.z).magnitude;
            if (x < 0.001f) return 0f;
            var tan = LowArcTan(x, delta.y, speed, gravity);
            if (float.IsNaN(tan)) return -1f;
            // 水平分速 = v / √(1+tan²)
            var horiz = speed / Mathf.Sqrt(1f + tan * tan);
            return horiz <= 0f ? -1f : x / horiz;
        }

        /// <summary>闭式解位置（无阻力）：p = p0 + v·t + ½g·t²（g 只作用于 y，方向向下）。</summary>
        public static Vector3 PositionAt(Vector3 from, Vector3 velocity, float t)
            => PositionAt(from, velocity, t, Gravity);

        /// <inheritdoc cref="PositionAt(Vector3,Vector3,float)"/>
        public static Vector3 PositionAt(Vector3 from, Vector3 velocity, float t, float gravity)
            => from + velocity * t + new Vector3(0f, -0.5f * gravity * t * t, 0f);

        /// <summary>
        /// 落点预判（狡诈点，设计文档 §3.3）：朝移动中的玩家扔雷要打提前量。
        /// 迭代 2 次求飞行时间——第一次用直线距离/速度估飞行时间，
        /// 第二次用该时间外推玩家位置再解算，收敛快且足够准。
        /// </summary>
        public static bool PredictIntercept(Vector3 from, Vector3 targetPos, Vector3 targetVel,
            float speed, out Vector3 aimPoint)
            => PredictIntercept(from, targetPos, targetVel, speed, Gravity, out aimPoint);

        /// <inheritdoc cref="PredictIntercept(Vector3,Vector3,Vector3,float,out Vector3)"/>
        public static bool PredictIntercept(Vector3 from, Vector3 targetPos, Vector3 targetVel,
            float speed, float gravity, out Vector3 aimPoint)
        {
            aimPoint = targetPos;
            // 第 0 次：直线距离的粗估飞行时间
            var t = Vector3.Distance(from, targetPos) / Mathf.Max(0.01f, speed);
            for (var i = 0; i < 2; i++)
            {
                aimPoint = targetPos + targetVel * t;
                var ft = FlightTime(from, aimPoint, speed, gravity);
                if (ft < 0f) return false;      // 这个距离根本够不着
                t = ft;
            }
            return true;
        }

        /// <summary>手雷最大水平射程（平抛高度差 0 时，45° 最优角）：R = v²/g。</summary>
        public static float MaxRange(float speed) => MaxRange(speed, Gravity);

        /// <inheritdoc cref="MaxRange(float)"/>
        public static float MaxRange(float speed, float gravity) => speed * speed / gravity;
    }
}
