using FPS_Training.Core.Combat;
using FPS_Training.Data.Models;
using FPS_Training.Tests;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 准星"有效散布"与实际弹道的口径一致性（T5④，2026-10-16）。
    /// 实际弹道（ComputeDirection）的随机扩散/呼吸 sway 均乘 magK=1/mag²，
    /// 准星张开（EffectiveSpreadDeg）必须同口径，否则开镜后"准星张很大却很准"。
    /// </summary>
    [TestFixture]
    public class WeaponSpreadTests
    {
        /// <summary>隔离 jitter 项的武器：无 sway / 无霰弹锥 / 非随机后坐。</summary>
        private static WeaponDef MakeJitterOnlyDef()
            => new WeaponDef
            {
                WeaponId = "test_jitter",
                SpreadDeg = 2f,
                SwayAmplitudeDeg = 0f,
                PelletSpreadDeg = 0f,
                RandomRecoil = false,
            };

        /// <summary>隔离 sway 项的武器：无基础扩散。</summary>
        private static WeaponDef MakeSwayOnlyDef()
            => new WeaponDef
            {
                WeaponId = "test_sway",
                SpreadDeg = 0f,
                SwayAmplitudeDeg = 1.5f,
                PelletSpreadDeg = 0f,
                RandomRecoil = false,
            };

        /// <summary>隔离随机后坐项的武器（机枪类：故意不乘 magK，与弹道一致）。</summary>
        private static WeaponDef MakeRandomRecoilOnlyDef()
            => new WeaponDef
            {
                WeaponId = "test_random_recoil",
                SpreadDeg = 0f,
                SwayAmplitudeDeg = 0f,
                PelletSpreadDeg = 0f,
                RandomRecoil = true,
                RecoilPitchDeg = 1.5f,
                RecoilYawDeg = 1.0f,
            };

        private static WeaponService MakeSvc(WeaponDef def)
        {
            var svc = new WeaponService(null, null);
            svc.Equip(def);
            return svc;
        }

        [Test]
        public void JitterComponent_ScalesWithMagK()
        {
            var svc = MakeSvc(MakeJitterOnlyDef());
            float hipfire = svc.EffectiveSpreadDeg;
            svc.SetMagnification(4f);
            float scoped = svc.EffectiveSpreadDeg;
            Assert.Greater(hipfire, 0f);
            // 4x 倍镜 → magK=1/16
            Assert.AreEqual(hipfire / 16f, scoped, 0.0001f);
        }

        [Test]
        public void SwayComponent_ScalesWithMagK()
        {
            var svc = MakeSvc(MakeSwayOnlyDef());
            float hipfire = svc.EffectiveSpreadDeg;
            svc.SetMagnification(2f);
            float scoped = svc.EffectiveSpreadDeg;
            Assert.Greater(hipfire, 0f);
            // 2x 倍镜 → magK=1/4
            Assert.AreEqual(hipfire / 4f, scoped, 0.0001f);
        }

        [Test]
        public void RandomRecoilComponent_NotScaledByMagK()
        {
            // 随机后坐（机枪泼水）故意不乘 magK：开镜后四周散布保持完整幅度（与实际弹道一致）
            var svc = MakeSvc(MakeRandomRecoilOnlyDef());
            float hipfire = svc.EffectiveSpreadDeg;
            svc.SetMagnification(4f);
            float scoped = svc.EffectiveSpreadDeg;
            Assert.Greater(hipfire, 0f);
            Assert.AreEqual(hipfire, scoped, 0.0001f);
        }
    }
}
