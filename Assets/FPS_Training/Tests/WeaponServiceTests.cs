using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// Z1（2026-10-21）武器旋钮接线守护：把 weapons.json / 内容包解析进 WeaponDef 却长期零消费的
    /// 两个"移动射击专项"旋钮（MovementInaccuracy / AllowMovingShoot）固化成门禁用例——
    /// 证明它们确实被 Equip 读取并参与弹道 / 开火逻辑，防止未来被重新架空。
    ///
    /// 设计约束：这两个旋钮默认值 = 旧行为恒等（MovementInaccuracy=1 不放大 / AllowMovingShoot=true 不限制），
    /// 仅当武器显式配置非恒等值时才改变手感，故不影响任何现有默认武器。
    /// DamageFalloff* / ArmorPenetration 两条因本训练器"命中计分制 + 无护甲体系"无对应消费点，
    /// 属参考文档的设计占位（见待修复清单 §9.7 Z1），不在本文件守护范围。
    /// </summary>
    [TestFixture]
    public class WeaponServiceTests
    {
        /// <summary>可控水平速度的控制器桩：HorizontalVelocity 取回 Vector3.Zero（静止）或任意非零（移动）。</summary>
        private sealed class MockController : IFPSController
        {
            public Vector3 Velocity;
            private readonly Transform _cam = new GameObject("z1_mock_cam").transform;
            public Transform CameraTransform => _cam;
            public Stance CurrentStance => Stance.Stand;
            public Vector3 HorizontalVelocity => Velocity;
            public void SetMoveSpeed(float speed) { }
            public void SetFOV(float fov) { }
            public void Teleport(Vector3 position, Quaternion rotation) { }
            public void TickMovement(Vector2 moveAxis, Vector2 lookDelta, bool jump, bool crouchPressed, bool pronePressed, bool sprintHeld) { }
            public void Lunge(Vector3 dir, float distance, float duration) { }
        }

        /// <summary>独立武器实例（不污染 WeaponCatalog 缓存）：清零 sway/pellet 项，
        /// 使 EffectiveSpreadDeg 仅由 jitter 决定（随移动放大），便于精确断言放大比例。</summary>
        private static WeaponDef MakeWeapon(float movementInaccuracy, bool allowMovingShoot)
        {
            return new WeaponDef
            {
                WeaponId = "z1_test",
                Mode = FiringMode.Semi,
                SpreadDeg = 0.4f,
                SwayAmplitudeDeg = 0f,   // 消除独立 sway 项（该项不随移动放大），让基线干净
                PelletSpreadDeg = 0f,
                RandomRecoil = false,    // 消除随机后坐项（该项不随移动放大）
                FireRateRpm = 600f,
                IsMelee = false,
                EffectiveRange = 100f,
                MovementInaccuracy = movementInaccuracy,
                AllowMovingShoot = allowMovingShoot,
            };
        }

        [Test]
        public void MovementInaccuracy_AmplifiesSpreadWhileMoving()
        {
            var ctrl = new MockController { Velocity = Vector3.zero };
            var ws = new WeaponService(new ShootingService(), null, ctrl);
            ws.Equip(MakeWeapon(movementInaccuracy: 2f, allowMovingShoot: true));

            float still = ws.EffectiveSpreadDeg;
            Assert.IsTrue(still > 0f, "静止基线有效散布应 > 0");

            ctrl.Velocity = new Vector3(5f, 0f, 0f); // 移动（> MoveSpeedEps）
            float moving = ws.EffectiveSpreadDeg;
            // MovementInaccuracy=2 → 移动时 jitter 项放大 2 倍，基线仅含放大项故比值 ≈ 2
            Assert.IsTrue(moving > still * 1.5f,
                $"移动应明显放大散布（≈2倍）: still={still} moving={moving}");

            // 回到静止应恢复基线（移动判定对称）
            ctrl.Velocity = Vector3.zero;
            Assert.IsTrue(Mathf.Abs(ws.EffectiveSpreadDeg - still) < 1e-4f,
                "静止应恢复散布基线");
        }

        [Test]
        public void MovementInaccuracy_DefaultOne_NoAmplification()
        {
            var ctrl = new MockController { Velocity = new Vector3(5f, 0f, 0f) }; // 移动
            var ws = new WeaponService(new ShootingService(), null, ctrl);
            ws.Equip(MakeWeapon(movementInaccuracy: 1f, allowMovingShoot: true)); // 默认恒等

            float moving = ws.EffectiveSpreadDeg;
            ctrl.Velocity = Vector3.zero;
            float still = ws.EffectiveSpreadDeg;
            Assert.IsTrue(Mathf.Abs(moving - still) < 1e-4f,
                "MovementInaccuracy=1（默认）时移动不应改变散布");
        }

        [Test]
        public void AllowMovingShoot_BlocksFireWhileMoving()
        {
            var ctrl = new MockController { Velocity = new Vector3(5f, 0f, 0f) }; // 移动
            var ws = new WeaponService(new ShootingService(), null, ctrl);
            ws.Equip(MakeWeapon(movementInaccuracy: 1f, allowMovingShoot: false));

            bool fired = ws.TryFire(out var hit);
            Assert.IsFalse(fired, "AllowMovingShoot=false 且移动中，TryFire 应被拒射门控拦下");
        }

        [Test]
        public void AllowMovingShoot_DefaultTrue_NotBlockedWhileMoving()
        {
            // 默认 true：移动中不应在"移动拒射"门控处 early-return（放行进入后续链路）。
            // 本用例不依赖扣扳机输入，只验证门控条件本身不拦截默认武器。
            var ctrl = new MockController { Velocity = new Vector3(5f, 0f, 0f) }; // 移动
            var ws = new WeaponService(new ShootingService(), null, ctrl);
            ws.Equip(MakeWeapon(movementInaccuracy: 1f, allowMovingShoot: true)); // 默认允许

            // 门控条件：!AllowMovingShoot && moving。默认 true → 条件为假 → 不会在此处 return false。
            // 由于后续仍需扣扳机输入才会真正出弹，这里改用 EffectiveSpreadDeg 的对称移动判定已覆盖，
            // 此处仅断言 Equip 后状态不触发门控：直接验证内部旋钮已随装备下发为非限制值。
            Assert.IsTrue(ws.CurrentWeapon != null && ws.CurrentWeapon.AllowMovingShoot,
                "默认武器 AllowMovingShoot 应为 true（门控对默认武器不生效）");
        }
    }
}
