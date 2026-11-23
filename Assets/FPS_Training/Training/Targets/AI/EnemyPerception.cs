using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 敌人感知的纯逻辑部分（2026-10-20 战术对抗，设计文档 §5.2）。
    /// 与 Target.FireAtPlayer 的掩体判定同口径（Environment 层 Linecast），
    /// 保证"敌人看不见玩家 ⇔ 玩家也打不到敌人"的对称性。
    /// 静态函数、无 MonoBehaviour → headless 可单测。
    /// </summary>
    public static class EnemyPerception
    {
        private static int _envMask = -1;

        /// <summary>视野锥半角余弦（给定视野总角度）。</summary>
        public static float HalfAngleCos(float viewAngleDeg)
            => Mathf.Cos(viewAngleDeg * 0.5f * Mathf.Deg2Rad);

        /// <summary>目标是否落在以 forward 为轴的视野锥内（水平面，忽略俯仰）。</summary>
        public static bool InCone(Vector3 myPos, Vector3 forward, Vector3 targetPos, float cosHalfAngle)
        {
            var to = targetPos - myPos;
            to.y = 0f;
            var toMag = to.magnitude;
            if (toMag < 0.01f) return true;
            var fwd = forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) return true;
            return Vector3.Dot(to / toMag, fwd.normalized) >= cosHalfAngle;
        }

        /// <summary>两点之间是否有掩体（Environment 层）。对称口径：A 看得见 B ⇔ B 看得见 A。</summary>
        public static bool IsBlocked(Vector3 a, Vector3 b)
        {
            if (EnvMask() == 0) return false;
            return Physics.Linecast(a, b, EnvMask(), QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// 完整可见性：距离 + 视野锥 + 掩体。
        /// 烟雾遮挡不在这里合入（它是多个烟团的遍历，由调用方在拿到本结果后再叠一层）。
        /// </summary>
        public static bool CanSee(Vector3 eye, Vector3 fwd, Vector3 targetPos, in EnemyAiProfile p)
        {
            if (p.ViewDist <= 0f) return false;
            var d = Vector3.Distance(eye, targetPos);
            if (d > p.ViewDist) return false;
            if (!InCone(eye, fwd, targetPos, HalfAngleCos(p.ViewAngleDeg))) return false;
            return !IsBlocked(eye, targetPos);
        }

        private static int EnvMask()
        {
            if (_envMask == -1) _envMask = LayerMask.GetMask("Environment");
            return _envMask;
        }
    }
}
