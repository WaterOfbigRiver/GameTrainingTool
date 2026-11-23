using FPS_Training.Core.Character;
using FPS_Training.Training.Targets;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 攻击型靶平衡性固化（计划 6.4-1）：数值档位 + 命中率模型 + 期望 DPS 预算。
    /// 目的：把"开阔地约 9~12 秒致死、300s 生存不可能"这条缺陷用断言钉死，
    /// 后续任何人改伤害/间隔/命中率而再次越过预算，单测立刻失败。
    /// </summary>
    [TestFixture]
    public class AggressiveFireTests
    {
        // 综合战术默认时长 300s。基准口径：玩家在开阔地（20m、站姿、静止）完全不还手挨打，
        // 综合战术配置的攻击靶配额下（AggressiveRatio=0.2 × MaxActive=5 → 同屏 1 个）应能撑 ≥45s，
        // 即"站桩必死，但死得有过程（有反应/找掩体的时间）"。
        private const float MinSurviveSecondsAtQuota = 45f;
        // 最坏情况（同屏 2 个攻击靶、站姿静止）也不该出现"开局十秒内暴毙"
        private const float MinSurviveSecondsWorstCase = 25f;
        // 修复前的口径：必中、均伤 10、均间隔 2.0s → 单靶 5 DPS
        private const float LegacyDamageAvg = (7f + 13f) * 0.5f;
        private const float LegacyIntervalAvg = (1.4f + 2.6f) * 0.5f;
        private const float LegacyChance = 1f;
        private const float PlayerMaxHp = 100f;

        [Test]
        public void Profile_Aggressor_UsesTunedNumbers()
        {
            var p = TargetProfile.Aggressor;
            Assert.IsTrue(p.Aggressive, "Aggressor 必须是攻击型");
            Assert.AreEqual(4f, p.DamageMin, 1e-4f, "单发伤害下限应为 4（旧值 7）");
            Assert.AreEqual(8f, p.DamageMax, 1e-4f, "单发伤害上限应为 8（旧值 13）");
            Assert.AreEqual(2.0f, p.FireIntervalMin, 1e-4f, "开火间隔下限应为 2.0s（旧值 1.4）");
            Assert.AreEqual(3.5f, p.FireIntervalMax, 1e-4f, "开火间隔上限应为 3.5s（旧值 2.6）");
            Assert.IsTrue(p.FirstShotDelayMin >= 2.5f, "首发宽限应 ≥2.5s（旧值 0.6，刚出生就挨枪）");
        }

        [Test]
        public void Profile_AggressiveCrouch_NotHarderThanStanding()
        {
            var stand = TargetProfile.Aggressor;
            var crouch = TargetProfile.AggressiveCrouch;
            Assert.IsTrue(crouch.DamageMax <= stand.DamageMax,
                "蹲姿攻击靶命中体积更小，单发伤害上限不应高于站姿");
            Assert.IsTrue(crouch.FirstShotDelayMin >= stand.FirstShotDelayMin,
                "蹲姿攻击靶更难发现，首发宽限不应短于站姿");
        }

        [Test]
        public void Chance_DecreasesWithDistance()
        {
            float near = AggressiveFireModel.Chance(10f, 0f, Stance.Stand);
            float far = AggressiveFireModel.Chance(45f, 0f, Stance.Stand);
            Assert.Greater(near, far, "距离越远命中率应越低");
        }

        [Test]
        public void Chance_LowerWhenPlayerMovesOrGoesProne()
        {
            float still = AggressiveFireModel.Chance(20f, 0f, Stance.Stand);
            float moving = AggressiveFireModel.Chance(20f, 6f, Stance.Stand);
            float prone = AggressiveFireModel.Chance(20f, 0f, Stance.Prone);
            float crouch = AggressiveFireModel.Chance(20f, 0f, Stance.Crouch);
            Assert.Greater(still, moving, "全速移动应降低被命中率");
            Assert.Greater(still, crouch, "蹲姿应降低被命中率");
            Assert.Greater(crouch, prone, "趴姿收益应大于蹲姿（身体平躺受弹面最小）");
        }

        [Test]
        public void Chance_AlwaysWithinBounds()
        {
            // 极端输入：贴脸静止 / 超远距离全速趴姿，都不得为 0 或 1
            float best = AggressiveFireModel.Chance(0f, 0f, Stance.Stand);
            float worst = AggressiveFireModel.Chance(500f, 50f, Stance.Prone);
            Assert.IsTrue(best <= AggressiveFireModel.MaxChance + 1e-4f && best > 0f, $"命中率上界异常: {best}");
            Assert.IsTrue(worst >= AggressiveFireModel.MinChance - 1e-4f && worst < 1f, $"命中率下界异常: {worst}");
        }

        [Test]
        public void ExpectedDps_AtComprehensiveQuota_AllowsReacting()
        {
            // 综合战术配置：MaxActive=5 × AggressiveRatio=0.2 → 同屏配额 1 个攻击靶，20m 站姿静止。
            float chance = AggressiveFireModel.Chance(20f, 0f, Stance.Stand);
            float dps = AggressiveFireModel.ExpectedDps(TargetProfile.Aggressor, chance);
            float survive = PlayerMaxHp / dps;
            Assert.Greater(survive, MinSurviveSecondsAtQuota,
                $"配额下开阔地站桩生存 {survive:F1}s 低于预算 {MinSurviveSecondsAtQuota}s（DPS={dps:F2}），攻击型靶过强");
        }

        [Test]
        public void ExpectedDps_WorstCaseTwoAggressors_NotInstantDeath()
        {
            // 最坏情况：同屏 2 个攻击靶（大 MaxActive 场次）、20m 站姿静止
            float chance = AggressiveFireModel.Chance(20f, 0f, Stance.Stand);
            float dps = AggressiveFireModel.ExpectedDps(TargetProfile.Aggressor, chance) * 2f;
            float survive = PlayerMaxHp / dps;
            Assert.Greater(survive, MinSurviveSecondsWorstCase,
                $"最坏情况生存 {survive:F1}s 低于 {MinSurviveSecondsWorstCase}s（DPS={dps:F2}），接近修复前的'十秒暴毙'");
        }

        [Test]
        public void ExpectedDps_ImprovedAtLeastThreeTimesVsLegacy()
        {
            // 修复前：开火即必中、均伤 10、均间隔 2.0s；修复后：命中率模型 + 4~8 / 2.0~3.5。
            float legacy = AggressiveFireModel.ExpectedDps(LegacyChance, LegacyDamageAvg, LegacyDamageAvg,
                LegacyIntervalAvg, LegacyIntervalAvg);
            float now = AggressiveFireModel.ExpectedDps(TargetProfile.Aggressor,
                AggressiveFireModel.Chance(20f, 0f, Stance.Stand));
            Assert.Greater(legacy, now * 3f,
                $"相对旧口径（{legacy:F2} DPS）应有 ≥3 倍改善，当前 {now:F2} DPS");
        }

        [Test]
        public void ExpectedDps_ProneIsMeaningfullySafer()
        {
            // 趴姿应带来可感知的生存收益（否则命中率模型的姿态项形同虚设）
            float standDps = AggressiveFireModel.ExpectedDps(TargetProfile.Aggressor,
                AggressiveFireModel.Chance(20f, 0f, Stance.Stand));
            float proneDps = AggressiveFireModel.ExpectedDps(TargetProfile.Aggressor,
                AggressiveFireModel.Chance(20f, 0f, Stance.Prone));
            Assert.Greater(standDps, proneDps * 1.3f, "趴姿的生存收益应 ≥30%");
        }
    }
}
