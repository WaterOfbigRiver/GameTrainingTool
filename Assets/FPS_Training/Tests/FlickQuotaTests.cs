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
    /// Flick（快速闪现靶 / 甩枪）模式配额结算的**独立**门禁（F1 原始验收口径补齐，2026-10-21）。
    ///
    /// 背景：F1 的功能修复（SelfManagedSpawnCycle=true 防止基类 C12 保底一次性刷满、HUD「剩余」分子改已投放数）
    /// 在批次一（9dcf052）已落地，回归当时是往 <c>SpawnFeelAndQuotaTests</c> 增
    /// <c>Flick_GoalRule_SelfManaged_NoBaseOverfill</c> 锁死行为（等价覆盖，可保留）。
    /// 本文件按 F1 原验收判据补齐**独立 Fixture**，把三条口径固化成门禁：
    ///   ① Goal 制 flick 开局交战下场上同屏至多 1 个闪现靶（逐次闪现节奏，不被一次性刷满）；
    ///   ② 整局实际投放数 == TotalQuota（TargetCount×3）；
    ///   ③ 模式已投放账本 _spawnedCount 必须与 spawner 实际投放数一致（两套账同源）。
    ///
    /// 依赖全部为测试桩（含 <c>StubTarget</c>），不加载真实场景；fakes 自包含，不改动既有通过中的 Fixture。
    /// </summary>
    [TestFixture]
    public class FlickQuotaTests
    {
        // ===== ① 开局交战：场上同屏至多 1 个 + 基类保底不得触发 =====

        [Test]
        public void Flick_GoalRule_Opening_FieldStaysSparse_NoBaseOverfill()
        {
            var spawner = new FakeSpawner();
            var time = new TimeService();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), time, new FakeController());
            mode.Initialize(MakeGoalConfig(maxActive: 8, timeLimit: 90f));
            mode.Start();

            // 模拟玩家持续交战：每个 tick 后清空场上靶（真实 flick 靶会超时/被击杀离场），
            // 逼出"空场"瞬间，检验基类 C12 保底是否会借机刷满 MaxActive=8，
            // 以及 flick 是否仍按自身 1.5s 节奏逐个投放。
            int peakActive = 0;
            for (float t = 0f; t < 3f; t += 0.1f)
            {
                mode.Tick(0.1f);
                peakActive = Mathf.Max(peakActive, spawner.ActiveCount);
                spawner.DespawnAll();
            }

            Assert.AreEqual(0, spawner.MaintainCallCount,
                "flick 自管节奏，基类 C12 保底补靶不得触发（F1 修复前开局即被刷满 8 个）");
            Assert.LessOrEqual(peakActive, 1,
                "开局交战下场上同屏至多 1 个闪现靶（逐次闪现节奏），不应被一次性刷满");
        }

        // ===== ② + ③ 整局投放达配额 + 两套账一致 + 清场即结算 =====

        [Test]
        public void Flick_FullSession_DeployedMatchesSpawnerAndReachesQuota()
        {
            var spawner = new FakeSpawner();
            var time = new TimeService();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), time, new FakeController());
            mode.Initialize(MakeGoalConfig(maxActive: 8, timeLimit: 90f));
            mode.Start();

            // 整局按 1.5s 节奏投放，玩家持续清空场上靶腾位（真实对局行为），直到配额打满。
            // 用显式循环变量驱动（不依赖 TimeService 是否在跑），与既有 flick 测试同口径；
            // 循环靠 IsCompleted 退出（_spawnedCount 达配额且清场即置完成），必然终止。
            for (float t = 0f; t < 50f; t += 0.1f)
            {
                mode.Tick(0.1f);
                spawner.DespawnAll();
                if (mode.IsCompleted) break;
            }

            Assert.AreEqual(24, mode.TotalQuota, "总配额 TargetCount×3");
            Assert.AreEqual(24, spawner.SpawnCount, "spawner 实际投放应达配额 24");
            Assert.AreEqual(spawner.SpawnCount, mode.DisplayDeployedCount,
                "模式已投放账本(_spawnedCount)必须与 spawner 投放数一致（F1 修复前两套账不一致）");
            Assert.LessOrEqual(mode.DisplayDeployedCount, mode.TotalQuota, "已投放不超过总配额");

            // 配额打满 + 清场 -> 立即结算（不再空场等倒计时）
            spawner.DespawnAll();
            mode.Tick(0.1f);
            Assert.IsTrue(mode.IsCompleted, "配额打满 + 清场应立刻置完成（不再空场等倒计时）");
        }

        // ===== 辅助 =====

        /// <summary>Goal 制配置（击杀 30 + 时限兜底）——与自测反应轮/瞬现反应靶同款结束规则</summary>
        private static TrainingModeConfig MakeGoalConfig(int maxActive, float timeLimit)
        {
            var cfg = TrainingModeConfig.Default;
            cfg.TargetCount = maxActive;
            cfg.DurationSec = timeLimit;
            cfg.EndRule = TrainingEndRule.Goal(GoalKind.Kills, 30, timeLimit);
            cfg.CustomParams = null;
            return cfg;
        }

        // ===== 测试桩（自包含，与 SpawnFeelAndQuotaTests 口径一致）=====

        private sealed class FakeSpawner : ITargetSpawner
        {
            public SpawnConfig Last;
            /// <summary>Configure 是否已被调用过（SpawnConfig 是 struct，不能与 null 比较）。</summary>
            public bool Configured;
            public int ActiveCount { get; private set; }
            public int SpawnCount { get; private set; }
            public int MaintainCallCount { get; private set; }
            public event Action<Vector3> OnTargetSpawned;

            public void Configure(SpawnConfig config) { Last = config; Configured = true; }
            public void SetSpeed(float speed) { Last.Speed = speed; }

            public ITarget SpawnNext()
            {
                // 与真实 TargetSpawner 同口径：MaxActive 满员时静默返回 null
                //（这正是"C12 保底占坑饿死模式"的机制，桩不模拟它就复现不了故障）
                if (Configured && ActiveCount >= Mathf.Max(1, Last.MaxActive)) return null;
                var t = new StubTarget();
                ActiveCount++;
                SpawnCount++;
                t.OnTargetDespawned += _ => { ActiveCount--; };
                OnTargetSpawned?.Invoke(Vector3.zero);
                return t;
            }

            public void DespawnAll() { ActiveCount = 0; }

            // 与真实 TargetSpawner 同口径：空位即补满（C12 保底走的就是这里）
            public void MaintainTargetCount()
            {
                MaintainCallCount++;
                while (!Configured || ActiveCount < Mathf.Max(1, Last.MaxActive))
                {
                    if (SpawnNext() == null) break;
                }
            }

            public void SetAppearance(Color color, float sizeScale) { }
            public void SetCharacterSkin(SkinDef skin) { }

            /// <summary>模拟玩家把场上靶全部清空（击杀/回收都不留残靶）。</summary>
            public void ClearField() { ActiveCount = 0; }
        }

        private sealed class FakeScoring : IScoringSystem
        {
            public int MissCount { get; private set; }
            public int KillCount { get; private set; }
            public void Reset() { MissCount = 0; KillCount = 0; }
            public void RegisterHit(ITarget target, HitResult hit) { }
            public void RegisterMiss() { MissCount++; }
            public void RegisterKill() { KillCount++; }
            public void RegisterGrenadeKill() { KillCount++; GrenadeKillCount++; }
            public int GrenadeKillCount { get; private set; }
            public TrainingScore GetScore() => default(TrainingScore);
        }

        private sealed class FakeController : IFPSController
        {
            public Transform CameraTransform => null;
            public Stance CurrentStance => Stance.Stand;
            public Vector3 HorizontalVelocity => Vector3.zero;   // 静态桩：镜像靶取数在此为 0（靶不动）
            public void SetMoveSpeed(float speed) { }
            public void SetFOV(float fov) { }
            public void Teleport(Vector3 position, Quaternion rotation) { }
            public void TickMovement(Vector2 moveAxis, Vector2 lookDelta, bool jump, bool crouchPressed,
                bool pronePressed, bool sprintHeld) { }
            public void Lunge(Vector3 dir, float distance, float duration) { }
        }
    }
}
