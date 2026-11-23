using FPS_Training.Core.Character;
using FPS_Training.Core.Time;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Modes
{
    /// <summary>
    /// 反应靶模式（对标 OpenAimTrainer 的 Reflex / 2D_REFLEX）：
    /// 靶体逐个瞬现，停留短暂窗口后若未被击中即自动消失（记为一次未反应 / miss）；
    /// 玩家须在窗口内一枪击中方算成功。反应时由计分系统按"靶体生成 → 命中"自动统计
    /// （<see cref="Target.GetReactionMs"/> → <see cref="ScoringSystem"/>），无需本模式另行记录。
    /// </summary>
    public class ReactionTargetMode : TrainingModeBase
    {
        public override string ModeId => "reflex";
        public override string DisplayName => "反应靶";

        // 靶体可见窗口（秒）：超出即视为未反应；随机化重生成间隔以防"预判"。
        // 1.2 = 历史默认；改为实例字段是因为窗口要按场景难度参数化（CustomParams["window"]，
        // 秒）：扇形收窄后更易找靶，高难度档反而要收紧窗口维持压力。
        private float _windowSec = 1.2f;
        private float _cooldown;
        private ITarget _current;
        private float _appearAt;

        public ReactionTargetMode(ITargetSpawner spawner, IScoringSystem scoring,
            ITimeService time, IFPSController controller)
            : base(spawner, scoring, time, controller) { }

        // 一枪致命（Hp=1）：保证每次成功只记一次反应时；静态靶（瞬现后不动）。
        protected override TargetProfile ModeProfile() => new TargetProfile
        {
            Behavior = TargetBehavior.Static,
            Hp = 1f,
            SpeedScale = 1f
        };

        // 本模式自行控制生成节奏（单靶瞬现 + 超时消失），不使用基类"维持满场"逻辑。
        protected override bool MaintainSpawnedTargets => false;

        // 2026-10-18：豁免基类 C12 保底（Goal+空场立即补）——保底会在开局抢先占满 MaxActive=1、
        // 并把超时消失后的刻意空档填成永久蹲守靶，整局瞬现循环失效（详见基类 SelfManagedSpawnCycle）。
        protected override bool SelfManagedSpawnCycle => true;

        protected override void OnModeStart()
        {
            // 停留窗口按场景覆盖（CustomParams["window"]，秒）：Start() 时 Config 已由 Initialize 注入，
            // 每局开始读一次即可；未配置沿用默认 1.2s，既有场景零行为变更。
            if (Config.CustomParams != null && Config.CustomParams.TryGetValue("window", out var w)
                && w is float wf && wf > 0f)
                _windowSec = Mathf.Clamp(wf, 0.3f, 5f);

            _current = null;
            _appearAt = 0f;
            _cooldown = 0.5f;   // 开局稍候再出第一个靶
        }

        protected override void OnModeTick(float deltaTime)
        {
            // 2026-10-14：窗口判定要排除"已命中致死"的靶。
            // 靶被打死时只置 _dying，_isActive 要等 0.09s 死亡动画播完才由 Despawn() 置 false，
            // 于是窗口最后 ~0.09s 打中（合法命中）后，这里仍把靶当成"没打中且已超时"再记一次 miss：
            // 玩家明明击中且击杀，命中率却被多扣一发、连击被清零——而 reflex 恰恰专挑极限尾窗打。
            // ITarget.IsDead 在命中致死当帧即为真（_isActive && _hp <= 0），故加此排除。
            if (_current != null && _current.IsActive && !_current.IsDead)
            {
                if (Time.ElapsedSeconds - _appearAt >= _windowSec)
                {
                    // 窗口内未击中：记为一次未反应（miss），回收并安排下次瞬现
                    Scoring.RegisterMiss();
                    _current.Despawn();
                    _current = null;
                    _cooldown = UnityEngine.Random.Range(0.25f, 0.7f);
                }
            }
            else
            {
                _cooldown -= deltaTime;
                if (_cooldown <= 0f) SpawnOne();
            }
        }

        private void SpawnOne()
        {
            var t = Spawner.SpawnNext();
            if (t == null) { _cooldown = 0.3f; return; }   // 池暂空，稍后重试
            _current = t;
            _appearAt = Time.ElapsedSeconds;
        }

        public override void End()
        {
            _current = null;
            base.End();
        }
    }
}
