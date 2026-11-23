using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Character
{
    /// <summary>
    /// FPSController 的姿态 / 乘车 / 攀爬 子系统（站-蹲-趴切换、上车载具带位、翻越可攀爬箱）。
    /// 由主文件 TickMovement 在移动帧里编排调用，字段与常量定义在主文件。
    /// </summary>
    public partial class FPSController
    {
        /// <summary>处理蹲/趴切换与平滑过渡：更新姿态、CharacterController 高度（center.y 沿用初始配置以保持接地基准；
        /// 姿态降低的视觉下沉由接地求解自动完成）、相机视点高度、移动速度倍率。</summary>
        private void UpdateStance(bool crouchPressed, bool pronePressed, float dt)
        {
            if (crouchPressed)
                _stance = (_stance == Stance.Crouch) ? Stance.Stand : Stance.Crouch;   // 蹲：Stand↔Crouch；趴下时按蹲回到 Crouch
            if (pronePressed)
                _stance = (_stance == Stance.Prone) ? Stance.Stand : Stance.Prone;     // 趴：Stand↔Prone

            float targetH, targetEye;
            switch (_stance)
            {
                case Stance.Crouch: targetH = _standHeight * CROUCH_HEIGHT_RATIO; targetEye = _standEyeY * CROUCH_HEIGHT_RATIO; _stanceSpeedMul = CROUCH_SPEED; break;
                case Stance.Prone:  targetH = _standHeight * PRONE_HEIGHT_RATIO;  targetEye = _standEyeY * PRONE_HEIGHT_RATIO;  _stanceSpeedMul = PRONE_SPEED;  break;
                default:            targetH = _standHeight;                       targetEye = _standEyeY;                       _stanceSpeedMul = 1f;          break;
            }

            // 平滑插值（指数趋近，帧率无关）
            float k = 1f - Mathf.Exp(-dt * 12f);
            if (_cc != null)
            {
                float prevH = _cc.height;
                // 2026-10-14：纯指数趋近有长尾——站↔蹲的 0.81m 差值在 60fps 下要约 45 帧
                // 才降到下方 1e-4 阈值以下，这 45 帧每帧都在写 height 并位移 transform，
                // 正是下面注释要避免的情形（isGrounded 反复丢失 → 重力累积 → 蹲/起瞬间轻微下沉抖动）。
                // 现取"指数与线性中更快到达目标的那个"：前期指数保证平滑，后期线性保证有限帧内真正到位；
                // 到位后 h == prevH，下方判据自然不再触发——写入帧数从 ~45 降到 ~14。
                float hExp = Mathf.Lerp(prevH, targetH, k);
                float hLin = Mathf.MoveTowards(prevH, targetH, STANCE_HEIGHT_SPEED * dt);
                float h = Mathf.Abs(targetH - hExp) < Mathf.Abs(targetH - hLin) ? hExp : hLin;
                // CharacterController 的胶囊必须满足 height >= 2*radius，否则 Unity 会内部夹取甚至产生抖动。
                // 趴姿比例 0.28×1.8 = 0.504 已低于 radius=0.3 的下限 0.6，故在此显式兜底（趴姿实际沉到 ~0.3m 视点）。
                h = Mathf.Max(h, _cc.radius * 2f);

                // 只在真正变化时写回：Unity 每次写 height/center 都会重建胶囊并丢掉缓存接触点，
                // 逐帧重写会让 isGrounded 反复丢失 -> 重力累积 -> 角色缓慢下沉甚至穿过地面。
                if (Mathf.Abs(h - prevH) > 1e-4f)
                {
                    _cc.height = h;
                    // 关键·保持脚底不动：本工程 center=0（原点在胶囊中心），故底部 = y - h/2。
                    // 高度变化 Δh 时必须把 Transform 同步移动 Δh/2，底部才既不会扎进地面也不会离地。
                    // 站起（Δh>0）若不抬高，胶囊底部会深入地面；而地面很薄时 Unity 解穿透会选
                    // "最近的出口"= 向下弹出，把角色弹到地面以下并永久坠落（"跑到地平线以下"的根因）。
                    float dy = (h - prevH) * 0.5f;
                    if (Mathf.Abs(dy) > 1e-5f)
                        transform.position += Vector3.up * dy;
                }
                // center.y 必须沿用初始配置，绝不可写成 h * 0.5f。
                // ServiceRegistration 创建 CharacterController 时未设 center（Unity 默认 (0,0,0)），
                // 即"原点在碰撞体中心"而非"原点在脚底"；写成 h*0.5f 会把整个角色压低 h/2，
                // 相机随之掉到地面 —— 那是"默认视角极低、像趴在地上"的根因。
                if (Mathf.Abs(_cc.center.y - _standCenterY) > 1e-4f)
                    _cc.center = new Vector3(_cc.center.x, _standCenterY, _cc.center.z);
            }
            _eyeCurrentY = Mathf.Lerp(_eyeCurrentY, targetEye, k);
            if (_cam != null)
            {
                var lp = _cam.transform.localPosition;
                _cam.transform.localPosition = new Vector3(lp.x, _eyeCurrentY, lp.z);
            }
        }

        /// <summary>乘车状态机（2026-10-12 上车坐车）：每帧由 TickMovement 调一次。
        /// ① 未乘车时遍历 <see cref="Rideables.All"/>，玩家若站到某载具顶 → 上车、快照位置、竖直速度归零；
        /// ② 已乘车时判定是否仍在车顶；玩家跳跃（_velocityY &gt; 0.5）→ 下车。
        /// 上车后只在"是否还在顶"这一步轻量检查；乘车期间 WASD 输入被屏蔽，载具本帧位移通过 ApplyRideAfterMove 接管。</summary>
        private void UpdateRide()
        {
            if (_cc == null) return;
            if (_rideVehicle == null)
            {
                IRideable best = null;
                // 2026-10-14：候选里应挑"最高的车顶"——真正把玩家托住的是脚下最贴近的那个面。
                // 旧实现取最低（bestTopY=MaxValue + 取更小），多车重叠时（卡车旁的小车、
                // 掩体边的载具）会选中旁边的矮车，玩家被拉到矮车顶并被错误载具带着走。
                float bestTopY = float.MinValue;
                var list = Rideables.All;
                for (int i = 0; i < list.Count; i++)
                {
                    var v = list[i];
                    // 静态类型是接口时 == 不会命中 UnityEngine.Object 的 null 重载：
                    // 已 Destroy 的载具（Unity 伪 null）会绕过判空，访问 IsRideable 即抛异常。
                    if (v is UnityEngine.Object unityObj && unityObj == null) continue;
                    if (v == null || !v.IsRideable) continue;
                    if (!v.IsPlayerOnTop(transform.position)) continue;
                    if (v.RideTopY > bestTopY) { bestTopY = v.RideTopY; best = v; }
                }
                if (best != null)
                {
                    _rideVehicle = best;
                    _rideLastVehiclePos = best.CurrentWorldPosition;
                    _velocityY = 0f;
                    GameDebugger.Event("Move", $"上车坐骑: topY={best.RideTopY:F2}");
                }
            }
            else
            {
                bool stillOnTop = _rideVehicle.IsPlayerOnTop(transform.position);
                bool jumped = _velocityY > 0.5f;
                if (!stillOnTop || jumped)
                {
                    GameDebugger.Event("Move", $"下车坐骑: stillOnTop={stillOnTop} jumped={jumped}");
                    _rideVehicle = null;
                }
            }
        }

        /// <summary>把载具本帧世界位移施加给玩家（乘车时由车带位）。
        /// 与 _cc.Move(inputDelta) 分离是为了"先应用玩家意图、再叠加车的位移"——两者都可正常写穿物理，
        /// CharacterController 在每一步 Move 中独立做碰撞扫掠，不会冲突。</summary>
        private void ApplyRideAfterMove()
        {
            if (_rideVehicle == null) return;
            var cur = _rideVehicle.CurrentWorldPosition;
            var vdelta = cur - _rideLastVehiclePos;
            vdelta.y = 0f;  // 载具沿地面行驶 Y 不变；重力由 _velocityY 单独走，不重复叠加
            if (vdelta.sqrMagnitude > 1e-8f) _cc.Move(vdelta);
            _rideLastVehiclePos = cur;
        }

        /// <summary>
        /// 攀爬可攀爬物（箱子）：在胸口高度沿移动方向做短射线，命中可攀爬物则翻上其顶面（mantle）。
        /// 仅"按跳跃 + 前进 + 站姿 + 落地"时触发（jump 为边沿，避免逐帧重复翻越），由 CharacterController 在顶面接管站立。
        /// </summary>
        private void TryClimb(Vector3 moveDir)
        {
            if (_cc == null) return;
            Vector3 origin = transform.position + Vector3.up * (_cc.height * 0.5f);
            int mask = LayerMask.GetMask("Environment");
            if (Physics.Raycast(origin, moveDir, out var hit, 1.4f, mask))
            {
                var prop = hit.collider.GetComponentInParent<IClimbable>();
                if (prop != null && prop.IsClimbable)
                {
                    float topY = prop.TopY;
                    // 仅当顶面高于当前脚、且不太高（≤2.4m）时翻越，避免翻上过高物体
                    float footY = transform.position.y - _cc.height * 0.5f;
                    if (topY > footY + 0.1f && topY <= footY + 2.4f)
                    {
                        // 2026-10-14 修复：transform.position 是胶囊**中心**（见上方 footY 的算法），
                        // 旧代码直接把中心放到"顶面 +0.05"，脚底实际落在 topY - 身高/2（约 -0.85m），
                        // 下半身埋进箱子 → 下一帧 CC 解穿透把玩家猛推（可见弹跳/瞬移）；
                        // 矮箱（topY < 0.9）还会被地板判定直接拉回原地，翻越彻底无效。
                        // 同时把后退方向按水平归一化：斜向移动时 moveDir 长度为 √2，后退量会变成 0.707m。
                        var backDir = moveDir;
                        backDir.y = 0f;
                        if (backDir.sqrMagnitude > 1e-6f) backDir.Normalize();
                        var standPos = hit.point - backDir * 0.5f;
                        standPos.y = topY + 0.05f + _cc.height * 0.5f;
                        transform.position = standPos;
                        _velocityY = 0f;
                        GameDebugger.Event("Move", $"翻上箱子: topY={topY:F2}");
                    }
                }
            }
        }
    }
}
