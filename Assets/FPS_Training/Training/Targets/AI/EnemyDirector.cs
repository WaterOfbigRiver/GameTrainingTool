using FPS_Training.Debugging;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 敌人 AI 的对外接线中枢（2026-10-20 战术对抗，设计文档 §5.5）。
    ///
    /// 只做两件事：
    /// ① 静态持有战术系统引用（靶体是对象池复用、Target 用静态注入的既有惯例，
    ///    见 Target.PlayerTransform —— 对象池创建时 DI 尚未就绪，只能静态注入）；
    /// ② 静态 Active 开关：只有"会话运行中且未暂停"时敌人才会思考。
    ///    与 Target.Update 的 GamePause 门控同源，避免菜单/暂停背后敌人还在包抄。
    ///
    /// 各 EnemyBrain 自带 Update 并先查 Active（沿用 Target.Update 的模式），
    /// 不集中 Tick：省掉一份注册/注销账本，且单个 brain 缺席不会拖垮其它 brain。
    /// </summary>
    public class EnemyDirector : MonoBehaviour
    {
        /// <summary>战术系统引用（供各 brain 投掷 / 找血包）。</summary>
        public static IThrowableSystem Throwables;
        /// <summary>拾取系统引用（供 brain 抢血包）。</summary>
        public static IPickupSystem Pickups;
        /// <summary>玩家武器服务（读换弹状态：玩家换弹 = 突进/扔雷窗口）。</summary>
        public static FPS_Training.Core.Combat.IWeaponService Weapon;

        private static bool _active;

        /// <summary>敌人是否可以思考（由 Boot 在会话开始/结束时置位）。</summary>
        public static bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                GameDebugger.Event("AI", "敌人 AI " + (value ? "启用" : "停用"));
            }
        }

        /// <summary>由 ServiceRegistration 装配（MonoBehaviour 无构造注入）。</summary>
        public void Bind(IThrowableSystem throwables, IPickupSystem pickups,
            FPS_Training.Core.Combat.IWeaponService weapon)
        {
            Throwables = throwables;
            Pickups = pickups;
            Weapon = weapon;
        }
    }
}
