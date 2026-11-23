using System;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>投掷物阵营（决定"炸谁"）。</summary>
    public static class ThrowableTeam
    {
        /// <summary>玩家投出的：伤敌人（自伤另由 ThrowableDef.SelfDamage 控制）</summary>
        public const int Player = 0;
        /// <summary>敌人投出的：伤玩家，不伤敌人（不做敌敌误伤，混战不可读）</summary>
        public const int Enemy = 1;
    }

    /// <summary>
    /// 投掷物系统（手雷 / 烟雾弹）。
    /// 全部按 dt 由外部驱动（TrainingLoopController 的会话门控之后），暂停与菜单期零活动。
    /// </summary>
    public interface IThrowableSystem
    {
        /// <summary>
        /// 朝目标点投掷（内部解低弧弹道）。
        /// 返回本次投掷 id；**够不着 / 被同屏上限拦截时返回 -1**（调用方据此放弃或改走近）。
        /// </summary>
        int Throw(ThrowableKind kind, Vector3 from, Vector3 to, int team);

        /// <summary>按给定初速投掷（玩家按相机朝向，无需解算）。返回 id；失败返回 -1。</summary>
        int ThrowWithVelocity(ThrowableKind kind, Vector3 from, Vector3 velocity, int team);

        /// <summary>推进一帧（爆炸/起雾/回收都在这里结算）。</summary>
        void Tick(float dt);

        /// <summary>清场（换局/换图时调用）。</summary>
        void Clear();

        /// <summary>视线 a→b 是否被任一活跃烟团挡住（敌人感知用）。</summary>
        bool BlocksSight(Vector3 a, Vector3 b);

        /// <summary>场上敌方手雷数（供 AI 与 HUD 限流/预警）。</summary>
        int ActiveEnemyGrenades { get; }
        /// <summary>场上活跃烟团数（上限护栏）。</summary>
        int ActiveSmokes { get; }
        /// <summary>玩家手雷是否也炸自己（设置页「手雷自伤」开关的运行时镜像，默认 true）。</summary>
        bool SelfDamageEnabled { get; set; }

        /// <summary>手雷击杀（供 TrainingSession 计分：只计击杀，不计入命中率分母）。</summary>
        event Action<ITarget> OnGrenadeKill;
        /// <summary>发生爆炸（供音频/日志/后续震屏）。</summary>
        event Action<Vector3> OnExplosion;
        /// <summary>敌人扔出手雷（供 HUD 弹「手雷！」预警）。</summary>
        event Action<Vector3> OnEnemyGrenadeThrown;
        /// <summary>敌人起雾（供音源与 HUD 提示）。</summary>
        event Action<Vector3> OnEnemySmoke;
    }
}
