using System;
using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 人质局门禁（2026-10-20 用户反馈「劫匪发射子弹时必须变红，不能以蓝色身份发射；
    /// 劫匪可以移动，怎么都是站着不动的」）：
    /// ① 档案契约：AggressorMover（游走开火）与站桩 Aggressor 的关键差异只在 FireOnTheMove；
    /// ② 生成契约：无辜者 Speed=0 站/蹲混编，匪徒 Speed=2.5 + AggressorMover；
    /// ③ 劫持契约：前 N 个匪徒换回站桩 Aggressor（贴身位置由 UpdateShields 锁定）；
    /// ④ 行为门禁：标记隐藏期（浅蓝）的匪徒一旦开火立即强制变红并重置可见计时。
    /// 依赖全部为测试桩，batchmode 可跑。
    /// </summary>
    [TestFixture]
    public class HostageRescueModeTests
    {
        // ===== 档案契约 =====

        [Test]
        public void AggressorMover_FiresOnTheMove_AndMatchesStationaryAggressorOtherwise()
        {
            var mover = TargetProfile.AggressorMover;
            var still = TargetProfile.Aggressor;

            Assert.IsTrue(mover.FireOnTheMove, "游走档案必须允许边移动边开火（用户反馈：劫匪不能站着不动）");
            Assert.IsFalse(still.FireOnTheMove, "站桩档案不得游走（劫持贴身者靠它固定在人质旁）");
            Assert.IsFalse(TargetProfile.AggressiveCrouch.FireOnTheMove, "蹲姿攻击档案保持站桩，存量模式零回归");
            Assert.IsTrue(mover.Aggressive, "游走档案仍是攻击型（会朝玩家开火）");
            Assert.AreEqual(TargetBehavior.Aggressive, mover.Behavior, "游走档案行为类型仍是 Aggressive");
            // 除 FireOnTheMove 外与站桩 Aggressor 同参（伤害/间隔/首发宽限一致，手感不变）
            Assert.AreEqual(still.Hp, mover.Hp, "血量应与站桩 Aggressor 一致");
            Assert.AreEqual(still.DamageMin, mover.DamageMin, "伤害下限应与站桩 Aggressor 一致");
            Assert.AreEqual(still.DamageMax, mover.DamageMax, "伤害上限应与站桩 Aggressor 一致");
            Assert.AreEqual(still.FireIntervalMin, mover.FireIntervalMin, "开火间隔下限应一致");
            Assert.AreEqual(still.FirstShotDelayMin, mover.FirstShotDelayMin, "首发宽限下限应一致");
        }

        // ===== 生成契约 =====

        [Test]
        public void SpawnLayout_CiviliansStationary_TerroristsMoveAt25()
        {
            var rig = MakeRig();
            rig.Mode.Start();

            Assert.AreEqual(3, rig.Spawner.Configs.Count, "基类先配置模式默认参数，OnModeStart 再先后配置无辜者、匪徒两批");
            var civCfg = rig.Spawner.Configs[1];
            var terCfg = rig.Spawner.Configs[2];

            Assert.AreEqual(0f, civCfg.Speed, 0.001f, "无辜者原地不动（人群感）");
            Assert.AreEqual(TargetRole.Civilian, civCfg.Role, "第一批生成是无辜者阵营");
            Assert.IsTrue(civCfg.ProfilePool != null && civCfg.ProfilePool.Count > 0, "无辜者应站/蹲混编（ProfilePool 非空）");
            Assert.AreEqual(2.5f, terCfg.Speed, 0.001f, "匪徒以 2.5 m/s 游走（慢于玩家步行 5）");
            Assert.IsTrue(terCfg.Profile.FireOnTheMove, "匪徒档案应为游走开火（AggressorMover）");
            Assert.AreEqual(TargetRole.Enemy, terCfg.Role, "第二批生成是匪徒阵营");
        }

        // ===== 劫持契约 =====

        [Test]
        public void Shields_SwapBackToStationaryAggressor_MoversKeepRoaming()
        {
            var rig = MakeRig();   // 匪徒 3：劫持 1（=3/2 整除）、游走 2
            rig.Mode.Start();

            var enemies = rig.Spawner.Spawned.FindAll(t => t.Role == TargetRole.Enemy);
            Assert.AreEqual(3, enemies.Count, "匪徒数 = EndRule.GoalValue = 3");
            int shieldCount = Mathf.Max(1, 3 / 2);
            for (int i = 0; i < enemies.Count; i++)
            {
                bool wantStationary = i < shieldCount;   // 前 N 个是劫持者（真实生成器同序）
                Assert.AreEqual(wantStationary, !enemies[i].Profile.FireOnTheMove,
                    $"第 {i} 个匪徒应为{(wantStationary ? "站桩劫持者" : "游走匪徒")}");
            }
        }

        // ===== 开火即暴露 =====

        [Test]
        public void FireWhileHidden_ForcesMarkVisibleImmediately()
        {
            var rig = MakeRig();
            rig.Mode.Start();
            var enemies = rig.Spawner.Spawned.FindAll(t => t.Role == TargetRole.Enemy);

            // 初始全部可见（红）
            foreach (var e in enemies)
                Assert.AreEqual(HostageRescueColorVisible, e.LastColor, "开局匪徒标记应为可见红色");

            // 推进 5s：初始计时 = 4.5 × [0.35,1] ≤ 4.5 < 5，所有标记必然翻入隐藏期（浅蓝）
            rig.Mode.Tick(5f);
            foreach (var e in enemies)
                Assert.AreEqual(HostageRescueColorHidden, e.LastColor, "可见期耗尽后标记应隐藏为浅蓝");

            // 隐藏期开火 → 立即强制变红（用户要求：不能以蓝色身份发射）
            enemies[0].Fire();
            Assert.AreEqual(HostageRescueColorVisible, enemies[0].LastColor, "隐藏期开火的匪徒必须立即变红");
            Assert.AreEqual(HostageRescueColorHidden, enemies[1].LastColor, "未开火的匪徒不受影响，仍应隐藏");
        }

        [Test]
        public void FireWhileHidden_ResetsToFullVisiblePeriod_ThenCyclesNormally()
        {
            var rig = MakeRig();
            rig.Mode.Start();
            var enemies = rig.Spawner.Spawned.FindAll(t => t.Role == TargetRole.Enemy);

            // 一次大步进 t=0→5s：所有初始计时（≤4.5s）在同一次 UpdateMarks 内翻入隐藏，并统一重置为 3.0s 隐藏计时
            rig.Mode.Tick(5f);
            Assert.AreEqual(HostageRescueColorHidden, enemies[0].LastColor, "前置：t=5s 匪徒0 已隐藏");
            Assert.AreEqual(HostageRescueColorHidden, enemies[1].LastColor, "前置：t=5s 匪徒1 已隐藏");

            enemies[0].Fire();   // 隐藏期开火：立即变红 + 可见计时重置为完整 4.5s
            Assert.AreEqual(HostageRescueColorVisible, enemies[0].LastColor, "隐藏期开火的匪徒必须立即变红");

            // 再步进 4.6s（t=9.6s，两条路径在此分叉且均与随机错峰无关）：
            // · 开火者（重置 4.5s）→ 计时耗尽翻回隐藏；
            // · 若未重置（残留 3.0s 隐藏计时）→ t≈8 就翻回可见，9.6 时应为可见——断言可区分。
            rig.Mode.Tick(4.6f);
            Assert.AreEqual(HostageRescueColorHidden, enemies[0].LastColor, "开火重置=完整可见期 4.5s（t=9.6 应翻回隐藏）");
            // 未开火者：3.0s 隐藏计时在同一步进内耗尽 → 翻回可见
            Assert.AreEqual(HostageRescueColorVisible, enemies[1].LastColor, "未开火者按常规隐藏期 3.0s 翻回可见");
        }

        [Test]
        public void End_UnsubscribesFireEvents_NoCrossSessionLeak()
        {
            var rig = MakeRig();
            rig.Mode.Start();
            var enemies = rig.Spawner.Spawned.FindAll(t => t.Role == TargetRole.Enemy);
            rig.Mode.End();

            // 局末退订后，靶再开火不应抛异常也不应有残留副作用（对象池复用防串局）
            Assert.DoesNotThrow(() => enemies[0].Fire());
        }

        // ===== 测试桩 =====

        private static readonly Color HostageRescueColorVisible = new Color(0.95f, 0.22f, 0.18f);   // 与模式标记红一致
        private static readonly Color HostageRescueColorHidden = new Color(0.42f, 0.62f, 0.95f);   // 与模式隐藏浅蓝一致

        private sealed class Rig
        {
            public HostageRescueMode Mode;
            public RecordingSpawner Spawner;
        }

        private static Rig MakeRig()
        {
            var spawner = new RecordingSpawner();
            var mode = new HostageRescueMode(spawner, new FakeScore(), new TimeService(), new EyedController());
            var cfg = TrainingModeConfig.Default;
            cfg.TargetCount = 9;   // 匪徒 3（GoalValue）+ 无辜者 6
            cfg.DurationSec = 600f;
            cfg.EndRule = TrainingEndRule.Goal(GoalKind.Kills, 3, 600f);
            cfg.CustomParams = null;
            mode.Initialize(cfg);
            return new Rig { Mode = mode, Spawner = spawner };
        }

        /// <summary>记录每次 Configure 的参数与出生靶（按 SpawnConfig.Role 设置阵营，与真实生成器同口径）。</summary>
        private sealed class RecordingSpawner : ITargetSpawner
        {
            public readonly List<SpawnConfig> Configs = new List<SpawnConfig>();
            public readonly List<StubTarget> Spawned = new List<StubTarget>();
            public int ActiveCount { get; private set; }
            public event Action<Vector3> OnTargetSpawned;

            public void Configure(SpawnConfig config) => Configs.Add(config);
            public void SetSpeed(float speed) { }

            public ITarget SpawnNext()
            {
                var t = new StubTarget();
                if (Configs.Count > 0)
                {
                    // 与真实 TargetSpawner 同口径：出生前下发当前配置的阵营与档案
                    //（ProfilePool 抽签逻辑桩不模拟，直接用 Profile 字段）
                    t.SetRole(Configs[Configs.Count - 1].Role);
                    t.SetProfile(Configs[Configs.Count - 1].Profile);
                }
                Spawned.Add(t);
                ActiveCount++;
                t.OnTargetDespawned += _ => ActiveCount--;
                OnTargetSpawned?.Invoke(Vector3.zero);
                return t;
            }

            public void DespawnAll() { ActiveCount = 0; }
            public void MaintainTargetCount() { }
            public void SetAppearance(Color color, float sizeScale) { }
            public void SetCharacterSkin(SkinDef skin) { }
        }

        private sealed class FakeScore : IScoringSystem
        {
            public void Reset() { }
            public void RegisterHit(ITarget target, HitResult hit) { }
            public void RegisterMiss() { }
            public void RegisterKill() { }
            public void RegisterGrenadeKill() { }
            public TrainingScore GetScore() => default(TrainingScore);
        }

        /// <summary>带"眼睛"的控制器桩：人质局 UpdateShields 经 GetSpawnOrigin 读相机位置，
        /// CameraTransform 为 null 会 NRE——给一个真实 Transform（batchmode 允许创建 GameObject）。</summary>
        private sealed class EyedController : IFPSController
        {
            private readonly Transform _eye = new GameObject("test_eye").transform;
            public Transform CameraTransform => _eye;
            public Stance CurrentStance => Stance.Stand;
            public Vector3 HorizontalVelocity => Vector3.zero;
            public void SetMoveSpeed(float speed) { }
            public void SetFOV(float fov) { }
            public void Teleport(Vector3 position, Quaternion rotation) { }
            public void TickMovement(Vector2 moveAxis, Vector2 lookDelta, bool jump, bool crouchPressed,
                bool pronePressed, bool sprintHeld) { }
            public void Lunge(Vector3 dir, float distance, float duration) { }
        }
    }
}
