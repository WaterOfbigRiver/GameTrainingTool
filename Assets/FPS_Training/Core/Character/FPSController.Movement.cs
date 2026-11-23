using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Character
{
    /// <summary>
    /// FPSController 的每帧移动主循环（TickMovement）：视角累加、姿态/奔跑/滑铲编排、
    /// 重力跳跃、位移合成、乘车叠加、硬地板兜底、实际水平速度回采与诊断。
    /// 字段与常量定义在主文件，姿态/乘车/攀爬子过程在 FPSController.Stance.cs。
    /// </summary>
    public partial class FPSController
    {
        /// <summary>
        /// 每帧移动更新（由外部驱动）。jump 为当前帧是否按下跳跃键（边沿触发）。
        /// </summary>
        public void TickMovement(Vector2 moveAxis, Vector2 lookDelta, bool jump, bool crouchPressed, bool pronePressed, bool sprintHeld)
        {
            // 视角旋转：yaw 累加鼠标X（右转）；pitch 对鼠标Y取负累加（Unity 鼠标Y上移为正，
            // Euler(-x) 使 forward 上抬，故 _pitch 为负=抬头，"上移→抬头"）。
            // 相机在 CameraRig 下不翻转，玩家 GO forward == 相机视线方向，直接以 _pitch 作 Euler X。
            float yawBefore = _yaw, pitchBefore = _pitch;
            _yaw += lookDelta.x;
            _pitch -= lookDelta.y;
            float pitchUnclamped = _pitch;
            _pitch = Mathf.Clamp(_pitch, -PITCH_LIMIT_UP, PITCH_LIMIT_DOWN);
            bool atLimit = !Mathf.Approximately(pitchUnclamped, _pitch);
            // 只在"刚顶到限位"的那一帧提示一次：顶住后玩家继续推鼠标会每帧都触发，
            // 逐帧 Warn 会把 Console 刷成一片黄（旧实现的"一堆警告"来源之一）。
            if (atLimit && !_pitchAtLimit)
                GameDebugger.Event("Move", $"pitch 到达限位: {pitchUnclamped:F2} -> {_pitch:F2}（抬头 {-PITCH_LIMIT_UP}° / 低头 {PITCH_LIMIT_DOWN}°，鼠标 Y={lookDelta.y:F3}）；持续顶住不再逐帧提示");
            _pitchAtLimit = atLimit;
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);

            // 滑铲（Slide）触发判定需基于"切换前"的姿态，故先快照；随后 UpdateStance 会立即同步枚举。
            Stance preStance = _stance;

            // 姿态（站/蹲/趴）切换与平滑过渡（相机高度/CharacterController 高度/速度倍率）
            UpdateStance(crouchPressed, pronePressed, UnityEngine.Time.deltaTime);

            // 奔跑（Sprint）：仅站姿 + 按前进(W) + 按住冲刺键时加速；蹲/趴时自动无效（与 PUBG 一致）。
            bool sprinting = sprintHeld && _stance == Stance.Stand && moveAxis.y > 0.1f;
            _sprintSpeedMul = sprinting ? SPRINT_SPEED : 1f;

            // 移动：仅取水平分量，忽略俯仰角 —— 抬头/低头按 W 仍在地面平移，与真实 FPS 一致。
            // 前后方向 = 相机视线方向的水平投影。Unity 相机视线方向 = cam.transform.forward(+Z)，
            // 直接用 camFwd 即"W 朝视线前进"。（2026-10-09 更正：此前基于"相机看本地 -Z"的误解
            // 取 -camFwd，与 Ry(180) 翻转叠加后 W/S 实际反向。）
            if (_cc != null)
            {
                // 2026-10-12 乘车状态机入口：先在本帧 Move 之前确定"在不在某辆车上"——决定下面是否屏蔽水平输入。
                UpdateRide();

                var camFwd = _cam != null ? _cam.transform.forward : transform.forward;
                Vector3 fwd = camFwd;
                bool degenerate = fwd.y < -0.9999f || fwd.y > 0.9999f;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward; // 正上/正下看时退化保护
                fwd.Normalize();

                Vector3 right = _cam != null ? _cam.transform.right : transform.right;
                right.y = 0f;
                right.Normalize();

                var move = right * moveAxis.x + fwd * moveAxis.y;
                // 2026-10-14 修复：right/fwd 是单位正交向量，合成后斜向（W+D）长度为 √2，
                // 斜向移动会比正向快 41%（斜向滑铲初速同样偏大）。保持方向不变、只压长度。
                if (move.sqrMagnitude > 1f) move.Normalize();

                // 乘车中：屏蔽 WASD / 滑铲的 XZ 输入，由 ApplyRideAfterMove 把载具本帧位移接管。
                // Y 轴（重力/跳跃）继续走原本路径，下车时 vY 顺势把玩家抛出。
                if (_rideVehicle != null)
                {
                    move = Vector3.zero;
                    if (_slideTime > 0f) { _slideTime = 0f; _slideVel = Vector3.zero; }
                }

                // 滑铲（Slide）：站姿移动中按下蹲触发 —— 记录水平突进初速，并落入蹲姿（UpdateStance 已处理）。
                // 松开蹲（站起）或跳跃会立即结束滑铲，避免"站着装滑"。
                if (_slideTime > 0f && _stance != Stance.Crouch)
                {
                    _slideTime = 0f;
                    _slideVel = Vector3.zero;
                }
                if (crouchPressed && preStance == Stance.Stand && move.sqrMagnitude > 1e-6f && _slideTime <= 0f)
                {
                    // 2026-10-14 修复：初速必须按"触发前"的状态算。
                    // ① UpdateStance 已把 _stance 置为 Crouch，_stanceSpeedMul 变成 0.5；
                    // ② 上方 sprinting 判定要求 _stance == Stand，滑铲帧恒为 false，_sprintSpeedMul 恒为 1。
                    // 两者叠加使初速只有走路的 1.1 倍，且 0.6s 内衰减到 9% —— 按"突进"反而比走路慢。
                    // 现按 preStance（=Stand）重算冲刺倍率，并不再乘蹲姿倍率。
                    float slideSprintMul = (sprintHeld && preStance == Stance.Stand && moveAxis.y > 0.1f) ? SPRINT_SPEED : 1f;
                    _slideVel = move * (_moveSpeed * slideSprintMul * SLIDE_SPEED_MUL);
                    _slideTime = SLIDE_DURATION;
                    GameDebugger.Event("Move", $"滑铲触发: 初速={_slideVel.magnitude:F2} 方向={GameDebugger.Fmt(_slideVel)} stance->Crouch");
                }

                // 标准 FPS 重力 + 跳跃：靠 _cc.isGrounded 判定落地，地面碰撞体已就位。
                bool groundedBefore = _cc.isGrounded;
                if (_cc.isGrounded && _velocityY < 0f) _velocityY = -2f; // 轻微下压，避免悬空抖动
                if (jump)
                {
                    if (_stance != Stance.Stand) _stance = Stance.Stand;   // 蹲/趴时起跳先回站姿（与 PUBG 一致）
                    if (_cc.isGrounded)
                    {
                        GameDebugger.Event("Move", $"起跳: velocityY {_velocityY:F2}->{JUMP_SPEED:F2} stance->Stand");
                        _velocityY = JUMP_SPEED;
                    }
                    else
                        GameDebugger.Trace("Move", "跳跃键按下但 isGrounded=false（空中按跳跃，忽略）", true);
                }

                // 攀爬箱子（可攀爬物）：站姿 + 前进中 + 按跳跃，贴着箱子则翻上顶面（mantle）。
                // 普通跳跃初速仅够 ~1m，1.4m 高的箱子跳不上，故用此翻越；命中后直接落到顶面由 CC 接管。
                if (jump && _stance == Stance.Stand && _cc.isGrounded && move.sqrMagnitude > 1e-4f)
                    TryClimb(move);

                _velocityY -= GRAVITY * UnityEngine.Time.deltaTime;

                // 位移合成：基础步行输入 + 滑铲突进（指数衰减）；滑铲期间转向输入被削弱，主要吃动量。
                Vector3 delta = Vector3.zero;
                var inputSpeed = _moveSpeed * _stanceSpeedMul * _sprintSpeedMul;
                Vector3 inputDelta = move * (inputSpeed * UnityEngine.Time.deltaTime);
                if (_slideTime > 0f)
                {
                    Vector3 slideStep = _slideVel * UnityEngine.Time.deltaTime;
                    _slideVel *= Mathf.Exp(-SLIDE_DRAG * UnityEngine.Time.deltaTime);
                    _slideTime -= UnityEngine.Time.deltaTime;
                    delta = inputDelta * SLIDE_STEER + slideStep;
                }
                else
                {
                    delta = inputDelta;
                }
                delta.y = _velocityY * UnityEngine.Time.deltaTime;

                // 近战突进：在移动位移上叠加一次水平逼近（遇墙/靶由 CharacterController 自然停下）
                if (_lungeRemaining > 0f)
                {
                    float step = _lungeSpeed * UnityEngine.Time.deltaTime;
                    if (step > _lungeRemaining) step = _lungeRemaining;
                    delta += _lungeDir * step;
                    _lungeRemaining -= step;
                }

                Vector3 posBefore = transform.position;
                var collisionFlags = _cc.Move(delta);
                Vector3 posAfter = transform.position;

                // 2026-10-12 乘车：把载具本帧世界位移叠加给玩家（车本帧动了多少，玩家跟着动多少）。
                // 必须在 _cc.Move(delta) 之后：玩家意图已落地、车本帧位置已更新，现在用"当前 - 快照"做差。
                ApplyRideAfterMove();
                posAfter = transform.position;  // 同步刷新（车可能又挪了玩家）

                // ===== 平地硬地板（治本）=====
                // 本作地面是 y=0 的水平大平面（2000×2000、无坑洞），角色的脚底本就不该低于地面。
                // CharacterController 的已知局限：一旦胶囊与实体碰撞体重叠（出生/姿态切换/地面后建
                // 等造成初始穿透），后续 sweep 不再报碰撞，角色会一路穿下去再也解不出。
                // 因此在这里直接把脚底夹到地面：bottom = y + center.y - h/2 >= 0  =>  y >= h/2 - center.y。
                // 跳跃时 y 高于该值不受影响，落地正好停在地面，任何原因的下坠都会被夹住。
                float floorY = _cc != null ? _cc.height * 0.5f - _cc.center.y : _standHeight * 0.5f;
                if (posAfter.y < floorY)
                {
                    posAfter = new Vector3(posAfter.x, floorY, posAfter.z);
                    transform.position = posAfter;
                    if (_velocityY < 0f) _velocityY = 0f;
                }

                // 坠落兜底（保险 + 诊断）：理论上硬地板已不可能让 y < -2，若仍出现说明有更深层问题，
                // 这里保留完整现场信息（接地状态/竖直速度/胶囊/脚下探测）便于一次性定位。
                if (posAfter.y < -2f)
                {
                    var safe = new Vector3(posAfter.x, _standHeight * 0.5f + 0.05f, posAfter.z);
                    // 诊断：向下打射线，区分"脚下没有可站立碰撞体（地面缺失/层不参与碰撞）"与
                    // "地面存在但已穿透且解不出"。同时打印胶囊与接地状态，一次定位根因。
                    RaycastHit gh;
                    bool groundHit = Physics.Raycast(new Vector3(posAfter.x, posAfter.y + 1f, posAfter.z), Vector3.down, out gh, 50f);
                    string groundInfo = groundHit
                        ? $"命中 {gh.collider.name} layer={LayerMask.LayerToName(gh.collider.gameObject.layer)} 表面y={gh.point.y:F2} 距离={gh.distance:F2}"
                        : "无命中（向下 50m 内没有任何碰撞体）";
                    GameDebugger.Error("Move",
                        $"角色坠落到地面以下 y={posAfter.y:F2}（地面顶面 y=0），已拉回 y={safe.y:F2}，水平位置保持不变 | "
                        + $"isGrounded={_cc.isGrounded} vY={_velocityY:F2} stance={_stance} ccH={_cc.height:F2} ccCenter={GameDebugger.Fmt(_cc.center)} | "
                        + $"脚下探测: {groundInfo}");
                    transform.position = safe;
                    posAfter = safe;
                    _velocityY = 0f;
                }

                // 实际水平速度（用于攻击型靶命中率）：取本帧真实位移，撞墙/被挡时自然为 0，
                // 指数平滑避免单帧抖动（急停/起步的瞬时尖刺）。
                var frameDelta = posAfter - posBefore;
                frameDelta.y = 0f;
                float dt = UnityEngine.Time.deltaTime;
                float instant = dt > 1e-5f ? frameDelta.magnitude / dt : 0f;
                _horizontalSpeed = Mathf.Lerp(_horizontalSpeed, instant, 1f - Mathf.Exp(-dt * 10f));
                // 同帧顺手取出向量（M1 镜像靶）：与上面的标量同源，撞墙/被挡时同样自然为 0。
                _horizontalVel = dt > 1e-5f ? frameDelta / dt : Vector3.zero;

                // ===== "想动却没动" 诊断（WASD/方向键按了没反应的主入口）=====
                // 判据：本帧有移动输入，但水平实际位移≈0。常见原因有三类，日志里一次给全：
                //  ① 撞到环境物/掩体（CollisionFlags 含 Sides）——走位被挡，不是输入问题；
                //  ② 流程层没调 TickMovement（暂停/结算中）——由 TrainingLoopController 另行提示；
                //  ③ 胶囊未接地/穿透地面或 Move 被禁用 —— 看 grounded/ccEnabled。
                if (move.sqrMagnitude > 1e-6f && frameDelta.sqrMagnitude < 1e-6f)
                {
                    _stallFrames++;
                    if (_stallFrames == STALL_WARN_FRAMES)
                        GameDebugger.Warn("Move",
                            $"连续 {_stallFrames} 帧「有移动输入但无水平位移」| moveAxis={GameDebugger.Fmt(moveAxis)} wishMove={GameDebugger.Fmt(move)} 期望速度={inputSpeed:F2}m/s | "
                            + $"CollisionFlags={collisionFlags}{(collisionFlags == CollisionFlags.None ? "（未发生任何碰撞：非撞墙）" : "")} | "
                            + $"grounded={_cc.isGrounded} ccEnabled={_cc.enabled} vY={_velocityY:F2} stance={_stance} pos={GameDebugger.Fmt(posAfter)} | "
                            + "判读: Sides=撞到掩体/墙（走位被挡，非输入故障）；None+未接地=胶囊卡住/穿透；None+已接地=流程层未推进（见同帧 [Game] paused）");
                }
                else
                {
                    _stallFrames = 0;
                }

                // 逐帧移动链路：输入轴/视角增量 -> 角度 -> 基向量 -> 位移 -> 实际位置（含碰撞后的真实位移）。
                // 与同帧 [Input] 对照验证"鼠标转向量 == yaw/pitch 变化量"、"W 键位移与视线方向一致"。
                bool hasInput = moveAxis.sqrMagnitude > 1e-8f || lookDelta.sqrMagnitude > 1e-8f || jump || sprinting;
                // X1（2026-10-21）：关闭调试时跳过整条字符串的构造（多次 Fmt + 插值）
                if (GameDebugger.Enabled)
                    GameDebugger.Trace("Move",
                        $"stance={_stance} sprint={sprinting} slide={_slideTime > 0f} look=({lookDelta.x:F3},{lookDelta.y:F3}) yaw {yawBefore:F2}->{_yaw:F2} pitch {pitchBefore:F2}->{_pitch:F2}{(degenerate ? " [fwd水平退化保护]" : "")} | "
                        + $"camFwd={GameDebugger.Fmt(camFwd)} fwdH={GameDebugger.Fmt(fwd)} rightH={GameDebugger.Fmt(right)} | "
                        + $"moveAxis={GameDebugger.Fmt(moveAxis)} wishMove={GameDebugger.Fmt(move)} speed={_moveSpeed} "
                        + $"×(姿态{_stanceSpeedMul:F2}×奔跑{_sprintSpeedMul:F2})={inputSpeed:F2} | "
                        + $"ccDelta={GameDebugger.Fmt(delta)} flags={collisionFlags} grounded={groundedBefore}->{_cc.isGrounded} vY={_velocityY:F2} | "
                        + $"pos {GameDebugger.Fmt(posBefore)} -> {GameDebugger.Fmt(posAfter)} 实际位移={GameDebugger.Fmt(posAfter - posBefore)}",
                        hasInput);

                // 落地/悬空异常监视：期望地面附近 y≈0.9；持续下降却 grounded=true 等异常值得关注
                if (groundedBefore != _cc.isGrounded)
                    GameDebugger.Event("Move", $"isGrounded 状态变化 {groundedBefore}->{_cc.isGrounded} | posY={posAfter.y:F3} vY={_velocityY:F2}");
            }
            else
            {
                GameDebugger.Error("Move", "TickMovement 时 CharacterController 为 null，本帧移动完全未执行");
            }
        }
    }
}
