using System.Collections.Generic;
using FPS_Training.Boot;
using FPS_Training.Core.Character;
using FPS_Training.Debugging;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using FPS_Training.UI;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// FrameworkSmokeTest 的用例集（T4 大文件拆分，2026-10-21）。
    ///
    /// 从主文件 RunAllTests() 中整体搬出三组用例：
    ///  · 武器 · 弹药 · 背包（2026-10-10 新增）
    ///  · 身法闭环 P1~P4 与物理同步条件化（2026-10-10 新增）
    ///  · UI 功能验证
    /// 纯搬家：执行顺序与判据一律不变（RunAllTests 在原位置调用本方法）。
    ///
    /// 可行性依据：RunAllTests 内各 Test(...) 块**没有共享局部变量**，
    /// 每个块都自己向 _bootstrap 取服务，故整段提取成方法无需任何参数传递。
    /// </summary>
    public partial class FrameworkSmokeTest
    {
        /// <summary>武器 · 弹药 · 背包 / 身法闭环 P1~P4 / UI 功能验证 三组用例。</summary>
        private void RunCombatAndMovementTests()
        {
            // ===== 武器 · 弹药 · 背包（2026-10-10 新增）=====
            // 说明：以下用例只依赖服务层与数据层，不依赖真机手感；Burst 连发节奏与移动靶边界
            // 需真机走查。

            Test("武器: 开火消耗弹匣（开火后弹匣 -1）", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.Equip(WeaponCatalog.Get("pistol"));
                var magSize = weapon.CurrentWeapon.MagSize;
                weapon.SetFiring(false);
                weapon.SetFiring(true);
                var ammoBefore = weapon.AmmoInMag;
                var fired = weapon.TryFire(out _);
                // 仅校验"开火精确消耗一发"；弹匣余量可能与前序用例的记忆态有关
                // （切枪不自动补满是既有行为），故用相对差值而非假定满匣。
                var pass = fired && weapon.AmmoInMag == ammoBefore - 1 && magSize > 0;
                weapon.SetFiring(false);
                return pass;
            });

            Test("武器: 换弹从备弹扣除（弹匣补满、备弹 -N）", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.SetAmmoPolicy(0.2f, 250, 50);
                weapon.RefillReserves();
                weapon.Equip(WeaponCatalog.Get("rifle"));
                var magSize = weapon.CurrentWeapon.MagSize;
                var reserveBefore = weapon.ReserveAmmo;
                // 打一发制造"弹匣不满"，再换弹
                weapon.SetFiring(false);
                weapon.SetFiring(true);
                weapon.TryFire(out _);
                weapon.SetFiring(false);
                weapon.Reload();
                for (int i = 0; i < 10; i++) weapon.Tick(0.05f);   // 0.5s > 0.2s 换弹时长
                return weapon.AmmoInMag == magSize && weapon.ReserveAmmo == reserveBefore - 1;
            });

            Test("武器: 备弹为 0 时拒绝换弹（只能切枪或用匕首）", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.SetAmmoPolicy(0.2f, 0, 0);
                weapon.RefillReserves();
                weapon.Equip(WeaponCatalog.Get("pistol"));
                weapon.SetFiring(false);
                weapon.SetFiring(true);
                weapon.TryFire(out _);
                weapon.SetFiring(false);
                weapon.Reload();
                var reloading = weapon.IsReloading;
                // 还原策略，避免污染后续用例
                weapon.SetAmmoPolicy(5f, 250, 50);
                return !reloading && weapon.ReserveAmmo == 0;
            });

            Test("武器: 换弹时长受设置控制（设置值内未完成时仍在换弹）", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.SetAmmoPolicy(1.0f, 250, 50);
                weapon.RefillReserves();
                weapon.Equip(WeaponCatalog.Get("pistol"));
                weapon.SetFiring(false);
                weapon.SetFiring(true);
                weapon.TryFire(out _);
                weapon.SetFiring(false);
                weapon.Reload();
                weapon.Tick(0.3f);                    // 未到 1.0s
                var during = weapon.IsReloading;
                weapon.Tick(0.9f);                    // 累计 1.2s > 1.0s
                var after = !weapon.IsReloading && weapon.AmmoInMag == weapon.CurrentWeapon.MagSize;
                weapon.SetAmmoPolicy(5f, 250, 50);
                return during && after;
            });

            Test("武器: 换弹中开火/切枪会打断且不补弹", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.SetAmmoPolicy(2f, 250, 50);
                weapon.RefillReserves();
                weapon.Equip(WeaponCatalog.Get("pistol"));
                weapon.SetFiring(false);
                weapon.SetFiring(true);
                weapon.TryFire(out _);
                weapon.SetFiring(false);
                weapon.Reload();
                var ammoWhenReloading = weapon.AmmoInMag;
                weapon.CancelReload();
                var pass = !weapon.IsReloading && weapon.AmmoInMag == ammoWhenReloading;
                weapon.SetAmmoPolicy(5f, 250, 50);
                return pass;
            });

            Test("武器: 换弹设置（默认 1 秒 / 钳到 0.2~5 秒 / 自动换弹默认开）", () =>
            {
                // 2026-10-15 二次调整：换弹时长范围 0.2~5 秒（默认 1 秒），并新增自动换弹开关（默认开）。
                // 旧存档里 0（按武器自带）与 >5 的值会被 Sanitize 收进新区间，避免"设置显示 0 秒"。
                var s = new GameSettings();
                bool defaults = Mathf.Approximately(s.ReloadSecOverride, 1f) && s.AutoReload;
                s.ReloadSecOverride = 9f;
                s.Sanitize();
                bool clampedHigh = Mathf.Approximately(s.ReloadSecOverride, 5f);
                s.ReloadSecOverride = 0f;      // 旧语义"按武器自带"，现已不允许
                s.Sanitize();
                bool clampedLow = Mathf.Approximately(s.ReloadSecOverride, 0.2f);
                // 自动换弹开关可下发（关闭后打空不自动换弹，只能手动按换弹键）
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.SetAutoReload(false);
                weapon.SetAutoReload(true);    // 还原，避免污染后续用例
                return defaults && clampedHigh && clampedLow;
            });

            Test("武器: 发射模式差异化（步枪三连发 / 手枪半自动 / 冲锋枪全自动）", () =>
            {
                var rifle = WeaponCatalog.Get("rifle");
                var pistol = WeaponCatalog.Get("pistol");
                var smg = WeaponCatalog.Get("smg");
                return rifle != null && rifle.Mode == FiringMode.Burst && rifle.BurstCount == 3
                    && pistol != null && pistol.Mode == FiringMode.Semi
                    && smg != null && smg.Mode == FiringMode.Auto;
            });

            Test("配装: 槽位为 2 长枪 + 1 手枪 + 1 匕首，非法 id 会被净化", () =>
            {
                var loadout = LoadoutConfig.Default;
                var slots = loadout.Slots();
                bool shape = slots.Length == 4
                    && WeaponCatalog.IsLongGun(slots[0])
                    && WeaponCatalog.IsLongGun(slots[1])
                    && slots[2] != null && slots[2].Category == WeaponCategory.Pistol
                    && slots[3] != null && slots[3].IsMelee;
                var bad = new LoadoutConfig { PrimaryId = "knife", SecondaryId = "pistol" };
                bad.Sanitize();
                bool sanitized = bad.PrimaryId == "rifle" && bad.SecondaryId == "smg";
                return shape && sanitized;
            });

            Test("匕首: 近战武器无弹匣且可发起近战（不抛异常）", () =>
            {
                var weapon = _bootstrap.GetService<IWeaponService>();
                weapon.Equip(WeaponCatalog.Get("knife"));
                bool melee = weapon.CurrentWeapon != null && weapon.CurrentWeapon.IsMelee
                    && weapon.CurrentWeapon.MagSize == 0;
                bool noThrow;
                try { weapon.TryMelee(out _); noThrow = true; }
                catch { noThrow = false; }
                return melee && noThrow;
            });

            Test("匕首: 突进劈砍命中可造成伤害（端到端，不发射子弹）", () =>
            {
                var spawner = _bootstrap.GetService<ITargetSpawner>();
                var session = _bootstrap.GetService<ITrainingSession>();
                var weapon = _bootstrap.GetService<IWeaponService>();
                var controller = _bootstrap.GetService<IFPSController>();
                var mode = _bootstrap.GetService<StaticTargetMode>();
                try
                {
                    session.Start(mode, TrainingModeConfig.Default);
                    spawner.DespawnAll();
                    var target = spawner.SpawnNext();
                    if (target == null) return false;
                    // 放在玩家正前方 1.5m（近战射程 2.5m 内），几何对齐与"真实开火"用例一致
                    // （eye.y == target.y，确保相机水平射线必穿靶体；仅距离按近战射程缩短）。
                    var eye = new Vector3(0f, 2.5f, 0f);
                    var targetPos = eye + new Vector3(0f, 0f, 1.5f);
                    target.Spawn(targetPos, 1.2f, 0f);
                    var aimDir = targetPos - eye; aimDir.y = 0f;
                    if (aimDir.sqrMagnitude < 1e-6f) aimDir = Vector3.forward;
                    controller.Teleport(eye, Quaternion.LookRotation(aimDir.normalized, Vector3.up));
                    weapon.Equip(WeaponCatalog.Get("knife"));
                    float hpBefore = target.Health;
                    weapon.TryMelee(out var hit);
                    bool dealt = hit.IsHit && target.Health < hpBefore;
                    if (!dealt)
                        Debug.LogWarning($"[SmokeTest][近战诊断] IsHit={hit.IsHit} hpBefore={hpBefore} hpAfter={target.Health} dist={hit.Distance:F2}");
                    return dealt;
                }
                finally { weapon.SetFiring(false); session.End(); spawner.DespawnAll(); }
            });

            // ===== 身法闭环 P1~P4 与物理同步条件化（2026-10-10 新增）=====
            // 说明：姿态/扩散/同步条件化均可经已注册服务断言，不依赖真机手感；
            // Burst 连发节奏受 UnityEngine.Time.time 耦合，无法在同帧内确定性计数，仍留待真机走查。

            Test("身法 P1: 站↔蹲↔趴 姿态双向切换", () =>
            {
                var ctrl = _bootstrap.GetService<IFPSController>();
                var root = ctrl.CameraTransform.root;
                var savedPos = root.position;
                var savedRot = root.rotation;
                try
                {
                    bool ok = true;
                    ForceStance(ctrl, Stance.Stand);
                    ok &= ctrl.CurrentStance == Stance.Stand;
                    ForceStance(ctrl, Stance.Crouch);
                    ok &= ctrl.CurrentStance == Stance.Crouch;
                    ForceStance(ctrl, Stance.Stand);
                    ok &= ctrl.CurrentStance == Stance.Stand;
                    ForceStance(ctrl, Stance.Prone);
                    ok &= ctrl.CurrentStance == Stance.Prone;
                    ForceStance(ctrl, Stance.Stand);
                    ok &= ctrl.CurrentStance == Stance.Stand;
                    return ok;
                }
                finally
                {
                    ForceStance(ctrl, Stance.Stand);
                    ctrl.Teleport(savedPos, savedRot);
                }
            });

            // 2026-10-14 口径更新：EffectiveSpreadDeg 已与 ComputeDirection 对齐——
            // 呼吸抖动（SwayAmplitudeDeg）是**与姿态无关的常量基数**（实际弹道里它也只乘倍镜系数、
            // 不乘姿态倍率），只有"随机抖动"部分按 站1.0 / 蹲0.7 / 趴0.45 缩放。
            // 旧断言要求整体严格成 0.7/0.45，描述的是"三项都乘姿态倍率"的旧（错误）口径，
            // 故改为：先扣掉 sway 基数，再验证抖动部分的姿态倍率。
            Test("身法 P4: 蹲/趴使武器扩散降低（抖动部分 站1.0 / 蹲0.7 / 趴0.45）", () =>
            {
                var ctrl = _bootstrap.GetService<IFPSController>();
                var weapon = _bootstrap.GetService<IWeaponService>();
                var root = ctrl.CameraTransform.root;
                var savedPos = root.position;
                var savedRot = root.rotation;
                try
                {
                    ForceStance(ctrl, Stance.Stand);
                    weapon.Equip(WeaponCatalog.Get("pistol"));
                    float sway = weapon.CurrentWeapon.SwayAmplitudeDeg;   // 姿态无关的基数
                    float stand = weapon.EffectiveSpreadDeg;
                    ForceStance(ctrl, Stance.Crouch);
                    float crouch = weapon.EffectiveSpreadDeg;
                    ForceStance(ctrl, Stance.Prone);
                    float prone = weapon.EffectiveSpreadDeg;
                    float jitterStand = stand - sway;                     // 站姿的随机抖动部分
                    return stand > crouch && crouch > prone
                        && Mathf.Abs((crouch - sway) - jitterStand * 0.7f) < 1e-3f
                        && Mathf.Abs((prone - sway) - jitterStand * 0.45f) < 1e-3f;
                }
                finally
                {
                    ForceStance(ctrl, Stance.Stand);
                    ctrl.Teleport(savedPos, savedRot);
                }
            });

            Test("性能 P2: 无移动靶时 Cast 不触发全量物理同步", () =>
            {
                var shooting = _bootstrap.GetService<IShootingService>();
                ShootingService.TargetsMovedThisFrame = false;
                shooting.Cast(Vector3.zero, Vector3.forward);
                return !ShootingService.TargetsMovedThisFrame;   // 静态靶：不应同步，标记保持 false
            });

            Test("性能 P2: 有移动靶位移时 Cast 会消费同步标记", () =>
            {
                var shooting = _bootstrap.GetService<IShootingService>();
                ShootingService.TargetsMovedThisFrame = true;    // 模拟移动靶本帧改过 transform
                shooting.Cast(Vector3.zero, Vector3.forward);
                return !ShootingService.TargetsMovedThisFrame;   // Cast 同步后应把标记复位
            });

            // UI 功能验证
            Test("UI: 主菜单默认可见", () => _bootstrap.GetService<FPS_Training.UI.Views.IMainMenuView>().IsVisible);
            Test("UI: 自测视图免责声明非空", () =>
            {
                var svc = _bootstrap.GetService<ISelfAssessmentService>();
                return !string.IsNullOrEmpty(svc.Disclaimer);
            });
        }
    }
}
