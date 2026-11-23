using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Debugging;
using UnityEngine;
using GamePause = FPS_Training.Core.Time.GamePause;

namespace FPS_Training.Training.Targets
{
    /// <summary>Target 的移动行为状态机：静态/直线/游走/探头/跳跃/变向/躲藏/镜像 + 带碰撞位移 + 活动半径约束。
    /// 从单体文件拆出的 partial，行为不变。</summary>
    public partial class Target
    {
        /// <summary>Environment 层（掩体/障碍/房屋）掩码；层未定义时返回 0，表示不做拦挡。</summary>
        private static int EnvMask()
        {
            if (_envMask < 0)
            {
                int layer = LayerMask.NameToLayer("Environment");
                _envMask = layer >= 0 ? (1 << layer) : 0;
            }
            return _envMask;
        }

        /// <summary>取本靶胶囊在世界空间的上下端点与半径（含缩放），供 CapsuleCast 使用。</summary>
        private void GetCapsulePoints(out Vector3 p1, out Vector3 p2, out float radius)
        {
            var c = transform.TransformPoint(_capsule.center);
            float lateral = Mathf.Max(Mathf.Abs(transform.localScale.x), Mathf.Abs(transform.localScale.z));
            radius = _capsule.radius * Mathf.Max(0.0001f, lateral);
            float height = _capsule.height * Mathf.Abs(transform.localScale.y);
            float halfSeg = Mathf.Max(0f, height * 0.5f - radius);
            p1 = c + Vector3.up * halfSeg;
            p2 = c - Vector3.up * halfSeg;
        }

        /// <summary>
        /// 带碰撞的位移：朝移动方向做 CapsuleCast，撞到 Environment 层就只走到接触点并沿法线反射方向
        /// （贴墙滑行），而不是直接 transform.position += —— 旧写法会让移动靶径直穿过掩体墙
        /// （玩家看到"移动的圆柱体穿模"；半身在墙里时隐时现又被看成"一闪一闪"）。
        /// </summary>
        private void MoveWithCollision(Vector3 delta, bool rerandomOnBlock)
        {
            if (delta.sqrMagnitude < 1e-12f) return;
            int mask = EnvMask();
            if (mask == 0 || _capsule == null) { transform.position += delta; return; }

            Vector3 p1, p2; float radius;
            GetCapsulePoints(out p1, out p2, out radius);
            var dir = delta.normalized;
            RaycastHit hit;
            if (!Physics.CapsuleCast(p1, p2, radius, dir, out hit, delta.magnitude + 0.05f, mask,
                    QueryTriggerInteraction.Ignore))
            {
                transform.position += delta;
                return;
            }

            transform.position += dir * Mathf.Max(0f, hit.distance - 0.02f);
            var n = hit.normal;
            n.y = 0f;
            if (n.sqrMagnitude > 1e-6f) _moveDir = Vector3.Reflect(_moveDir, n.normalized);
            else if (rerandomOnBlock) RandomizeDir();
            _moveDir.y = 0f;
            if (_moveDir.sqrMagnitude < 1e-6f) RandomizeDir();
            else _moveDir.Normalize();
        }

        private void RandomizeDir()
        {
            _moveDir = UnityEngine.Random.insideUnitSphere;
            _moveDir.y = 0f;
            if (_moveDir.sqrMagnitude < 1e-6f) _moveDir = Vector3.forward;
            _moveDir.Normalize();
        }

