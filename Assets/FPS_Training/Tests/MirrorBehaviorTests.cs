using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// M1 镜像 / 反镜像跟枪靶门禁（2026-10-17）：
    /// 只覆盖位移映射的**纯函数与档案契约**——靶位移 = 玩家水平速度 × 速度倍率 × 符号(+1/-1) × dt。
    ///
    /// 为什么只测纯逻辑：既有 10 种靶行为的位移都与玩家无关（玩家站住靶照样跑），
    /// 本行为把"玩家真的挪了多少"当成唯一输入，映射口径必须可断言；
    /// 运行时取数（FPSController 实测位移）与活动半径约束留给实机走查（与 bloom 等手感项同口径）。
    /// </summary>
    [TestFixture]
    public class MirrorBehaviorTests
    {
        [Test]
        public void Mirror_FollowsPlayerVelocity()
        {
            var d = MirrorBehavior.Delta(new Vector3(1f, 0f, 2f), 1f, MirrorBehavior.SignOf(TargetBehavior.Mirror), 0.5f);
            Assert.AreEqual(0.5f, d.x, 0.0001f, "镜像：玩家往 +X 走，靶应同向跟随");
            Assert.AreEqual(1f, d.z, 0.0001f);
            Assert.AreEqual(0f, d.y, 0.0001f, "位移不应含竖直分量——玩家跳跃不该让靶起飞");
        }

        [Test]
        public void AntiMirror_ReversesPlayerVelocity()
        {
            var d = MirrorBehavior.Delta(new Vector3(1f, 0f, 2f), 1f, MirrorBehavior.SignOf(TargetBehavior.AntiMirror), 0.5f);
            Assert.AreEqual(-0.5f, d.x, 0.0001f, "反镜像：玩家往 +X 走，靶应往 -X");
            Assert.AreEqual(-1f, d.z, 0.0001f);
        }

        [Test]
        public void PlayerStopped_TargetDoesNotMove()
        {
            var d = MirrorBehavior.Delta(Vector3.zero, 1f, MirrorBehavior.SignOf(TargetBehavior.Mirror), 0.5f);
            Assert.AreEqual(0f, d.magnitude, 0.0001f, "玩家站住/松键时靶应静止（与既有行为的根本区别）");
        }

        [Test]
        public void Delta_ScalesWithSpeedScaleAndDt()
        {
            var v = new Vector3(2f, 0f, 0f);
            Assert.AreEqual(2f, MirrorBehavior.Delta(v, 1f, +1, 1f).x, 0.0001f);
            Assert.AreEqual(4f, MirrorBehavior.Delta(v, 2f, +1, 1f).x, 0.0001f, "速度倍率应线性放大");
            Assert.AreEqual(1f, MirrorBehavior.Delta(v, 1f, +1, 0.5f).x, 0.0001f, "半帧位移应为整帧的一半");
        }

        [Test]
        public void SignOf_MapsBehaviors()
        {
            Assert.AreEqual(1, MirrorBehavior.SignOf(TargetBehavior.Mirror));
            Assert.AreEqual(-1, MirrorBehavior.SignOf(TargetBehavior.AntiMirror));
            Assert.AreEqual(0, MirrorBehavior.SignOf(TargetBehavior.Linear), "非镜像行为不参与映射");
            Assert.AreEqual(0, MirrorBehavior.SignOf(TargetBehavior.Static));
        }

        [Test]
        public void MirrorProfiles_UseMirrorBehaviorsWithFollowableSpeed()
        {
            Assert.AreEqual(TargetBehavior.Mirror, TargetProfile.MirrorTarget.Behavior);
            Assert.AreEqual(TargetBehavior.AntiMirror, TargetProfile.AntiMirrorTarget.Behavior);
            Assert.IsTrue(TargetProfile.MirrorTarget.SpeedScale > 0f, "镜像靶需能跟上玩家速度（倍率 <=0 则永远不动）");
            Assert.IsTrue(TargetProfile.AntiMirrorTarget.SpeedScale > 0f);
        }
    }
}
