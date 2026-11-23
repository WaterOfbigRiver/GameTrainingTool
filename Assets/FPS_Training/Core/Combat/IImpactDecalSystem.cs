using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 子弹命中点视觉反馈（墙壁/障碍物/地面打点，5 秒自动消失）。
    /// 由 ServiceRegistration 注入 <see cref="ImpactDecalSystem"/> MonoBehaviour 实现，
    /// WeaponService.OnShotImpact 事件订阅方调用。
    /// </summary>
    public interface IImpactDecalSystem
    {
        /// <summary>在指定落点贴一个斑点（5 秒寿命 + 末段 1 秒淡出）。内部过滤：距离 > 200m（落空）或法线为零。</summary>
        void Show(Vector3 hitPoint, Vector3 hitNormal, float hitDistance);

        /// <summary>
        /// 在指定落点沿挥砍方向画一条划痕线（0.5s 寿命 + 0.2s 淡出）。用于匕首挥砍视觉：
        /// 命中墙壁/障碍物/地面/靶体都画。内部过滤：法线为零或挥砍方向为零。
        /// 划痕长度 = <paramref name="length"/>（默认 0.5m），宽度 <paramref name="width"/>（默认 0.04m），
        /// 形状：等腰三角形（底边 = width、顶点 = length 远端），法线朝表面外。
        /// 动画：前 0.3s 三角形从底边一端"画过去"长到完整（localScale.z 0→length），
        /// 之后 0.2s 淡出——视觉上"笔从起点画到终点"而非"贴一张纸片"。
        /// 2026-10-12 加 <paramref name="width"/> 参数让三套动作尺寸可调：
        ///   - 段 1 划：width=0.04m（细长）
        ///   - 段 2 砍：width=0.10m（短粗）
        /// </summary>
        void ShowSlash(Vector3 hitPoint, Vector3 hitNormal, Vector3 slashDir, float length = 0.5f, float width = 0.04f);

        /// <summary>
        /// 在指定落点贴一个扁黑点（5 秒寿命 + 末段 1 秒淡出）。用于匕首"刺"动作视觉（段 3 重击）：
        /// 视觉上是一个小直径、纯黑的小球，与弹孔（直径 0.12m、炭黑色 0.08）形成"更小更黑"的对比。
        /// 内部过滤：法线为零。
        /// </summary>
        void ShowStab(Vector3 hitPoint, Vector3 hitNormal);

        /// <summary>
        /// 挥空反馈（2026-10-12 用户选 C 方案）：在视线末端画一道淡色细线（"空中刀痕"），
        /// 0.2s 内全程线性淡出。挥空（准星近战范围内无物体）时也让玩家每刀都有视觉反馈。
        /// 空中无表面：以 <paramref name="viewDir"/>（视线方向）为伪法线，刀痕平面正对玩家。
        /// 内部过滤：挥砍方向为零或与视线平行（无切向分量）。
        /// </summary>
        /// <param name="point">刀痕中心（通常 = 相机位置 + 视线 × 近战范围）。</param>
        /// <param name="viewDir">视线方向（伪法线）。</param>
        /// <param name="slashDir">含 up 分量的挥砍方向（决定刀痕斜向）。</param>
        void ShowAirSlash(Vector3 point, Vector3 viewDir, Vector3 slashDir);
    }
}
