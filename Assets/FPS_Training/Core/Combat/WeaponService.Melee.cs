using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// WeaponService 的「近战（匕首）」部分（T7 第二刀拆出的 partial，行为不变）：
    /// 方向性劈砍 TryMeleeDir（八方向屏幕输入 → 水平挥砍世界方向）+ 三套动作轮转
    /// （划 / 砍 / 刺，末段为重击）+ 突进冲刺（受设置 MeleeDashEnabled 控制）+ 连击衔接窗口。
    ///
    /// 命中判定刻意用 SphereCastAll（0.2m 容差）并带两条防御过滤：
    ///  · 非 Target 层的 trigger 命中——Unity 对 trigger 的 SphereCast 不计算 point（恒为零向量），
    ///    一个非靶 trigger 挡在最前面就会劫持所有刀；
    ///  · point 为零的内部命中——射线起点卡在碰撞体内时返回零点 + 反向异常法线。
    /// 不过滤的表现是划痕画到世界原点（玩家在十几米外完全看不到）。
    /// 伤害仍在 Training 层按部位倍率 × 连击倍率结算，本文件只带 DamageMultiplier 出去。
    /// </summary>
    public partial class WeaponService
    {
        /// <summary>
        /// 近战攻击（匕首）：突进劈砍（Lunge Slash）。
        /// - 朝视线水平方向快速突进逼近目标（Lunge），缩短与靶的距离；
        /// - 沿视线短射线（MeleeRange 内）判定命中，掩体优先挡（与射击同一套遮挡语义）；
        /// - 连击：衔接窗口内连点累加段数，第 MeleeComboCount 段为重击（伤害 ×MeleeComboHeavyMultiplier）；
        /// - 每次挥砍进入 MeleeCooldownSec 冷却；冷却中调用直接忽略（避免一帧多段）。
        /// 注意：实际伤害（含部位倍率 × 连击倍率）由 TrainingSession 在 OnHit 里结算，这里只把
        /// DamageMultiplier（连击倍率）带在 HitResult 上。
        /// </summary>
        public bool TryMelee(out HitResult hit) => TryMeleeDir(out hit, Vector2.zero);

        /// <summary>
        /// 方向性近战劈砍：slashScreenDir 为屏幕空间八方向（y 向上，零向量=正前方）。
        /// 行为与 TryMelee 一致：连击 / 冷却 / 突进（按设置）/ 短射线命中（掩体优先），
        /// 仅把"突进方向"与"命中射线方向"改成挥砍方向（贴身肉搏时朝滑动方向攻击）。
        /// </summary>
        public bool TryMeleeDir(out HitResult hit, Vector2 slashScreenDir)
        {
            hit = default;
            if (_weapon == null || !_weapon.IsMelee)
            {
                return false;
            }
            if (_meleeCooldown > 0f)
            {
                return false;
            }
            var cam = _controller?.CameraTransform;
            if (cam == null)
            {
                GameDebugger.Error("Weapon", "TryMelee: CameraTransform=null，无法判定近战");
                return false;
            }

            // 挥砍屏幕空间方向：玩家传入非零（按 WASD）→ 按玩家；零向量 → 按段数选默认方向，
            // 实现匕首"3 套动作"：段 1 升段 → 斜右上划（屏幕 (1,1)）；段 2 升段 → 斜左上划（(-1,1)）；
            // 段 3 升段 → 刺（zero，让视觉走"扁黑点"分支，方向不再有意义）。
            // 注：_meleeComboStep 仍是"上一段的段数"——本函数 line 301-304 才会 +1 升段，
            // 所以这里读到的 0/1/2 对应"即将升到 1/2/3"。
            Vector2 effectiveDir = slashScreenDir;
            if (slashScreenDir.sqrMagnitude < 1e-6f)
            {
                effectiveDir = _meleeComboStep switch
                {
                    0 => new Vector2(1f, 1f),    // 即将升到 1 → 斜右上
                    1 => new Vector2(-1f, 1f),   // 即将升到 2 → 斜左上
                    _ => Vector2.zero            // 即将升到 3+ → 刺（方向由视觉层决定）
                };
            }

            // 挥砍世界方向（用于命中射线 + 突进）：投影到水平面，贴身肉搏朝滑动方向攻击
            Vector3 worldDir;
            if (effectiveDir.sqrMagnitude < 1e-6f)
                worldDir = cam.forward;
            else
            {
                var flatFwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
                var flatRight = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
                worldDir = (flatRight * effectiveDir.x + flatFwd * effectiveDir.y).normalized;
            }

            // 划痕世界方向（含 up 分量）：让"从下往上挥"的划痕在垂直墙面上真的斜上画。
            // 与 worldDir 的区别：worldDir 投影到水平面（给命中射线+突进用），slashWorld 保留
            // 屏幕空间 y → 相机 up 的分量（给视觉划痕用）。零向量退化为 cam.forward。
            Vector3 slashWorld;
            if (effectiveDir.sqrMagnitude < 1e-6f)
                slashWorld = cam.forward;
            else
                slashWorld = (cam.right * effectiveDir.x + cam.up * effectiveDir.y).normalized;

            // 连击推进：窗口内累加段数，到末段后循环回段 1，否则从第 1 段重新开始。
            // 2026-10-12 修复（[MeleeDbg] 日志定位）：取消冷却后点击间隔(~0.3s) < 窗口(0.6s)，
            // 旧逻辑 Mathf.Min(step+1, 3) 会把段数永远封顶在 3 → 之后每一刀都是"刺"（0.05m 黑点），
            // 用户看不到划痕，感知为"划线跟不上点击"。改为段 3 打完循环回段 1，
            // 三套动作轮着出：划(细长)→砍(短粗)→刺(黑点)→划→砍→刺…
            if (_meleeComboTimer > 0f)
                _meleeComboStep = _meleeComboStep >= _weapon.MeleeComboCount ? 1 : _meleeComboStep + 1;
            else
                _meleeComboStep = 1;
            _meleeComboTimer = _weapon.MeleeComboWindowSec;
            bool heavy = _meleeComboStep >= _weapon.MeleeComboCount;
            float comboMult = heavy ? _weapon.MeleeComboHeavyMultiplier : 1f;

            // 突进：朝挥砍方向快速逼近（被墙/靶由 CharacterController 自然停下）；
            // MeleeDashEnabled=false 时关闭位移，改为纯原地劈砍
            if (_controller != null && _meleeDashEnabled)
                _controller.Lunge(worldDir, _weapon.MeleeLungeDistance, _weapon.MeleeLungeSec);

            _audio?.PlayMelee();   // 挥砍音（与开火/命中区分）

            int mask = 0;
            int tl = LayerMask.NameToLayer("Target");
            int el = LayerMask.NameToLayer("Environment");
            if (tl >= 0) mask |= 1 << tl;
            if (el >= 0) mask |= 1 << el;

            var origin = cam.position + worldDir * 0.3f;
            // 2026-10-12 修复：物理命中改用 SphereCastAll（球半径 0.2m 容差）+ 方向跟玩家视线（cam.forward），
            // 解决"水平射线在玩家俯视时从靶体上方飞过 → 命中环境层（墙/树）→ isTarget=false → OnHit 不触发"的问题。
            // 射线方向 = cam.forward（含 up/down 跟随玩家俯仰）—— 玩家瞄哪打哪。
            // 突进仍用 worldDir（水平方向）—— 突进不希望飞起来。
            // 起点仍 = cam.position + worldDir * 0.3f（沿挥砍水平方向 0.3m，贴近玩家身体）。
            // 注意：不传 QueryTriggerInteraction.Ignore —— 与 ShootingService.Cast 一致，
            // 这样靶体若为 trigger 碰撞体也能被近战命中（否则近战永远打不中）。
            var hits = Physics.SphereCastAll(origin, 0.2f, cam.forward, _weapon.MeleeRange, mask);
            RaycastHit best = default;
            bool found = false;
            foreach (var h in hits)
            {
                // 2026-10-12 修复（[MeleeDbg] 日志定位）：日志显示大量命中 blocker=Cube 且
                // hit.point=(0,0,0) → 划痕/刺点画到世界原点（玩家在 12m 外，完全看不到）。
                // 根因：Unity 对 trigger 碰撞体的 SphereCast 命中不计算 point（恒为零向量），
                // 某个非靶体 trigger（如包围玩家的范围检测器）挡在最近处劫持了所有刀。
                // 修复：跳过"是 trigger 且不是 Target 层"的命中（靶体 trigger 仍允许命中，
                // 保持注释所述"靶体若为 trigger 也能被打中"的语义）。
                bool isTriggerNonTarget = h.collider != null && h.collider.isTrigger
                                          && h.collider.gameObject.layer != tl;
                if (isTriggerNonTarget) continue;
                // 2026-10-12 修复（[MeleeDbg] 日志定位第二轮）：日志显示 point=(0,0,0) 的命中
                // 来自一个包住视点的实体 BoxCollider（非 trigger，上一轮 trigger 过滤没拦住）——
                // SphereCast 起点在碰撞体内部时 Unity 返回零点 + 反向异常法线，
                // 后果：划痕画到世界原点（看不见）或段 1 因"方向与法线平行"被滤。
                // 防御：跳过 point 为零的"内部命中"，让刀落到后面真实表面。
                bool internalHit = h.point.sqrMagnitude < 1e-8f;
                if (internalHit) continue;
                if (!found || h.distance < best.distance) { best = h; found = true; }
            }

            // 2026-10-12：玩家原话"匕首攻击取消冷却"——把 0.05s floor 改成 0f，
            // 让 MeleeCooldownSec=0 时真正无冷却（之前 max(0.05, 0)=0.05 永远有 0.05s 间隔）。
            // 安全前提：IsMeleePressed 用 GetMouseButtonDown 边沿触发，一次物理点击只产生一帧 true，
            // 不会"按住右键连发"。冷却中检查 `if (_meleeCooldown > 0f) return false;` (line 287)
            // 在 cooldown=0 时自然放行，不需要改。
            _meleeCooldown = Mathf.Max(0f, _weapon.MeleeCooldownSec);

            if (!found)
            {
                hit = new HitResult { IsHit = false, HitPoint = origin + worldDir * _weapon.MeleeRange };
                OnMiss?.Invoke();   // 挥空也算一次挥击尝试（计入命中率分母）
                // 2026-10-12 挥空反馈（用户选 C 方案）：视线末端画淡色空中刀痕（0.2s 淡出）。
                // 刀痕中心沿 cam.forward（玩家瞄哪画哪，比 worldDir 水平投影更符合瞄准直觉）。
                OnMeleeSwingMiss?.Invoke(origin + cam.forward * _weapon.MeleeRange, cam.forward, slashWorld);
                GameDebugger.Event("Melee", $"挥空 段{_meleeComboStep}{(heavy ? "(重击)" : "")} 范围={_weapon.MeleeRange:F2}m dir=({slashScreenDir.x:F1},{slashScreenDir.y:F1})");
                return true;
            }
            bool isTarget = tl >= 0 && best.collider.gameObject.layer == tl;
            hit = new HitResult
            {
                IsHit = isTarget,
                HitPoint = best.point,
                HitNormal = best.normal,
                Target = isTarget ? best.collider.gameObject : null,
                Distance = best.distance,
                WasBlocked = !isTarget,
                Blocker = isTarget ? null : best.collider.gameObject,
                DamageMultiplier = comboMult   // 连击重击倍率（枪械路径恒为 0→视为 1）
            };
            if (isTarget)
            {
                _audio?.PlayHit();
                OnHit?.Invoke(hit);
            }
            else OnMiss?.Invoke();
            // 2026-10-12：近战命中任意物体（含靶体/墙/树/掩体）—— 触发视觉划痕线事件
            // 挥空（!found 分支）不触发。订阅方按 hit.IsHit 自行决定是否绘制。
            // 传 slashWorld（含 up）给划痕方向，传 heavy 让订阅方按段数选"划痕/刺点"两种视觉，
            // 传 comboIndex=刚命中的段（1/2/3）让订阅方按段数选不同尺寸的划痕（细长/短粗/刺点），
            // 让"3 套动作"的视觉明显区分。
            OnMeleeImpact?.Invoke(hit, slashWorld, heavy, _meleeComboStep);
            GameDebugger.Event("Melee", $"{(isTarget ? "命中" : "被挡")} 段{_meleeComboStep}{(heavy ? "(重击 x" + _weapon.MeleeComboHeavyMultiplier + ")" : "")} target={(hit.Target != null ? hit.Target.name : "-")} dist={best.distance:F2}m dir=({slashScreenDir.x:F1},{slashScreenDir.y:F1})");
            return true;
        }
    }
}