        /// <summary>
        /// 活动半径约束：软边界折返、硬边界回收。
        /// 旧实现只有"撞 Environment 反射"，空旷方向没有任何限制——移动靶会一路走出训练场
        /// （玩家看到的就是"假人跑没了"）。
        /// </summary>
        private void ClampToRoam()
        {
            if (_roamRadius <= 0f) return;
            var flat = transform.position - _roamCenter;
            flat.y = 0f;
            float d = flat.magnitude;
            if (d <= _roamRadius) return;

            if (_recycleOutOfRange && d > _roamRadius * 1.6f)
            {
                GameDebugger.Event("Target", $"移动靶超出硬边界 {d:F1}m > {_roamRadius * 1.6f:F1}m，回收（由生成器补靶）");
                Despawn();
                return;
            }
            // 折返：方向指向圆心并加少量随机扰动，避免多个靶走成同一条直线
            var back = (-flat).normalized;
            var jitter = new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), 0f,
                UnityEngine.Random.Range(-0.35f, 0.35f));
            _moveDir = (back + jitter);
            _moveDir.y = 0f;
            if (_moveDir.sqrMagnitude < 1e-6f) _moveDir = Vector3.forward;
            _moveDir.Normalize();
            transform.position = _roamCenter + flat.normalized * _roamRadius;
            GameDebugger.Trace("Target", $"移动靶触及软边界 {d:F1}m（半径 {_roamRadius:F1}m），折返 dir={GameDebugger.Fmt(_moveDir)}", true);
        }

        /// <summary>
        /// 镜像 / 反镜像位移（M1）：靶位移 = 玩家本帧水平速度 × 跟随倍率 × (±1) × dt。
        /// 玩家静止 → 位移为零 → 直接返回（连碰撞检测都不进）。
        /// 取不到玩家控制器时**一动不动**——不退化成随机移动：
        /// 否则"没取到数"会伪装成"靶在自己乱跑"，与本行为"玩家是唯一输入"的定义相悖。
        /// </summary>
        private void MirrorUpdate(float dt)
        {
            var player = PlayerController;
            if (player == null) return;
            var delta = MirrorBehavior.Delta(player.HorizontalVelocity, _profile.SpeedScale,
                MirrorBehavior.SignOf(_profile.Behavior), dt);
            if (delta.sqrMagnitude < 1e-12f) return;
            MoveWithCollision(delta, false);
        }

        /// <summary>上下探头：在掩体上方露头/缩回（只改 Y，不受活动半径约束）。
        /// 2026-10-19 修"假人钻地"：旧实现 ±0.6 全幅正弦，下探段把整个身体压到脚底以下——
        /// 生成时脚正好贴地（pos.y = 0.59×size），下探 0.6 = 全身没入地下 0.6m（玩家看到的就是
        /// "跳跃的假人钻进地里"）。人体不能入地：下探钳到 0（回到站立高度），只保留上探段。</summary>
        private void PeekUpdate(float dt)
        {
            _peekPhase += dt * 1.6f;
            var yOff = Mathf.Max(Mathf.Sin(_peekPhase) * 0.6f, 0f);
            transform.position = new Vector3(transform.position.x, _peekBaseY + yOff, transform.position.z);
        }

        /// <summary>跳跃靶（2026-10-19 重做节奏）：站定 → 助跑 → 起跳（保留水平惯性，"跑着跳跃"）→
        /// 落地 → 再站定。旧实现原地连跳（歇 0.6~1.5s 就跳，滞空占比≈45%），玩家反馈"一直跳"；
        /// 新节奏滞空占比≈两成。落地一律钳回地面锚点 _groundY（Spawn/SetPosition 时刷新），永不钻地。
        /// 跑动/滞空位移走 MoveWithCollision 并受活动半径约束（Update 中枢统一 ClampToRoam）。</summary>
        private void JumpUpdate(float dt)
        {
            switch (_jumpPhase)
            {
                case 0: // 站定歇息
                    _jumpTimer -= dt;
                    if (_jumpTimer <= 0f)
                    {
                        _jumpPhase = 1;
                        _jumpTimer = UnityEngine.Random.Range(TargetActionModel.RunMin, TargetActionModel.RunMax);
                    }
                    break;
                case 1: // 助跑（"跑跑跳跳相结合"的跑动段）
                    _jumpTimer -= dt;
                    MoveWithCollision(_moveDir * (_speed * dt), true);
                    if (_jumpTimer <= 0f)
                    {
                        _jumpPhase = 2;
                        _groundY = transform.position.y;
                        _jumpVelY = TargetActionModel.JumpVelY;
                    }
                    break;
                case 2: // 滞空：抛物线 + 助跑水平惯性（不归零水平速度，"跑着跳跃"）
                {
                    _jumpVelY -= 9.8f * dt;
                    float y = transform.position.y + _jumpVelY * dt;
                    bool landed = y <= _groundY;
                    if (landed) y = _groundY;
                    MoveWithCollision(_moveDir * (_speed * TargetActionModel.JumpAirHorizFactor * dt), false);
                    var p = transform.position; p.y = y; transform.position = p;
                    if (landed)
                    {
                        _jumpPhase = 0;
                        _jumpTimer = UnityEngine.Random.Range(TargetActionModel.RestMin, TargetActionModel.RestMax);
                        RandomizeDir();
                    }
                    break;
                }
            }
        }

        /// <summary>动作混合状态机（2026-10-19，趴靶专用）：站定/走位占约七成时间，
        /// 趴下与原地小跳各占小比例（权重见 TargetActionModel）。玩家反馈"不要一直躺着"。
        /// 开局按档案姿态先趴 1.5~3.5s（Spawn 设置），随后每段到期按权重抽下一个动作；
        /// 小跳与跳跃靶同一抛物线参数，落地钳回地面锚点，永不钻地。</summary>
        private void MixedUpdate(float dt)
        {
            if (_mixPhase == (int)TargetActionModel.MixedAction.Hop)
            {
                _jumpVelY -= 9.8f * dt;
                float y = transform.position.y + _jumpVelY * dt;
                bool landed = y <= _groundY;
                if (landed) y = _groundY;
                var p = transform.position; p.y = y; transform.position = p;
                if (landed) PickMixedAction();
                return;
            }
            _mixTimer -= dt;
            if (_mixTimer > 0f)
            {
                if (_mixPhase == (int)TargetActionModel.MixedAction.Move)
                {
                    // 慢速游走（走位速度 = 有效速度 × MixedMoveSpeedFactor，比移动靶温和）
                    _wanderTimer -= dt;
                    if (_wanderTimer <= 0f)
                    {
                        _wanderTimer = UnityEngine.Random.Range(0.8f, 1.8f);
                        RandomizeDir();
                    }
                    MoveWithCollision(_moveDir * (_speed * TargetActionModel.MixedMoveSpeedFactor * dt), true);
                }
                return;
            }
            PickMixedAction();
        }

        /// <summary>按权重抽下一个混合动作并落地姿态/时长：站 36 / 走 34 / 趴 18 / 跳 12。</summary>
        private void PickMixedAction()
        {
            var action = TargetActionModel.Pick(UnityEngine.Random.value);
            _mixPhase = (int)action;
            switch (action)
            {
                case TargetActionModel.MixedAction.Stand:
                    ApplyPosture(Stance.Stand);
                    _mixTimer = UnityEngine.Random.Range(TargetActionModel.StandMin, TargetActionModel.StandMax);
                    break;
                case TargetActionModel.MixedAction.Move:
                    ApplyPosture(Stance.Stand);
                    _wanderTimer = 0f;
                    _mixTimer = UnityEngine.Random.Range(TargetActionModel.MoveMin, TargetActionModel.MoveMax);
                    break;
                case TargetActionModel.MixedAction.Lie:
                    ApplyPosture(Stance.Prone);
                    _mixTimer = UnityEngine.Random.Range(TargetActionModel.LieMin, TargetActionModel.LieMax);
                    break;
                case TargetActionModel.MixedAction.Hop:
                    _groundY = transform.position.y;
                    _jumpVelY = TargetActionModel.JumpVelY;
                    break;
            }
        }

        /// <summary>变向奔跑（"蛇皮走位"）：快速直线移动，每 0.5~1.2s 随机急变向 ±40~110°，
        /// 比 Fast 更接近实战中不 predictable 的跑动目标。</summary>
        private void ZigzagUpdate(float dt)
        {
            _zigzagTimer -= dt;
            if (_zigzagTimer <= 0f)
            {
                _zigzagTimer = UnityEngine.Random.Range(0.5f, 1.2f);
                float yaw = UnityEngine.Random.Range(40f, 110f) * (UnityEngine.Random.value < 0.5f ? 1f : -1f);
                _moveDir = Quaternion.Euler(0f, yaw, 0f) * _moveDir;
                _moveDir.y = 0f;
                if (_moveDir.sqrMagnitude < 1e-6f) RandomizeDir();
                else _moveDir.Normalize();
            }
            MoveWithCollision(_moveDir * (_speed * dt), true);
        }

        /// <summary>躲藏靶状态机（躲猫猫）：
        /// 0 奔向最近掩体的"背向玩家"侧 → 1 蹲藏 1.5~3.5s（玩家打不到）→
        /// 2 起身侧移探头 1.2~2.2s（暴露窗口，可被打也可还手观感）→ 回到 0 重新找掩体。
        /// 找不到掩体（空场/Environment 层未定义）时退化为随机游走，保证该靶型永远可被命中。</summary>
        private void HideUpdate(float dt)
        {
            var player = PlayerTransform != null
                ? PlayerTransform.position
                : transform.position + _moveDir * 10f;   // 无玩家引用时的退化视角
            switch (_hidePhase)
            {
                case 0: // 奔向掩体
                    if (!_hideSpotSet && !PickHideSpot(player))
                    {
                        _profile.Behavior = TargetBehavior.Wander;  // 空场兜底
                        return;
                    }
                    var to = _hideSpot - transform.position;
                    to.y = 0f;
                    if (to.magnitude < 0.35f)
                    {
                        _hidePhase = 1;
                        _hideTimer = UnityEngine.Random.Range(1.5f, 3.5f);
                        ApplyPosture(Stance.Crouch);   // 蹲藏：命中体积变小
                        return;
                    }
                    MoveWithCollision(to.normalized * (_speed * dt), false);
                    break;
                case 1: // 蹲在掩体后等待
                    _hideTimer -= dt;
                    if (_hideTimer <= 0f)
                    {
                        _hidePhase = 2;
                        _hideTimer = UnityEngine.Random.Range(1.2f, 2.2f);
                        ApplyPosture(Stance.Stand);    // 起身暴露
                    }
                    break;
                case 2: // 探头窗口：沿掩体侧移走位（可命中）
                    _hideTimer -= dt;
                    MoveWithCollision(_moveDir * (_speed * 0.7f * dt), true);
                    if (_hideTimer <= 0f)
                    {
                        _hidePhase = 0;
                        _hideSpotSet = false;           // 换一个掩体
                        ApplyPosture(_profile.Stance);
                    }
                    break;
            }
        }

        /// <summary>就近选藏身点：取 22m 内最近的 Environment 碰撞体，落点在其"背向玩家"一侧外缘。
        /// 探头侧移方向取垂直于"掩体→玩家"连线（沿掩体边缘横移，而不是一头扎回空地）。</summary>
        private bool PickHideSpot(Vector3 player)
        {
            int mask = EnvMask();
            if (mask == 0) return false;
            var hits = Physics.OverlapSphere(transform.position, 22f, mask, QueryTriggerInteraction.Ignore);
            Collider best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == _capsule) continue;   // 排除自身
                float d = (hits[i].bounds.center - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = hits[i]; }
            }
            if (best == null) return false;

            var c = best.bounds.center;
            var away = c - player;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -_moveDir;
            _hideSpot = c + away.normalized * (best.bounds.extents.magnitude + 0.8f);
            _hideSpot.y = transform.position.y;
            _hideSpotSet = true;

            var lateral = Vector3.Cross(Vector3.up, player - c);
            lateral.y = 0f;
            _moveDir = lateral.sqrMagnitude > 0.01f ? lateral.normalized : Vector3.right * (UnityEngine.Random.value < 0.5f ? 1f : -1f);
            return true;
        }

        /// <summary>根据姿态缩放/旋转 bodyRoot，并同步碰撞胶囊：站=原高、蹲=0.62、趴=放倒贴地矮胶囊（最小命中体积）。</summary>
        private void ApplyPosture(Stance s)
        {
            _stance = s;
            if (_bodyRoot == null) return;
            _bodyRoot.transform.localRotation = Quaternion.identity;
            _bodyRoot.transform.localScale = Vector3.one;
            _bodyRoot.transform.localPosition = Vector3.zero;
            float hScale = 1f;
            switch (s)
            {
                case Stance.Crouch:
                    _bodyRoot.transform.localScale = new Vector3(1f, 0.62f, 1f);
                    hScale = 0.62f;
                    break;
                case Stance.Prone:
                    _bodyRoot.transform.localScale = new Vector3(1f, 0.3f, 1f);
                    _bodyRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // 放倒，沿视线方向平躺
                    _bodyRoot.transform.localPosition = new Vector3(0f, 0.16f, 0f);
                    hScale = 0.3f;
                    break;
                default:
                    break;
            }
            if (_capsule != null)
            {
                if (s == Stance.Prone)
                {
                    _capsule.height = 0.5f;
                    _capsule.radius = 0.42f;
                    _capsule.center = new Vector3(0f, 0.22f, 0f);
                }
                else
                {
                    _capsule.height = 1.25f * hScale;
                    _capsule.radius = 0.24f;
                    _capsule.center = new Vector3(0f, 0.05f * hScale, 0f);
                }
            }
        }

        private float PostureHeightScale() =>
            _stance == Stance.Crouch ? 0.62f : (_stance == Stance.Prone ? 0.3f : 1f);
    }
}
