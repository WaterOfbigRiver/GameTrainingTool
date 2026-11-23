using FPS_Training.Debugging;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using UnityEngine;
using GamePause = FPS_Training.Core.Time.GamePause;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 战术敌人的大脑（2026-10-20 战术对抗，设计文档 §5）。
    /// 挂在 Target 上，只有 TargetProfile.Ai.Enabled 且 Behavior == Tactical 时才工作。
    ///
    /// 三层节奏（省 CPU，也防行为抽搐）：
    ///  · 感知 0.10s 一次（视野锥 + 掩体 + 烟雾）；
    ///  · 决策 0.25s 一次（EnemyTactics 效用评分）；
    ///  · 行动每帧（位移 / 朝向 / 开火 / 投掷）。
    ///
    /// 位移不走 NavMesh：项目零导航数据、地图是运行时图元拼的，
    /// 故用"目标点 + 碰撞位移（Target.MoveTowards）"的直线推进，
    /// 掩体点由 EnemyPerception 的连通性探测现算（见 FindCoverSpot）。
    /// </summary>
    public class EnemyBrain : MonoBehaviour
    {
        private const float PerceiveInterval = 0.1f;
        private const float DecideInterval = 0.25f;
        /// <summary>被命中后算"刚挨打"的窗口（触发闪避）。</summary>
        private const float HitRecentWindow = 0.4f;
        /// <summary>玩家视野半角余弦（≈47°，略宽于 90° FOV，避免边缘判定过于苛刻）。</summary>
        private const float PlayerFovHalfCos = 0.68f;
        private const float PlayerViewDist = 45f;
        private const float CoverProbeRadius = 1.25f;
        /// <summary>到达目标的判定距离（m）。</summary>
        private const float ArriveDist = 0.7f;
        /// <summary>突进/包抄时保持的交战距离（不贴脸，贴脸等于送）。</summary>
        private const float EngageDist = 7f;
        private const float WalkSpeed = 3.2f;
        private const float SprintSpeed = 5.6f;

        private Target _target;
        private TargetProfile _tp;
        private EnemyAiProfile _profile;
        private bool _armed;

        // —— 感知 ——
        private bool _canSee;
        private bool _wasVisible;
        private bool _playerSeesMe;
        private bool _known;
        private float _unseenT;
        private Vector3 _lastKnown;

        // —— 决策 / 计时 ——
        private EnemyAction _action = EnemyAction.HoldCover;
        private float _perceiveT;
        private float _decideT;
        private float _actionT;
        private float _fireCd;
        private float _grenadeCd;
        private float _smokeCd;
        private float _reaction;
        private float _sinceHit = 99f;
        private float _engagedT;
        private float _sinceReposition = 99f;
        private float _strafePhase;
        private int _pendingHits;
        private bool _smokeThrown;
        private bool _grenadeThrown;

        // —— 移动目标 ——
        private Vector3 _goal;
        private bool _hasGoal;
        private PickupItem _pack;

        public bool IsArmed => _armed;

        // ========== 生命周期 ==========

        /// <summary>由 Target.Spawn 调用（每次生成都会经过，对象池复用也走这里）。</summary>
        public void OnSpawn(Target owner, TargetProfile profile)
        {
            _target = owner;
            _tp = profile;
            _profile = profile.Ai;
            _armed = _profile.Enabled && profile.Behavior == TargetBehavior.Tactical;
            if (!_armed) return;

            _action = EnemyAction.HoldCover;
            _canSee = _wasVisible = _playerSeesMe = _known = false;
            _unseenT = 0f;
            _lastKnown = owner != null ? owner.Position : Vector3.zero;
            _perceiveT = RandomPerceiveOffset();
            _decideT = 0f;
            _actionT = 0f;
            // 首发宽限：敌人刚出现就开火玩家没有反应时间（既有档案是 2.5~4s，战术档沿用）
            _fireCd = Random.Range(2.2f, 3.6f);
            _grenadeCd = Random.Range(3f, _profile.GrenadeCdSec);
            _smokeCd = Random.Range(3f, _profile.SmokeCdSec);
            _reaction = 0f;
            _sinceHit = 99f;
            _engagedT = 0f;
            _sinceReposition = 99f;
            _strafePhase = Random.Range(0f, 6.283f);
            _pendingHits = 0;
            _smokeThrown = _grenadeThrown = false;
            _hasGoal = false;
            _pack = null;
        }

        public void OnDespawn()
        {
            _armed = false;
            _hasGoal = false;
            _pack = null;
        }

        /// <summary>错开各敌人的感知相位：否则 10 个敌人会在同一帧集体 Linecast。</summary>
        private static float RandomPerceiveOffset() => Random.Range(0f, PerceiveInterval);

        private void Update()
        {
            // 门控：未启用 / 暂停 / 非会话期一律不思考（与 Target.Update 的 GamePause 口径一致）
            if (!_armed || GamePause.IsPaused || !EnemyDirector.Active) return;
            if (_target == null || !_target.IsActive || _target.IsDead) return;
            Step(Time.deltaTime);
        }

        /// <summary>推进一帧（感知 → 决策 → 行动）。</summary>
        public void Step(float dt)
        {
            _fireCd -= dt;
            _grenadeCd -= dt;
            _smokeCd -= dt;
            _reaction -= dt;
            _sinceHit += dt;
            _actionT += dt;
            if (_canSee) _engagedT += dt; else _engagedT = 0f;
            _sinceReposition += dt;
            if (_pendingHits > 0) { _sinceHit = 0f; _pendingHits = 0; }

            _perceiveT += dt;
            if (_perceiveT >= PerceiveInterval) { _perceiveT = 0f; Perceive(); }

            _decideT += dt;
            if (_decideT >= DecideInterval) { _decideT = 0f; Decide(); }

            Act(dt);
        }

        // ========== 感知 ==========

        private void Perceive()
        {
            var player = Target.PlayerTransform;
            if (player == null) { _canSee = false; return; }

            var eye = _target.ChestPosition;
            var pEye = player.position;
            var visible = EnemyPerception.CanSee(eye, _target.transform.forward, pEye, _profile);
            // 烟雾遮蔽：爆烟挡在中间 = 看不见（敌人在烟外，玩家在烟里/烟后）
            if (visible && EnemyDirector.Throwables != null
                && EnemyDirector.Throwables.BlocksSight(eye, pEye))
                visible = false;

            _canSee = visible;
            // 视野刚获得 → 起反应延迟（新兵 0.6s、精英 0.22s：玩家能从"敌人转身"看出档位）
            if (visible && !_wasVisible) _reaction = _profile.ReactionSec;
            _wasVisible = visible;

            if (visible)
            {
                _known = true;
                _unseenT = 0f;
                _lastKnown = pEye;
            }
            else if (_known)
            {
                _unseenT += PerceiveInterval;
                if (_unseenT > _profile.MemorySec) _known = false;   // 记忆过期 → 彻底失去目标
            }

            // 玩家是否正盯着我（决定能否包抄/突进）
            _playerSeesMe = EnemyPerception.InCone(pEye, player.forward, eye, PlayerFovHalfCos)
                && Vector3.Distance(pEye, eye) <= PlayerViewDist
                && !EnemyPerception.IsBlocked(pEye, eye);
        }

        // ========== 决策 ==========

        private void Decide()
        {
            var player = Target.PlayerTransform;
            var myPos = _target.Position;
            var dist = player != null ? Vector3.Distance(myPos, player.position) : 99f;
            var pack = EnemyDirector.Pickups != null
                ? EnemyDirector.Pickups.FindNearest(myPos, PickupKind.Health, 8f)
                : null;

            var ctx = new EnemyContext
            {
                Profile = _profile,
                CanSeePlayer = _canSee,
                PlayerKnownRecently = _known,
                PlayerSeesMe = _playerSeesMe,
                Distance = dist,
                HpRatio = _target.MaxHealth > 0f ? _target.Health / _target.MaxHealth : 1f,
                HitRecently = _sinceHit <= HitRecentWindow,
                PlayerReloading = EnemyDirector.Weapon != null && EnemyDirector.Weapon.IsReloading,
                GrenadeReady = _grenadeCd <= 0f,
                SmokeReady = _smokeCd <= 0f,
                HasHealthPackNearby = pack != null,
                SinceRepositionSec = _sinceReposition,
                SinceEngagedSec = _engagedT
            };

            var next = EnemyTactics.PickBest(in ctx);
            if (next == _action) return;
            _action = next;
            _actionT = 0f;
            _grenadeThrown = false;
            _smokeThrown = false;
            _hasGoal = false;
            _pack = null;
            OnEnterAction(next, pack);
        }

        private void OnEnterAction(EnemyAction a, PickupItem pack)
        {
            var myPos = _target.Position;
            switch (a)
            {
                case EnemyAction.SeekHealth:
                    _pack = pack;
                    if (pack != null) { _goal = pack.Position; _hasGoal = true; }
                    break;
                case EnemyAction.Flank:
                    _goal = FlankPoint();
                    _hasGoal = true;
                    break;
                case EnemyAction.Reposition:
                case EnemyAction.Evade:
                    if (a == EnemyAction.Evade) { _goal = LateralPoint(2.8f); _hasGoal = true; }
                    else if (FindCoverSpot(out var cover)) { _goal = cover; _hasGoal = true; }
                    break;
                case EnemyAction.Advance:
                    _goal = ApproachPoint();
                    _hasGoal = true;
                    break;
            }
        }

        // ========== 行动 ==========

        private void Act(float dt)
        {
            var player = Target.PlayerTransform;

            // 朝向：看得见就盯着玩家（射击/警戒），看不见就朝着行进方向
            if (_canSee && player != null) _target.FaceTowards(player.position, dt);
            else if (_hasGoal) _target.FaceTowards(_goal, dt);

            switch (_action)
            {
                case EnemyAction.Shoot:
                    ActShoot(dt);
                    break;
                case EnemyAction.Grenade:
                    ActGrenade();
                    break;
                case EnemyAction.Smoke:
                    ActSmoke(dt);
                    break;
                case EnemyAction.SeekHealth:
                    ActSeekHealth(dt);
                    break;
                case EnemyAction.Flank:
                    Move(_goal, SprintSpeed, dt);
                    break;
                case EnemyAction.Reposition:
                case EnemyAction.Evade:
                    Move(_goal, SprintSpeed, dt);
                    break;
                case EnemyAction.Advance:
                    Move(_goal, WalkSpeed, dt);
                    break;
                default:
                    break;   // HoldCover：待着
            }
        }

        private void ActShoot(float dt)
        {
            if (!_canSee) return;
            var player = Target.PlayerTransform;
            // 老兵以上边打边小幅横向走位（站桩挨枪太蠢，也让玩家有甩枪空间）
            if (player != null && _profile.Tier >= EnemyTier.Veteran)
            {
                _strafePhase += dt * 2.2f;
                var toMe = (_target.Position - player.position);
                toMe.y = 0f;
                if (toMe.sqrMagnitude > 0.04f)
                {
                    var lateral = Vector3.Cross(Vector3.up, toMe.normalized);
                    _target.MoveTowards(_target.Position + lateral * Mathf.Sin(_strafePhase) * 2.2f, dt, 2.4f);
                }
            }
            if (_fireCd <= 0f && _reaction <= 0f)
            {
                // 命中率走既有 AggressiveFireModel（距离/玩家速度/姿态惩罚），AI 档位只做倍率：
                // 不另起一套命中模型，避免"玩家的闪避技巧"与"敌人档位"两套口径打架。
                _target.AiFire(_profile.AccuracyScale);
                _fireCd = Random.Range(_tp.FireIntervalMin > 0f ? _tp.FireIntervalMin : 2f,
                    _tp.FireIntervalMax > 0f ? _tp.FireIntervalMax : 3.2f);
            }
        }

        private void ActGrenade()
        {
            if (_grenadeThrown || !_known) return;
            var t = EnemyDirector.Throwables;
            if (t == null) { _grenadeThrown = true; return; }

            var from = _target.ChestPosition;
            var to = _canSee && Target.PlayerTransform != null ? Target.PlayerTransform.position : _lastKnown;
            // 狡诈点①：朝移动中的玩家扔雷要打提前量（玩家的横向移动会被算进去）
            var pv = Target.PlayerVelocityProvider != null ? Target.PlayerVelocityProvider() : Vector3.zero;
            if (pv.sqrMagnitude > 0.25f
                && Ballistics.PredictIntercept(from, to, pv, ThrowableDef.EnemyFrag.ThrowSpeed, out var aim))
                to = aim;

            var id = t.Throw(ThrowableKind.Frag, from, to, ThrowableTeam.Enemy);
            _grenadeThrown = true;
            if (id >= 0)
            {
                _grenadeCd = _profile.GrenadeCdSec;
                GameDebugger.Event("AI", $"敌人投掷手雷 目标={GameDebugger.Fmt(to)} 距{Vector3.Distance(from, to):F1}m");
            }
            else
            {
                // 够不着就短暂冷却（避免每 0.25s 重试一次直到走近）
                _grenadeCd = 2f;
            }
        }

        private void ActSmoke(float dt)
        {
            if (!_smokeThrown)
            {
                var t = EnemyDirector.Throwables;
                if (t != null)
                {
                    var from = _target.ChestPosition;
                    // 烟扔在敌人朝玩家方向 3m 处（敌我之间，切断视线），不是扔在玩家脸上
                    var to = _target.Position + (Target.PlayerTransform.position - _target.Position).normalized * 3f;
                    t.Throw(ThrowableKind.Smoke, from, to, ThrowableTeam.Enemy);
                    _smokeCd = _profile.SmokeCdSec;
                    GameDebugger.Event("AI", "敌人投掷烟雾弹（残血撤退）");
                }
                _smokeThrown = true;
                // 丢完烟立刻后撤到掩体
                if (FindCoverSpot(out var cover)) { _goal = cover; _hasGoal = true; }
            }
            if (_hasGoal) Move(_goal, SprintSpeed, dt);
        }

        private void ActSeekHealth(float dt)
        {
            if (_pack == null) return;
            var d = Vector3.Distance(_target.Position, _pack.Position);
            if (d <= _pack.Def.Radius + 0.4f)
            {
                if (EnemyDirector.Pickups != null && EnemyDirector.Pickups.TryConsume(_pack, true, _target))
                {
                    _pack = null;
                    _hasGoal = false;
                    _action = EnemyAction.HoldCover;   // 捡完立刻重新决策（血量已变，效用随之变化）
                    _actionT = 0f;
                }
                return;
            }
            Move(_pack.Position, SprintSpeed, dt);
        }

        private void Move(Vector3 dest, float speed, float dt)
        {
            if (!_hasGoal) return;
            var to = dest - _target.Position;
            to.y = 0f;
            if (to.magnitude <= ArriveDist) { _hasGoal = false; return; }
            _target.MoveTowards(dest, dt, speed);
        }

        // ========== 战术点位 ==========

        /// <summary>侧翼点：绕到玩家侧后方再打（不直冲，直冲等于送人头）。</summary>
        private Vector3 FlankPoint()
        {
            var p = _known ? _lastKnown : _target.Position;
            var toMe = _target.Position - p;
            toMe.y = 0f;
            var dist = Mathf.Max(6f, toMe.magnitude);
            var side = Random.value < 0.5f ? 1 : -1;
            var rot = Quaternion.AngleAxis(65f * side, Vector3.up);
            return p + rot * toMe.normalized * dist;
        }

        /// <summary>突进点：压到交战距离就不再前进（留 7m 交火距离）。</summary>
        private Vector3 ApproachPoint()
        {
            var p = _known ? _lastKnown : _target.Position;
            var toMe = _target.Position - p;
            toMe.y = 0f;
            if (toMe.sqrMagnitude < 0.04f) return _target.Position;
            return p + toMe.normalized * EngageDist;
        }

        /// <summary>闪避点：垂直于视线横向拉开（复用既有的横向位移，不做跳跃以免脱靶）。</summary>
        private Vector3 LateralPoint(float dist)
        {
            var p = Target.PlayerTransform != null ? Target.PlayerTransform.position : _lastKnown;
            var toMe = _target.Position - p;
            toMe.y = 0f;
            if (toMe.sqrMagnitude < 0.04f) return _target.Position;
            var lateral = Vector3.Cross(Vector3.up, toMe.normalized) * (Random.value < 0.5f ? 1f : -1f);
            return _target.Position + lateral * dist;
        }

        /// <summary>
        /// 找一个"对玩家连线被 Environment 挡住"的落脚点（掩体后）。
        /// 没有导航数据，故在自己周围 8 个方向 × 两段距离采样，取第一个
        /// ① 对玩家被掩体挡、② 自身不在环境物里的点。
        /// 只在进入 Reposition/烟雾撤退时调用一次（不是每帧），开销可忽略。
        /// </summary>
        private bool FindCoverSpot(out Vector3 spot)
        {
            spot = _target.Position;
            var p = _known ? _lastKnown : _target.Position;
            var toMe = _target.Position - p;
            toMe.y = 0f;
            var baseAng = toMe.sqrMagnitude > 0.04f
                ? Mathf.Atan2(toMe.z, toMe.x) * Mathf.Rad2Deg
                : Random.Range(0f, 360f);
            // 优先背向玩家的 3 个方向（±45°），再退而求其次找两侧
            var offsets = new[] { 180f, 135f, -135f, 90f, -90f, 45f, -45f, 0f };
            for (var i = 0; i < offsets.Length; i++)
            {
                var ang = (baseAng + offsets[i]) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                for (var s = 0; s < 2; s++)
                {
                    var cand = _target.Position + dir * (s == 0 ? 5f : 8f);
                    cand.y = 0f;
                    if (EnemyPerception.IsBlocked(cand + Vector3.up * 1.1f, p + Vector3.up * 1.1f)
                        && !Physics.CheckSphere(cand + Vector3.up * 0.9f, CoverProbeRadius,
                            LayerMask.GetMask("Environment"), QueryTriggerInteraction.Ignore))
                    {
                        spot = cand;
                        return true;
                    }
                }
            }
            return false;
        }

        // ========== 受击通知（由 Target 在 OnHit 里转发）==========

        /// <summary>被玩家命中：触发闪避与换位倾向（"挨打会躲"的机敏感来源）。</summary>
        public void NotifyHit()
        {
            if (!_armed) return;
            _pendingHits++;
        }
    }
}
