using FPS_Training.Training.Targets;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 假人动作与速度口径门禁（2026-10-19）：玩家反馈"有的假人移动太快 / 跳跃假人钻地还一直跳 / 趴着的一直躺着"。
    /// 三项修复的口径集中在 TargetActionModel（纯函数），此处直接断言契约：
    /// 1) 速度封顶：任何 档案倍率 × 场景速度 组合都不得超过上限（玩家冲刺 7，上限 6.5）；
    /// 2) 跑跳节奏常量：滞空是"小比例动作"（站定+助跑时长远大于滞空）；
    /// 3) 混合动作权重：站+走 ≥ 0.7（大部分时间），趴+跳 ≤ 0.3（小比例动作），抽签边界与权重一一对应。
    /// 运行时位移/落地钳制（永不钻地）依赖 Unity 物理，留给实机走查——与 MirrorBehaviorTests 同口径。
    /// </summary>
    [TestFixture]
    public class TargetActionModelTests
    {
        // ---- 1) 速度封顶 ----
        [Test]
        public void ClampSpeed_NeverExceedsCap_EvenForHighIntensityFastTargets()
        {
            // 高强度综合局曾出现的最坏组合：场景速度 7 × FastMoving 倍率 2.4 = 16.8 m/s（玩家冲刺仅 7）
            Assert.AreEqual(TargetActionModel.MaxEffectiveSpeed,
                TargetActionModel.ClampSpeed(7f, 2.4f), 0.0001f, "超速组合必须被封顶");
        }

        [Test]
        public void ClampSpeed_PassesThroughSlowSpeeds()
        {
            Assert.AreEqual(3f, TargetActionModel.ClampSpeed(3f, 1f), 0.0001f, "低于上限的速度不受影响");
            Assert.AreEqual(4f, TargetActionModel.ClampSpeed(4f, 1f), 0.0001f, "track 直线跟枪 4 m/s 不受影响");
            Assert.AreEqual(5f, TargetActionModel.ClampSpeed(5f, 1f), 0.0001f, "综合标准局 5 m/s 基础速不受影响");
        }

        [Test]
        public void MaxEffectiveSpeed_IsBelowPlayerSprint()
        {
            // 玩家步行 5 / 冲刺 5×1.4=7（FPSController）：上限必须 ≤ 冲刺
            Assert.IsTrue(TargetActionModel.MaxEffectiveSpeed <= 7f, "假人不应比冲刺玩家更快");
            Assert.Greater(TargetActionModel.MaxEffectiveSpeed, 0f);
        }

        // ---- 2) 跑跳节奏：跳跃是小比例动作 ----
        [Test]
        public void JumpCycle_AirTimeIsMinorityOfCycle()
        {
            // 滞空时长由抛物线决定：t = 2×v/g（v=JumpVelY, g=9.8）
            float air = 2f * TargetActionModel.JumpVelY / 9.8f;
            float cycleMin = TargetActionModel.RestMin + TargetActionModel.RunMin + air;
            // 旧口径滞空占比≈45%（"一直跳"）；新契约：最坏情况（最短站定+最短助跑）滞空也不超过 1/3
            Assert.IsTrue(air / cycleMin <= 1f / 3f, "跳跃靶滞空占整个循环的比例必须 ≤ 1/3（不再一直跳）");
        }

        [Test]
        public void JumpCycle_RangesAreSane()
        {
            Assert.IsTrue(TargetActionModel.RestMax > TargetActionModel.RestMin, "站定区间须正区间");
            Assert.IsTrue(TargetActionModel.RunMax > TargetActionModel.RunMin, "助跑区间须正区间");
            Assert.Greater(TargetActionModel.JumpAirHorizFactor, 0f, "滞空须保留水平惯性（跑着跳跃）");
            Assert.IsTrue(TargetActionModel.JumpAirHorizFactor <= 1f, "滞空水平速度不得快于助跑");
        }

        // ---- 3) 混合动作权重：移动/静止为主，趴/跳小比例 ----
        [Test]
        public void MixedWeights_MoveAndStandAreMajority()
        {
            float active = TargetActionModel.WeightStand + TargetActionModel.WeightMove;
            float passive = TargetActionModel.WeightLie + TargetActionModel.WeightHop;
            Assert.GreaterOrEqual(active, 0.7f, "站+走必须占大部分时间（玩家口径：移动与静止是大部分时间）");
            Assert.IsTrue(passive <= 0.3f, "趴+跳必须是小比例动作");
            Assert.AreEqual(1f, active + passive, 0.0001f, "权重须归一");
        }

        [Test]
        public void MixedPick_BoundariesMatchWeights()
        {
            Assert.AreEqual(TargetActionModel.MixedAction.Stand, TargetActionModel.Pick(0f));
            Assert.AreEqual(TargetActionModel.MixedAction.Move, TargetActionModel.Pick(TargetActionModel.WeightStand));
            Assert.AreEqual(TargetActionModel.MixedAction.Lie,
                TargetActionModel.Pick(TargetActionModel.WeightStand + TargetActionModel.WeightMove));
            Assert.AreEqual(TargetActionModel.MixedAction.Hop,
                TargetActionModel.Pick(TargetActionModel.WeightStand + TargetActionModel.WeightMove + TargetActionModel.WeightLie));
            Assert.AreEqual(TargetActionModel.MixedAction.Hop, TargetActionModel.Pick(0.999f), "越界兜底落到最后一档");
        }

        [Test]
        public void MixedDurations_LieIsShortBursts_NotPermanent()
        {
            // 单段趴卧最长 3.5s：即使连续抽中趴姿，每次起身间隔也只有秒级——"偶尔躺着"
            Assert.IsTrue(TargetActionModel.LieMax <= 4f, "趴卧单段时长必须有上限");
            Assert.Greater(TargetActionModel.LieMax, TargetActionModel.LieMin);
            Assert.Greater(TargetActionModel.StandMax, TargetActionModel.StandMin);
            Assert.Greater(TargetActionModel.MoveMax, TargetActionModel.MoveMin);
        }
    }
}
