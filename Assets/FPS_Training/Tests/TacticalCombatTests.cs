using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 战术对抗系统门禁（2026-10-20 P1 纯逻辑层，见《战术对抗系统设计文档_20261020.md》）。
    ///
    /// 覆盖四个纯逻辑模块 —— 弹道 / 爆炸伤害 / 烟雾遮蔽 / 拾取判定 / 敌人效用决策 / 地图按模式过滤。
    /// 全部为静态函数与 struct，不依赖场景、不依赖物理引擎，headless 可精确断言。
    /// 表现层（手雷飞行视觉、烟雾材质、AI 位移）依赖 Unity 运行时，在 P2/P3 落好后留给实机走查。
    ///
    /// 地图部分一律走 MapLibrary.BuildBuiltin() 而非 All：
    /// ForMode 是带 IO 的入口（外置 maps.json 会整体接管），门禁断言必须打在内置表上。
    /// </summary>
    [TestFixture]
    public class TacticalCombatTests
    {
        // ==================== 1) 弹道 ====================

        [Test]
        public void Ballistics_LowArc_LandsOnTarget()
        {
            var from = new Vector3(0f, 1.5f, 0f);
            var to = new Vector3(0f, 1.5f, 20f);
            Assert.IsTrue(Ballistics.SolveLowArc(from, to, 20f, out var v), "20m 在 20m/s 射程内应可解");

            var t = Ballistics.FlightTime(from, to, 20f);
            Assert.Greater(t, 0f, "飞行时间应为正");
            var p = Ballistics.PositionAt(from, v, t);
            Assert.AreEqual(0f, Vector3.Distance(p, to), 0.05f,
                "闭式解落点应命中目标（解析解与闭式积分一致）");
        }

        [Test]
        public void Ballistics_LowArc_HandlesHeightDifference()
        {
            var from = new Vector3(0f, 1.5f, 0f);
            var to = new Vector3(0f, 6f, 15f);   // 往高处扔（扔上二楼窗口）
            Assert.IsTrue(Ballistics.SolveLowArc(from, to, 22f, out var v), "低弧应支持正向高度差");
            var t = Ballistics.FlightTime(from, to, 22f);
            var p = Ballistics.PositionAt(from, v, t);
            Assert.AreEqual(0f, Vector3.Distance(p, to), 0.05f);

            // 反向：从高处往下扔也必须可解（站屋顶往下扔）
            var down = new Vector3(0f, 1.5f, 15f);
            Assert.IsTrue(Ballistics.SolveLowArc(new Vector3(0f, 6f, 0f), down, 22f, out _),
                "低弧应支持负向高度差");
        }

        [Test]
        public void Ballistics_OutOfRange_IsUnsolvable_NotGarbage()
        {
            var from = new Vector3(0f, 1.5f, 0f);
            var far = new Vector3(0f, 1.5f, 60f);
            Assert.IsFalse(Ballistics.SolveLowArc(from, far, 20f, out _),
                "超射程必须判无解（敌人据此放弃投掷，防「扔到天上炸自己脚」）");
            Assert.AreEqual(-1f, Ballistics.FlightTime(from, far, 20f), 0.0001f,
                "无解时飞行时间返回 -1 而非 0（0 会被误当作「瞬间命中」）");

            // 射程边界：v²/g，20m/s ⇒ 400/15.7 ≈ 25.5m
            Assert.AreEqual(25.48f, Ballistics.MaxRange(20f), 0.05f);
            Assert.IsTrue(Ballistics.SolveLowArc(from, new Vector3(0f, 1.5f, 24f), 20f, out _),
                "射程内应可解");
        }

        [Test]
        public void Ballistics_PredictIntercept_LeadsMovingTarget()
        {
            var from = new Vector3(0f, 1.5f, 0f);
            var target = new Vector3(20f, 1.5f, 0f);
            var vel = new Vector3(0f, 0f, 6f);   // 玩家横向跑动 6m/s

            Assert.IsTrue(Ballistics.PredictIntercept(from, target, vel, 20f, out var aim));
            Assert.Greater(aim.z, target.z + 2f, "必须打出提前量（朝玩家前方扔，而不是脚下）");
            Assert.IsTrue(Ballistics.SolveLowArc(from, aim, 20f, out _),
                "预判点本身必须仍在射程内（否则敌人拿到一个够不着的落点）");

            // 静止目标：提前量应为 0（不引入无谓偏移）
            Assert.IsTrue(Ballistics.PredictIntercept(from, target, Vector3.zero, 20f, out var still));
            Assert.AreEqual(target.z, still.z, 0.01f);
        }

        [Test]
        public void ThrowableDef_Presets_AreValidWithSaneRanges()
        {
            var pf = ThrowableDef.PlayerFrag;
            var ef = ThrowableDef.EnemyFrag;
            var ps = ThrowableDef.PlayerSmoke;
            Assert.IsTrue(pf.IsValid && ef.IsValid && ps.IsValid, "三套预设结构必须合法");
            Assert.AreEqual(ThrowableKind.Frag, pf.Kind);
            Assert.AreEqual(ThrowableKind.Smoke, ps.Kind);

            // 玩家必须扔得比敌人远（否则玩家没有"扔得过的距离优势"）
            Assert.Greater(Ballistics.MaxRange(pf.ThrowSpeed), Ballistics.MaxRange(ef.ThrowSpeed),
                "玩家手雷射程应大于敌人的");
            Assert.GreaterOrEqual(Ballistics.MaxRange(ef.ThrowSpeed), EnemyTactics.GrenadeMaxDist - 1f,
                "敌雷射程须覆盖 AI 的手雷上限距离，否则 26m 档永远判定为够不着");

            // 烟雾弹无引信（落地静止后起雾，6s 兜底），生命周期自洽
            Assert.AreEqual(0f, ps.FuseSec, 0.0001f);
            Assert.AreEqual(1f + 2f + 10f + 2f, ps.SmokeLifeSec, 0.0001f);
        }

        // ==================== 2) 爆炸伤害 ====================

        [Test]
        public void Explosion_DamageDecreasesWithDistance_AndEndsAtRadius()
        {
            var def = ThrowableDef.PlayerFrag;   // 半径 5m / 爆心 100 / 边缘 0.25
            Assert.AreEqual(100f, Explosion.DamageAt(0f, def), 0.0001f, "爆心 = MaxDamage");
            Assert.AreEqual(62.5f, Explosion.DamageAt(2.5f, def), 0.0001f, "半程 = 100×(1−0.5×0.75)");
            Assert.AreEqual(26.5f, Explosion.DamageAt(4.9f, def), 0.1f, "接近边缘时已是边缘伤害量级");

            // 单调不增是护栏：近距离伤害绝不能小于远距离
            Assert.Greater(Explosion.DamageAt(0f, def), Explosion.DamageAt(2f, def));
            Assert.Greater(Explosion.DamageAt(2f, def), Explosion.DamageAt(4f, def));
        }

        [Test]
        public void Explosion_OutsideBlastRadius_IsZero()
        {
            var def = ThrowableDef.PlayerFrag;
            Assert.AreEqual(0f, Explosion.DamageAt(5f, def), 0.0001f, "恰好在半径上取 0（半开区间）");
            Assert.AreEqual(0f, Explosion.DamageAt(50f, def), 0.0001f);
            Assert.IsFalse(Explosion.IsInBlast(new Vector3(50f, 0f, 0f), Vector3.zero, def));
            Assert.IsTrue(Explosion.IsInBlast(new Vector3(3f, 0f, 0f), Vector3.zero, def));
        }

        [Test]
        public void Explosion_CoverReducesButDoesNotNullify()
        {
            var def = ThrowableDef.PlayerFrag;
            Assert.AreEqual(100f, Explosion.ApplyCover(100f, false, def), 0.0001f, "无遮挡不衰减");
            Assert.AreEqual(25f, Explosion.ApplyCover(100f, true, def), 0.0001f,
                "掩体后 = ×0.25：刻意不归零，否则「隔薄墙绝对安全」会让爆炸失去存在感");
            Assert.AreEqual(25f, Explosion.Resolve(0f, true, def), 0.0001f);
            Assert.AreEqual(100f, Explosion.Resolve(0f, false, def), 0.0001f);
            Assert.AreEqual(15.625f, Explosion.Resolve(2.5f, true, def), 0.0001f, "距离+掩体叠加");
        }

        // ==================== 3) 烟雾遮蔽 ====================

        [Test]
        public void Smoke_LineThroughCenter_IsBlocked()
        {
            Assert.IsTrue(SmokeMath.BlocksSight(
                    new Vector3(0f, 1f, 0f), new Vector3(10f, 1f, 0f),
                    new Vector3(5f, 1f, 0f), 3.5f),
                "视线穿心必须被挡");
        }

        [Test]
        public void Smoke_NearMissOutsideRadius_IsNotBlocked()
        {
            Assert.IsFalse(SmokeMath.BlocksSight(
                    new Vector3(0f, 1f, 0f), new Vector3(10f, 1f, 0f),
                    new Vector3(5f, 1f, 4f), 3.5f),
                "烟团在视线旁 4m（>半径 3.5）不该挡视线");
        }

        [Test]
        public void Smoke_ShortSegmentFarAway_IsNotBlocked()
        {
            Assert.IsFalse(SmokeMath.BlocksSight(
                    new Vector3(20f, 1f, 0f), new Vector3(30f, 1f, 0f),
                    new Vector3(0f, 1f, 0f), 3.5f), "线段整体在烟团外不该挡");
        }

        [Test]
        public void Smoke_EndpointInside_IsBlocked()
        {
            Assert.IsTrue(SmokeMath.BlocksSight(
                    new Vector3(0f, 1f, 0f), new Vector3(2f, 1f, 0f),
                    new Vector3(2.5f, 1f, 0f), 3.5f),
                "端点落在烟团内也算被挡（站在烟里 = 看不见外面）");
        }

        [Test]
        public void Smoke_DegenerateInput_DoesNotThrowOrBlock()
        {
            // 零长线段（两点重合）：退化分支走"点-球判定"，在烟团外应判不挡
            Assert.IsFalse(SmokeMath.BlocksSight(
                    new Vector3(50f, 1f, 0f), new Vector3(50f, 1f, 0f),
                    new Vector3(0f, 1f, 0f), 3.5f), "零长线段在烟团外不该被判遮挡");
            // 站在烟里 = 看不见外面（点落在球内 → 遮挡成立，这是正确行为不是 bug）
            Assert.IsTrue(SmokeMath.BlocksSight(
                new Vector3(1f, 1f, 0f), new Vector3(1f, 1f, 0f),
                new Vector3(0f, 1f, 0f), 3.5f), "站在烟团里应判为被遮挡");
            Assert.IsFalse(SmokeMath.BlocksSight(Vector3.zero, Vector3.one, Vector3.one, 0f),
                "半径为 0 的烟团不遮挡");
            Assert.DoesNotThrow(() => SmokeMath.BlocksSight(Vector3.zero, Vector3.one, Vector3.one, -1f));
        }

        // ==================== 4) 拾取物 ====================

        [Test]
        public void Pickup_HealthPickedWhenWounded_OrStoredAtFullHealth()
        {
            var pack = PickupDef.HealthPack;
            Assert.IsTrue(PickupDef.ShouldPickup(pack, 1.0f, false, 50f, 100f), "残血应可拾取");
            Assert.IsTrue(PickupDef.ShouldPickup(pack, 1.0f, false, 100f, 100f),
                "玩家满血也可拾入背包储存，是否消耗由使用时再判断");
            Assert.IsFalse(PickupDef.ShouldPickup(pack, 5.0f, false, 50f, 100f), "超出半径不拾取");
            Assert.IsTrue(PickupDef.ShouldPickup(pack, 1.0f, true, 50f, 100f), "敌人残血可以捡血包");
            Assert.IsFalse(PickupDef.ShouldPickup(pack, 1.0f, true, 100f, 100f), "敌人满血不抢血包");
        }

        [Test]
        public void Pickup_HealClampsToMax()
        {
            var pack = PickupDef.HealthPack;
            Assert.AreEqual(35f, PickupDef.HealAmount(pack, 40f, 100f), 0.0001f);
            Assert.AreEqual(15f, PickupDef.HealAmount(pack, 85f, 100f), 0.0001f, "回血钳到上限不溢出");
            Assert.AreEqual(0f, PickupDef.HealAmount(pack, 100f, 100f), 0.0001f, "满血回 0");
            Assert.AreEqual(0f, PickupDef.HealAmount(PickupDef.GrenadeCrate, 40f, 100f), 0.0001f,
                "非血包无回血量");
        }

        [Test]
        public void Pickup_AmmoCratesArePlayerOnly()
        {
            Assert.IsFalse(PickupDef.ShouldPickup(PickupDef.GrenadeCrate, 1.0f, true, 50f, 100f),
                "敌人不捡手雷（否则玩家扔的补给在喂敌人手雷）");
            Assert.IsFalse(PickupDef.ShouldPickup(PickupDef.SmokeCrate, 1.0f, true, 50f, 100f));
            Assert.IsTrue(PickupDef.ShouldPickup(PickupDef.GrenadeCrate, 1.0f, false, 50f, 100f));
            Assert.IsFalse(PickupDef.IsRespawnable(PickupDef.GrenadeCrate), "弹药补给一次性");
            Assert.IsTrue(PickupDef.IsRespawnable(PickupDef.HealthPack), "血包会重生");
        }

        [Test]
        public void Pickup_AmmoBoxAddsOneInventoryItemNotReserveAmount()
        {
            var systemGo = new GameObject("PickupSystem_Test");
            var itemGo = new GameObject("AmmoBox_Test");
            try
            {
                var system = systemGo.AddComponent<PickupSystem>();
                var item = itemGo.AddComponent<PickupItem>();
                item.Setup(PickupDef.AmmoBox, Vector3.zero, 0f);
                var received = -1f;
                system.OnPlayerPickedUp += (kind, amount) =>
                {
                    if (kind == PickupKind.Ammo) received = amount;
                };

                Assert.IsTrue(system.TryConsume(item, false, null), "玩家应能拾取有效子弹盒");
                Assert.AreEqual(1f, received, "一次拾取只入库 1 个子弹盒，不能把备弹量 30 当成盒子数量");
                Assert.AreEqual(30f, PickupDef.AmmoBox.Amount, "Amount=30 仅表示使用时补充的备弹量");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(itemGo);
                UnityEngine.Object.DestroyImmediate(systemGo);
            }
        }

        // ==================== 5) 敌人效用决策 ====================

        [Test]
        public void Tactics_VisiblePlayerAtRange_Shoots()
        {
            var c = Ctx(EnemyAiProfile.Elite, canSee: true, known: true, distance: 20f);
            Assert.AreEqual(EnemyAction.Shoot, EnemyTactics.PickBest(c), "看得见就该开枪");
        }

        [Test]
        public void Tactics_WoundedWithPackNearby_SeeksHealthOverShooting()
        {
            var c = Ctx(EnemyAiProfile.Elite, canSee: true, known: true, distance: 15f,
                hpRatio: 0.3f, packNearby: true);
            Assert.AreEqual(EnemyAction.SeekHealth, EnemyTactics.PickBest(c),
                "残血+附近有包：先活下来再打（设计文档 §5.3 优先级高于交火）");
            // 新兵与老兵不会抢包（UseHealthPack=false）
            var vet = Ctx(EnemyAiProfile.Veteran, canSee: true, known: true, distance: 15f,
                hpRatio: 0.3f, packNearby: true);
            Assert.AreNotEqual(EnemyAction.SeekHealth, EnemyTactics.PickBest(vet));
        }

        [Test]
        public void Tactics_PlayerBehindCover_EliteThrowsGrenade()
        {
            // 玩家记忆内但当前不可见 = 躲在掩体后 → 扔雷逼位
            var c = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 18f,
                grenadeReady: true);
            Assert.AreEqual(EnemyAction.Grenade, EnemyTactics.PickBest(c),
                "玩家躲掩体后：开火分为 0，应转为扔雷逼位");
            // 看得见时仍以开火为主
            var seen = Ctx(EnemyAiProfile.Elite, canSee: true, known: true, distance: 18f,
                grenadeReady: true);
            Assert.AreEqual(EnemyAction.Shoot, EnemyTactics.PickBest(seen));
        }

        [Test]
        public void Tactics_ReloadWindow_RaisesGrenadePriority()
        {
            var base_ = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 18f,
                grenadeReady: true);
            var reload = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 18f,
                grenadeReady: true, reloading: true);
            var s0 = EnemyTactics.Score(EnemyAction.Grenade, base_);
            var s1 = EnemyTactics.Score(EnemyAction.Grenade, reload);
            Assert.Greater(s1, s0, "玩家换弹是突进/扔雷的窗口（惩罚错误时机换弹）");
            Assert.AreEqual(EnemyTactics.ReloadWindowBonus, s1 / s0, 0.001f);
        }

        [Test]
        public void Tactics_RecruitNeverUsesGadgets()
        {
            var c = Ctx(EnemyAiProfile.Recruit, canSee: false, known: true, distance: 18f,
                grenadeReady: true, smokeReady: true, hpRatio: 0.3f, packNearby: true);
            Assert.AreEqual(0f, EnemyTactics.Score(EnemyAction.Grenade, c), 0.0001f, "新兵不扔雷");
            Assert.AreEqual(0f, EnemyTactics.Score(EnemyAction.Smoke, c), 0.0001f, "新兵不丢烟");
            Assert.AreEqual(0f, EnemyTactics.Score(EnemyAction.SeekHealth, c), 0.0001f, "新兵不抢包");
            Assert.AreEqual(0f, EnemyTactics.Score(EnemyAction.Flank, c), 0.0001f, "新兵不绕侧翼");
            Assert.AreNotEqual(EnemyAction.Grenade, EnemyTactics.PickBest(c));
        }

        [Test]
        public void Tactics_RepositionIsSuppressedDuringCooldown()
        {
            // 交火 10s 未换位，但刚换过位（1s）→ 压制（防敌人在两掩体间抽搐乱窜）
            var cooling = Ctx(EnemyAiProfile.Elite, canSee: false, distance: 18f,
                sinceReposition: 1f, sinceEngaged: 10f);
            Assert.AreNotEqual(EnemyAction.Reposition, EnemyTactics.PickBest(cooling),
                "换位冷却内不应再换位");
            // 冷却结束 → 正常换位
            var ready = Ctx(EnemyAiProfile.Elite, canSee: false, distance: 18f,
                sinceReposition: 5f, sinceEngaged: 10f);
            Assert.AreEqual(EnemyAction.Reposition, EnemyTactics.PickBest(ready));
        }

        [Test]
        public void Tactics_BeingHitEvadesInsteadOfShooting()
        {
            var c = Ctx(EnemyAiProfile.Elite, canSee: true, known: true, distance: 10f,
                hitRecently: true);
            Assert.AreEqual(EnemyAction.Evade, EnemyTactics.PickBest(c),
                "挨打了先闪避（否则表现为「站着挨枪不还手也不躲」）");
        }

        [Test]
        public void Tactics_PlayerInCover_MovesInsteadOfShooting()
        {
            // 玩家躲在掩体后（看不见但记忆内）且手雷在冷却 → 近距压上去、远距绕侧翼
            var close = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 12f,
                playerSeesMe: false);
            Assert.AreEqual(EnemyAction.Advance, EnemyTactics.PickBest(close), "近距 → 压上去突进");

            var far = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 25f,
                playerSeesMe: false);
            Assert.AreEqual(EnemyAction.Flank, EnemyTactics.PickBest(far), "远距 → 绕侧翼包抄");

            // 被玩家盯着就不送（只能等对枪或扔雷）
            var watched = Ctx(EnemyAiProfile.Elite, canSee: false, known: true, distance: 12f,
                playerSeesMe: true);
            Assert.AreNotEqual(EnemyAction.Advance, EnemyTactics.PickBest(watched));

            // 看得见玩家时不做无谓走位：直接对枪
            var visible = Ctx(EnemyAiProfile.Elite, canSee: true, known: true, distance: 12f,
                playerSeesMe: false);
            Assert.AreEqual(EnemyAction.Shoot, EnemyTactics.PickBest(visible));
        }

        [Test]
        public void Tactics_ProfilesAreValidAndOrderedByTier()
        {
            Assert.IsTrue(EnemyAiProfile.Off.IsValid);
            Assert.IsTrue(EnemyAiProfile.Recruit.IsValid);
            Assert.IsTrue(EnemyAiProfile.Veteran.IsValid);
            Assert.IsTrue(EnemyAiProfile.Elite.IsValid);
            Assert.IsFalse(EnemyAiProfile.Off.Enabled, "默认零值 = 不启用 AI（既有档案零变更）");

            // 档位递进：反应更快、枪法更准
            Assert.Greater(EnemyAiProfile.Recruit.ReactionSec, EnemyAiProfile.Veteran.ReactionSec);
            Assert.Greater(EnemyAiProfile.Veteran.ReactionSec, EnemyAiProfile.Elite.ReactionSec);
            Assert.Greater(EnemyAiProfile.Veteran.AccuracyScale, EnemyAiProfile.Recruit.AccuracyScale);
            Assert.AreEqual(EnemyTier.None, EnemyAiProfile.Off.Tier);
            Assert.AreEqual(EnemyTier.Elite, EnemyAiProfile.Of(EnemyTier.Elite).Tier);
        }

        // ==================== 6) 地图按模式过滤 ====================

        [Test]
        public void Map_ForMode_ExcludesTemplates()
        {
            var forSkirmish = MapLibrary.SelectForMode(MapLibrary.BuildBuiltin(), "skirmish");
            foreach (var m in forSkirmish)
                Assert.IsFalse(m.IsTemplate, "模板是 maps.json 的复制源，不该出现在下拉里: " + m.Id);
            foreach (var id in new[] { "arena_template", "town_template", "field_template", "minimal_template" })
                Assert.IsTrue(forSkirmish.Find(m => m.Id == id) == null, "模板被过滤: " + id);
        }

        [Test]
        public void Map_ForMode_SymmetricRangeIsAimOnly()
        {
            var builtin = MapLibrary.BuildBuiltin();
            // 无掩体的干净场：不给乱斗（会退化成站桩对枪）
            Assert.IsTrue(MapLibrary.SelectForMode(builtin, "skirmish").Find(m => m.Id == "symmetric_range") == null);
            Assert.IsTrue(MapLibrary.SelectForMode(builtin, "flick").Find(m => m.Id == "symmetric_range") != null);
            Assert.IsTrue(MapLibrary.SelectForMode(builtin, "static").Find(m => m.Id == "symmetric_range") != null);
        }

        [Test]
        public void Map_ForMode_TownAndOutpostAreBrawlMaps()
        {
            var builtin = MapLibrary.BuildBuiltin();
            var brawl = MapLibrary.SelectForMode(builtin, "skirmish");
            Assert.IsTrue(brawl.Find(m => m.Id == "desert_town") != null, "沙漠小镇应可打乱斗");
            Assert.IsTrue(brawl.Find(m => m.Id == "ruin_outpost") != null, "废墟前哨应可打乱斗");
            // 通用图（无 Modes）永远可选
            Assert.IsTrue(brawl.Find(m => m.Id == "standard") != null, "标准竞技场是通用图");
            Assert.IsTrue(brawl.Find(m => m.Id == "comprehensive") != null, "综合战场是通用图");
        }

        [Test]
        public void Map_SupportsMode_EmptyMeansUniversal()
        {
            var m = new MapDefinition { Id = "x" };
            Assert.IsTrue(m.SupportsMode("skirmish"), "Modes 为空 = 通用（旧 maps.json 缺字段行为不变）");
            Assert.IsTrue(m.SupportsMode(null));
            Assert.IsTrue(m.SupportsMode(""));

            var limited = new MapDefinition { Id = "y", Modes = "comprehensive, skirmish" };
            Assert.IsTrue(limited.SupportsMode("skirmish"), "允许空格（人工改 JSON 手抖容错）");
            Assert.IsTrue(limited.SupportsMode("COMPREHENSIVE"), "大小写不敏感");
            Assert.IsFalse(limited.SupportsMode("flick"));
        }

        [Test]
        public void Map_Parse_ModesFieldIsOptional()
        {
            // 带 modes
            var withModes = @"{""version"":1,""maps"":[
                {""id"":""m1"",""modes"":""comprehensive,skirmish"",""props"":[{""kind"":""cover"",""size"":[5,1.2,1]}]}]}";
            Assert.IsTrue(ExternalMapConfig.TryParse(withModes, out var maps, out var err),
                "合法 JSON 应解析成功: " + err);
            Assert.AreEqual("comprehensive,skirmish", maps[0].Modes);
            Assert.IsTrue(maps[0].SupportsMode("skirmish"));
            Assert.IsFalse(maps[0].SupportsMode("flick"));

            // 不带 modes（旧版 maps.json 兼容）：必须仍解析成功且为通用
            var legacy = @"{""version"":1,""maps"":[
                {""id"":""old"",""props"":[{""kind"":""cover"",""size"":[5,1.2,1]}]}]}";
            Assert.IsTrue(ExternalMapConfig.TryParse(legacy, out var old, out var err2),
                "旧 maps.json（无 modes 字段）必须照常解析: " + err2);
            Assert.AreEqual("", old[0].Modes);
            Assert.IsTrue(old[0].SupportsMode("skirmish"), "缺 modes = 通用：绝不整份作废");
        }

        // ---------- 工具：构造 AI 决策上下文 ----------

        private static EnemyContext Ctx(
            EnemyAiProfile profile,
            bool canSee = false,
            bool known = false,
            bool playerSeesMe = true,
            float distance = 15f,
            float hpRatio = 1f,
            bool hitRecently = false,
            bool reloading = false,
            bool grenadeReady = false,
            bool smokeReady = false,
            bool packNearby = false,
            float sinceReposition = 99f,
            float sinceEngaged = 0f)
        {
            return new EnemyContext
            {
                Profile = profile,
                CanSeePlayer = canSee,
                PlayerKnownRecently = known,
                PlayerSeesMe = playerSeesMe,
                Distance = distance,
                HpRatio = hpRatio,
                HitRecently = hitRecently,
                PlayerReloading = reloading,
                GrenadeReady = grenadeReady,
                SmokeReady = smokeReady,
                HasHealthPackNearby = packNearby,
                SinceRepositionSec = sinceReposition,
                SinceEngagedSec = sinceEngaged
            };
        }
    }
}
