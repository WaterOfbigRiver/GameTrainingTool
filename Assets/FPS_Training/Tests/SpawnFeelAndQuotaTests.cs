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
    /// 生成手感参数化 + 配额结算 + 语言包一致性 + 场景护栏（A 主线：把"看不见的判据"变成门禁）。
    ///
    /// 背景：2026-10-15 的 6.11~6.13 三批改动（生成扇形参数化 / 反应窗口参数化 / flick 配额结算 /
    /// 语言包条目同步 / 场景测试组件残留）在落地时**没有任何自动化覆盖**，只能靠人工走查。
    /// 本文件把它们固化成可在 batchmode 下跑的纯逻辑用例——用到的依赖全部是测试桩，不需要真实场景。
    /// </summary>
    [TestFixture]
    public class SpawnFeelAndQuotaTests
    {
        // ===== 生成扇形（SpawnArcHalfDeg）=====

        [Test]
        public void Arc_CustomParam_IsPassedToSpawner()
        {
            var spawner = new FakeSpawner();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), new TimeService(), new FakeController());
            mode.Initialize(MakeConfig(arc: 55f));
            Assert.AreEqual(55f, spawner.Last.SpawnArcHalfDeg, 0.01f, "场景配置的扇形半角应透传给生成器");
        }

        [Test]
        public void Arc_IsClampedToSaneRange()
        {
            var spawner = new FakeSpawner();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), new TimeService(), new FakeController());

            mode.Initialize(MakeConfig(arc: 5f));
            Assert.AreEqual(10f, spawner.Last.SpawnArcHalfDeg, 0.01f, "扇形过窄会退化成一条线，应被钳到下限 10°");

            mode.Initialize(MakeConfig(arc: 200f));
            Assert.AreEqual(180f, spawner.Last.SpawnArcHalfDeg, 0.01f, "扇形上限 180°");
        }

        [Test]
        public void Arc_Absent_StaysZero_AndDefaultIs70()
        {
            var spawner = new FakeSpawner();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), new TimeService(), new FakeController());
            mode.Initialize(MakeConfig(arc: 0f));
            // 0 = "沿用模式默认"，由 TargetSpawner.Configure 兜底为 70°（此处断言契约两端都要对）
            Assert.AreEqual(0f, spawner.Last.SpawnArcHalfDeg, 0.01f, "未配置时保持 0，交给生成器兜底");
            Assert.AreEqual(70f, SpawnConfig.Default.SpawnArcHalfDeg, 0.01f, "生成器兜底值仍是 70°");
        }

        // ===== flick 配额：打完且清场即结算 =====

        [Test]
        public void Flick_TotalQuota_IsTargetCountTimes3()
        {
            var spawner = new FakeSpawner();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), new TimeService(), new FakeController());
            var cfg = MakeConfig();
            cfg.TargetCount = 8;
            mode.Initialize(cfg);
            Assert.AreEqual(24, mode.TotalQuota, "HUD 显示的总配额应与补靶上限同源（TargetCount×3）");
        }

        [Test]
        public void Flick_Completes_WhenQuotaExhaustedAndFieldCleared()
        {
            var spawner = new FakeSpawner();
            var time = new TimeService();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), time, new FakeController());
            var cfg = MakeConfig();
            cfg.TargetCount = 8;   // 配额 24
            mode.Initialize(cfg);
            mode.Start();

            // 补靶间隔 1.5s → 约 36s 打满配额。
            //
            // 关键（本用例长期挂红的根因）：**闪现靶会离场**——每 1.5s 投一个，上一个靶在此之前
            // 已被玩家击杀或超时消失。而 FakeSpawner 不会自动回收（真实 TargetSpawner 会），
            // 若不模拟"靶离场"，场上会一直占满 MaxActive，SpawnNext 恒返回 null，
            // 已投放数永远停在 8（< 配额 24），于是"打满 + 清场即结算"永远不成立。
            // 这是**测试桩保真度问题，不是产品逻辑缺陷**——真实对局里玩家击杀即腾位。
            float sinceLeave = 0f;
            while (time.ElapsedSeconds < 40f)
            {
                mode.Tick(0.1f);
                // 只在配额未满时腾位；打满后保留场上最后一个靶，
                // 以便下面验证"场上仍有靶时不该结算"→"清场才结算"这一对语义
                if (mode.DisplayDeployedCount >= mode.TotalQuota) continue;
                sinceLeave += 0.1f;
                if (sinceLeave >= 1.4f) { spawner.ClearField(); sinceLeave = 0f; }
            }
            Assert.IsFalse(mode.IsCompleted, "配额未满或场上仍有靶时不该结算");

            // 玩家把场上剩余靶清空 -> 立即结算（修复前：空场挂机等倒计时）
            spawner.ClearField();
            mode.Tick(0.1f);
            Assert.IsTrue(mode.IsCompleted, "配额打满 + 清场应立刻置完成");
        }

        // ===== F1 回归：SelfManagedSpawnCycle 防止基类 C12 保底一次性刷满 =====

        [Test]
        public void Flick_GoalRule_SelfManaged_NoBaseOverfill()
        {
            // 修复前：基类 C12 保底在 Goal 制空场即补满 MaxActive，闪现靶被一次性刷满 8 个，
            // 且整局投放永远到不了配额 24（测试桩不模拟击杀腾位时还会卡死）。
            // 修复后：SelfManagedSpawnCycle=true，基类不再强制补靶，flick 按 1.5s 节奏自管投放。
            var spawner = new FakeSpawner();
            var time = new TimeService();
            var mode = new FlickTargetMode(spawner, new FakeScoring(), time, new FakeController());
            mode.Initialize(MakeGoalConfig(maxActive: 8, timeLimit: 90f));   // 配额 24
            mode.Start();

            // 模拟玩家持续清空场上靶（回落 active=0），逼出"空场"瞬间检验基类是否会借机刷满
            for (float t = 0f; t < 50f; t += 0.1f)
            {
                mode.Tick(0.1f);
                spawner.DespawnAll();
            }

            Assert.AreEqual(0, spawner.MaintainCallCount,
                "flick 自管节奏，基类 C12 保底补靶不得触发（F1 修复前会被刷满 8 个）");
            Assert.GreaterOrEqual(spawner.SpawnCount, 24,
                "flick 按 1.5s 节奏投放，整局应达配额 TargetCount×3（F1 修复前桩不腾位会卡死）");
            Assert.AreEqual(24, mode.TotalQuota, "总配额 TargetCount×3");
        }

        // ===== reflex 停留窗口（ReflexWindowSec）=====

        [Test]
        public void Reaction_Window_CustomParam_IsRespected()
        {
            // 两局同样推进 1.3s：窗口 1.0s 的应已记 miss，窗口 1.4s 的还没到
            var shortWin = MakeReaction(1.0f);
            var longWin = MakeReaction(1.4f);

            RunUntil(shortWin.Time, shortWin.Mode, 1.75f);   // 0.5s 首靶 + 约 1.25s 观察
            RunUntil(longWin.Time, longWin.Mode, 1.75f);

            Assert.AreEqual(1, shortWin.Scoring.MissCount, "窗口 1.0s：约 1.25s 未击中应记一次未反应");
            Assert.AreEqual(0, longWin.Scoring.MissCount, "窗口 1.4s：约 1.25s 未击中还不算超时");
        }

        [Test]
        public void Reaction_Window_DefaultIs1Point2()
        {
            var rig = MakeReaction(0f);   // 不配置 = 沿用默认 1.2s
            RunUntil(rig.Time, rig.Mode, 2.0f);   // 0.5 首靶 + 约 1.5s > 1.2
            Assert.AreEqual(1, rig.Scoring.MissCount, "默认窗口 1.2s：约 1.5s 未击中应记 miss");
        }

        // ===== reflex × Goal 规则：C12 保底占坑饿死瞬现循环的回归（2026-10-18）=====
        // 既有窗口用例全用 Timed 规则，恰好绕开"C12 保底只在 Goal 制触发"的故障组合——
        // 测试全绿但真机必坏（自测反应轮/瞬现反应靶都是 Goal 制）。以下两例补上该组合。

        [Test]
        public void Reaction_GoalRule_NoSpawnBeforeModeCooldown()
        {
            // 开局空档期（模式首发冷却 0.5s）内不得有任何生成。
            // 修复前：C12 保底在首个 Tick 即抢先生成占满 MaxActive=1 → 模式整局被饿死。
            var spawner = new FakeSpawner();
            var time = new TimeService();
            var mode = new ReactionTargetMode(spawner, new FakeScoring(), time, new FakeController());
            mode.Initialize(MakeGoalConfig(maxActive: 1, timeLimit: 90f));
            mode.Start();
            RunUntil(time, mode, 0.3f);
            Assert.AreEqual(0, spawner.SpawnCount, "开局 0.5s 冷却内保底不得抢先生成（占坑会饿死瞬现循环）");
        }

        [Test]
        public void Reaction_GoalRule_FlashCycleKeepsRunning()
        {
            // Goal 制 + MaxActive=1（自测反应轮/瞬现反应靶同款配置）：5.5s 内应完成
            // 首发 → 超时消失 → 间隔重现至少 3 轮（0.5s 首发 + 每轮 ≈1.2s 窗口 + ≤0.7s 间隔）。
            // 修复前：保底生成的靶永久蹲守，90s 仅 1~4 次生成、0 次 miss。
            var spawner = new FakeSpawner();
            var scoring = new FakeScoring();
            var time = new TimeService();
            var mode = new ReactionTargetMode(spawner, scoring, time, new FakeController());
            mode.Initialize(MakeGoalConfig(maxActive: 1, timeLimit: 90f));
            mode.Start();
            RunUntil(time, mode, 5.5f);
            Assert.GreaterOrEqual(spawner.SpawnCount, 3, "瞬现循环应持续生成新靶，不得被保底占坑饿死");
            Assert.GreaterOrEqual(scoring.MissCount, 2, "未击中的靶应按窗口超时记 miss（蹲守靶永不超时即为本 bug 症状）");
        }

        // ===== 语言包一致性 + 场景护栏 =====

        [Test]
        public void Localization_AllPacksHaveEqualEntryCount()
        {
            var langs = Localization.SupportedLanguages;
            Assert.IsTrue(langs != null && langs.Length >= 2, "至少应内置源语言 + 若干译文包");

            // 只比较**译文包**：源语言（zh-CN）的 key 本身就是源文本，且允许被玩家语言包覆盖
            // （LangDir 下的 zh-CN.json 会被导入进字典，条目数与内置译文包不同属正常），
            // 拿它当基准会得出假失败。故跳过源语言，以第一个译文包为基准。
            int baseline = -1;
            int packs = 0;
            foreach (var lang in langs)
            {
                if (lang == Localization.SourceLanguage) continue;
                int count = Localization.EntryCount(lang);
                if (count <= 0) continue;
                if (baseline < 0) baseline = count;
                Assert.AreEqual(baseline, count, $"语言包 {lang} 条目数与基准不一致（新增文案需同步所有语言包）");
                packs++;
            }
            Assert.Greater(baseline, 0, "基准语言包条目数应大于 0");
            Assert.Greater(packs, 10, "内置译文包数量异常（应为 13 个左右）");
        }

        [Test]
        public void BootstrapScene_HasNoTestComponents()
        {
            // 6.13 回归：场景里曾持久化挂载 FrameworkSmokeTest，每次 Play 都自跑生成测试靶
            // （表现为"主菜单出现 3 个橙色箭头"）。此处用脚本 guid 做静态护栏，不加载场景。
            const string smokeTestGuid = "d8403ebc46392015cba19ba5ab39f4e6";
            var path = System.IO.Path.Combine(Application.dataPath, "FPS_Training/Boot/BootstrapScene.unity");
            Assert.IsTrue(System.IO.File.Exists(path), $"场景文件不存在: {path}");
            var text = System.IO.File.ReadAllText(path);
            Assert.IsFalse(text.Contains(smokeTestGuid), "Bootstrap 场景不得挂载测试用脚本（会随 Play 自跑）");
        }

        // ===== 辅助 =====

        private static TrainingModeConfig MakeConfig(float arc = 0f, float window = 0f)
        {
            var cfg = TrainingModeConfig.Default;
            cfg.TargetCount = 8;
            cfg.DurationSec = 600f;   // 足够长，避免"倒计时先到"干扰配额/窗口断言
            cfg.EndRule = TrainingEndRule.Timed(600f);
            cfg.CustomParams = new Dictionary<string, object>();
            if (arc > 0f) cfg.CustomParams["arc"] = arc;
            if (window > 0f) cfg.CustomParams["window"] = window;
            if (cfg.CustomParams.Count == 0) cfg.CustomParams = null;
            return cfg;
        }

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

        private static ReactionRig MakeReaction(float window)
        {
            var spawner = new FakeSpawner();
            var scoring = new FakeScoring();
            var time = new TimeService();
            var mode = new ReactionTargetMode(spawner, scoring, time, new FakeController());
            mode.Initialize(MakeConfig(window: window));
            mode.Start();
            return new ReactionRig { Mode = mode, Time = time, Scoring = scoring, Spawner = spawner };
        }

        private static void RunUntil(ITimeService time, ITrainingMode mode, float seconds, float dt = 0.1f)
        {
            while (time.ElapsedSeconds < seconds) mode.Tick(dt);
        }

        private sealed class ReactionRig
        {
            public ITrainingMode Mode;
            public ITimeService Time;
            public FakeScoring Scoring;
            public FakeSpawner Spawner;
        }

        // ===== 测试桩 =====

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
