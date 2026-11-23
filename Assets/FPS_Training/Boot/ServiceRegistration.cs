using System;
using System.Collections.Generic;
using FPS_Training.Core;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Debugging;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using FPS_Training.Features.Sensitivity;
using FPS_Training.Features.TrainingPlans;
using FPS_Training.Training.Aim;
using FPS_Training.Training.Environment;
using FPS_Training.Training.Modes;
using FPS_Training.Training.Pickups;
using FPS_Training.Training.Projectiles;
using FPS_Training.Training.Scoring;
using FPS_Training.Training.Targets;
using FPS_Training.UI;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 服务注册（依赖装配根的一部分）：按 Data → Core → Training → Features 顺序把全部服务登记进注册表。
    /// 从 GameBootstrap 拆出，使启动器专注于编排。
    /// UI 注册（含视图事件接线）仍留在 GameBootstrap，因其大量捕获本类运行时字段
    /// （训练流程控制器 / 配装暂存 / 武器与倍镜控制器），耦合较紧，单独成步更稳妥。
    /// </summary>
    public class ServiceRegistration
    {
        private readonly IServiceRegistry _registry;
        private readonly Transform _parent;
        private readonly FPSController _fpsController;
        private readonly Crosshair _crosshair;

        /// <summary>RegisterCore 中创建的场地（EnvironmentField），供启动器注入训练流程控制器。</summary>
        public EnvironmentField Environment { get; private set; }

        // 2026-10-20 修复（F6）：玩家受击处理器缓存，重复注册时先退订再订阅，避免用 `=` 整体覆盖清掉 HUD 的订阅。
        private static Action<Target.PlayerDamageInfo> _playerDamagedHandler;

        public ServiceRegistration(IServiceRegistry registry, Transform parent, FPSController fpsController, Crosshair crosshair)
        {
            _registry = registry;
            _parent = parent;
            _fpsController = fpsController;
            _crosshair = crosshair;
        }

        public void RegisterAll()
        {
            RegisterData();
            RegisterCore();
            RegisterTraining();
            RegisterFeatures();
        }

        // ========== Data 层 ==========
        private void RegisterData()
        {
            // 设置仓库
            var settingsRepo = new JsonRepository<GameSettings>("settings.json");
            _registry.RegisterInstance<IRepository<GameSettings>>(settingsRepo);

            // 训练记录仓库
            var sessionCollectionRepo = new JsonRepository<SessionCollection>("sessions.json");
            var sessionRepo = new SessionRepository(sessionCollectionRepo);
            _registry.RegisterInstance<ISessionRepository>(sessionRepo);

            // 配置加载器
            var configLoader = new ConfigLoader(settingsRepo);
            _registry.RegisterInstance<IConfigLoader>(configLoader);
        }

        // ========== Core 层 ==========
        private void RegisterCore()
        {
            // 输入服务
            var input = new InputService();
            _registry.RegisterInstance<IInputService>(input);

            // 音频服务（程序化音效，零外部资源依赖）
            var audioGo = new GameObject("AudioService");
            audioGo.transform.SetParent(_parent);
            var audio = audioGo.AddComponent<AudioService>();
            var cfg = _registry.Resolve<IConfigLoader>();
            var settings = cfg != null ? cfg.LoadSettings() : new GameSettings();
            audio.SetMasterVolume(settings.MasterVolume);
            // 2026-10-21：注册 GameSettings 单例（加载即 Sanitize），供下游经 Resolve<GameSettings> 取用
            //（如 GadgetController.Bind 需要），否则启动即 InvalidOperationException：未注册服务。
            _registry.RegisterInstance<GameSettings>(settings);
            _registry.RegisterInstance<IAudioService>(audio);

            // 射击服务（注入音效服务，开火/命中时反馈）
            var shooting = new ShootingService(audio);
            _registry.RegisterInstance<IShootingService>(shooting);

            // FPS 控制器（MonoBehaviour）—— 必须先建，武器服务需要它取相机位姿
            var controller = _fpsController != null ? _fpsController : CreateFPSController();
            _registry.RegisterInstance<IFPSController>(controller);

            // 玩家生命值（被攻击型靶扣减；HUD 实时显示）。纯数据单例，无需额外 GO。
            var playerHealth = new PlayerHealth(100f);
            _registry.RegisterInstance<IPlayerHealth>(playerHealth);

            // 攻击型靶对外接线：玩家位置 + 扣血回调 + 红色曳光绘制 + 玩家闪避面（速度/姿态）。
            // 后两者供 AggressiveFireModel 判定"玩家有多难被打中"（计划 6.4-1 命中率模型）。
            Target.PlayerTransform = controller.CameraTransform;
            // M1 镜像靶：同一处把控制器一并注入，供镜像/反镜像行为读取玩家水平速度。
            Target.PlayerController = controller;
            // 2026-10-20 修复（F6）：此前用 `=` 整体覆盖，重复注册（重复 Bootstrap）会把 HUD 经 `+=`
            // 订阅的受击处理清掉（双轨隐患）。改为先退订自身再订阅，保证本处理器恰好一条、且不吞掉其它订阅者。
            _playerDamagedHandler = info =>
            {
                float before = playerHealth.Hp;
                bool dead = playerHealth.TakeDamage(info.Amount);
                float lost = before - playerHealth.Hp;
                string src = info.Source == Target.PlayerDamageSource.Collision ? "撞击" : "枪击";
                float dist = Target.PlayerTransform != null
                    ? Vector3.Distance(info.OriginWorldPos, Target.PlayerTransform.position) : 0f;
                GameDebugger.Event("Combat",
                    $"受击({src}) -{lost:0.#}  距{dist:0.#}m  HP={Mathf.CeilToInt(playerHealth.Hp)}/{Mathf.CeilToInt(playerHealth.MaxHp)}" +
                    (dead ? "  致死" : ""));
            };
            Target.OnPlayerDamaged -= _playerDamagedHandler;
            Target.OnPlayerDamaged += _playerDamagedHandler;
            playerHealth.OnDeath += () => GameDebugger.Event("Combat", $"玩家阵亡 (HP<=0)");
            // 第 4 参是曳光寿命（秒）：命中=0.30 长弹道、指示=0.12 短亮线（Target.FireAtPlayer 已分情况传入）。
            Target.OnEnemyTracer = (from, to, color, dur) => EnemyTracer.DrawTracer(from, to, color, dur, EnemyTracer.TracerWidth);
            Target.PlayerSpeedProvider = () => (controller as FPSController) != null
                    ? ((FPSController)controller).HorizontalSpeed : 0f;
            Target.PlayerStanceProvider = () => controller != null ? controller.CurrentStance : Stance.Stand;
            // 2026-10-20 战术对抗：敌人扔手雷打提前量需要玩家速度的**向量**——
            // 只有标量算不出该往哪偏，敌人会直接朝玩家当前位置扔（永远打不中移动中的玩家）。
            Target.PlayerVelocityProvider = () => (controller as FPSController) != null
                    ? ((FPSController)controller).HorizontalVelocity : Vector3.zero;

            // 地面 + 网格参照（让 3D 空间有落地感，移动/跳跃才"看得见"）；
            // 并预先摆一轮掩体，使主菜单本身就是有内容的场景（开局 StartTraining 会 Clear 重建）。
            // 基建抽到 EnvironmentBuilder，与注册逻辑解耦。
            new EnvironmentBuilder(_parent).Build();
            Environment = new EnvironmentField(_parent);
            Environment.BuildArena(controller.CameraTransform.position, 0f);

            // 武器服务（在射击之上叠加枪械特性：射速/伤害/后座/抖动/弹道；被 TrainingSession 订阅事件）
            var weapon = new WeaponService(shooting, audio, controller);
            _registry.RegisterInstance<IWeaponService>(weapon);

            // 2026-10-12 子弹命中点贴点（墙壁/障碍物/地面/树冠）：
            // WeaponService 早已发出 OnShotImpact 事件但从未被订阅——本类本应负责接线。
            // 单例 MonoBehaviour + 5 秒寿命 + 末段 1 秒淡出。命中靶体不贴（靶本身有反馈）。
            var impactDecalGo = new GameObject("ImpactDecalSystem");
            impactDecalGo.transform.SetParent(_parent);
            var impactDecal = impactDecalGo.AddComponent<ImpactDecalSystem>();
            _registry.RegisterInstance<IImpactDecalSystem>(impactDecal);
            // 仅"未命中靶体"的命中点贴（环境掩体 / 意外层）；Show 内部会过滤 >200m 落空与零法线。
            weapon.OnShotImpact += (point, normal, isHit, dist) =>
            {
                if (!isHit) impactDecal.Show(point, normal, dist);
            };

            // 时间服务
            var time = new TimeService();
            _registry.RegisterInstance<ITimeService>(time);

            // 准星（MonoBehaviour）：启动时即套用已保存的准星定制配置（与设置页同源）
            var crosshair = _crosshair != null ? _crosshair : CreateCrosshair();
            var savedCrosshair = cfg != null ? cfg.LoadSettings().Crosshair : null;
            crosshair.ApplyConfig(savedCrosshair != null ? savedCrosshair : new CrosshairConfig());
            _registry.RegisterInstance<ICrosshair>(crosshair);
        }

        // ========== Training 层 ==========
        private void RegisterTraining()
        {
            var controller = _registry.Resolve<IFPSController>();
            var origin = controller != null ? controller.CameraTransform : null;

            // 靶体对象池（parent=null：靶体置于世界坐标，避免随相机移动，使掩体遮挡有意义）
            var targetPool = new TargetPool(null, null);
            _registry.RegisterInstance<ITargetPool>(targetPool);

            // 靶体生成器（注入会话时钟：靶的反应计时与之同源——暂停期间不计时，
            // 且与模式侧 1.2s 瞬现窗口口径自洽；2026-10-18 修复暂停污染反应时）
            var spawner = new TargetSpawner(targetPool, origin, _registry.Resolve<ITimeService>());
            _registry.RegisterInstance<ITargetSpawner>(spawner);

            // 计分系统
            var scoring = new ScoringSystem();
            _registry.RegisterInstance<IScoringSystem>(scoring);

            // ---- 2026-10-20 战术对抗：投掷物与拾取物系统 ----
            // 两者都要同时结算玩家（Core.IPlayerHealth）与靶体（Training.ITarget），
            // 故落 Training 层；每帧由 TrainingLoopController 在会话门控之后驱动（暂停即冻结）。
            // 必须在训练会话之前创建：会话要订阅手雷击杀事件（否则 CS0841「先使用后声明」）。
            var throwableGo = new GameObject("ThrowableSystem");
            throwableGo.transform.SetParent(_parent);
            var throwables = throwableGo.AddComponent<ThrowableSystem>();
            throwables.Init(_registry.Resolve<IPlayerHealth>(), _registry.Resolve<IAudioService>());
            // 手雷自伤开关（设置项）：默认开；设置缺失/损坏时按"开"处理（与旧行为一致）
            var cfg = _registry.Resolve<IConfigLoader>();
            var saved = cfg != null ? cfg.LoadSettings() : null;
            throwables.SelfDamageEnabled = saved == null || saved.GrenadeSelfDamage;
            _registry.RegisterInstance<IThrowableSystem>(throwables);

            var pickupGo = new GameObject("PickupSystem");
            pickupGo.transform.SetParent(_parent);
            var pickups = pickupGo.AddComponent<PickupSystem>();
            pickups.Init(_registry.Resolve<IPlayerHealth>(), _registry.Resolve<IAudioService>());
            _registry.RegisterInstance<IPickupSystem>(pickups);

            // 训练会话
            var weapon = _registry.Resolve<IWeaponService>();
            var sessionRepo = _registry.Resolve<ISessionRepository>();
            // 瞄准采样器（M3）：单例——TrainingLoopController 主循环喂帧、TrainingSession.Start/End 管生命周期
            var aimCollector = new AimSampleCollector();
            _registry.RegisterInstance<IAimSampleCollector>(aimCollector);
            // 手雷击杀入账（不进命中率分母）
            var session = new TrainingSession(scoring, sessionRepo, weapon, aimCollector, throwables);
            _registry.RegisterInstance<ITrainingSession>(session);

            // 注册 4 种训练模式（通过工厂，按需注入依赖）
            var time = _registry.Resolve<ITimeService>();
            _registry.RegisterFactory<StaticTargetMode>(_ =>
                new StaticTargetMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<FlickTargetMode>(_ =>
                new FlickTargetMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<TrackTargetMode>(_ =>
                new TrackTargetMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<LongRangeTrackMode>(_ =>
                new LongRangeTrackMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<ReactionTargetMode>(_ =>
                new ReactionTargetMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<ComprehensiveMode>(_ =>
                new ComprehensiveMode(spawner, scoring, time, controller));
            _registry.RegisterFactory<HostageRescueMode>(_ =>
                new HostageRescueMode(spawner, scoring, time, controller));
            // 2026-10-20 战术对抗 · 大乱斗
            _registry.RegisterFactory<SkirmishMode>(_ =>
                new SkirmishMode(spawner, scoring, time, controller));

            // 敌人 AI 中枢：静态持有战术系统引用（对象池创建靶体时 DI 尚未就绪，
            // 与 Target.PlayerTransform 同一套静态注入惯例）
            var directorGo = new GameObject("EnemyDirector");
            directorGo.transform.SetParent(_parent);
            directorGo.AddComponent<EnemyDirector>().Bind(throwables, pickups, weapon);
        }

        // ========== Features 层 ==========
        private void RegisterFeatures()
        {
            // 灵敏度换算
            _registry.RegisterInstance<ISensitivityConverter>(new SensitivityConverter());

            // 训练计划执行器
            _registry.RegisterInstance<ITrainingPlanRunner>(new TrainingPlanRunner());

            // 自测评估（注入记录仓库：分数一律来自真实历史记录，不再用随机数占位）
            _registry.RegisterInstance<ISelfAssessmentService>(
                new SelfAssessmentService(_registry.Resolve<ISessionRepository>()));

            // 标准化自测：档案独立存档（selftests.json），与训练流水 sessions.json 分开——
            // 流水模式混杂不可比，只有"每次同题"的体检档案才能纵向对比。
            // 注入 ApplyScores 作为启动迁移：存档分数快照按当前锚点公式幂等重算，
            // 公式调整后旧档自动跟随（否则雷达现算口径与存档快照口径打架）。
            var selfTestRepo = new SelfTestRepository(new JsonRepository<SelfTestCollection>("selftests.json"),
                r => SelfTestController.ApplyScores(r));
            _registry.RegisterInstance<ISelfTestRepository>(selfTestRepo);
            _registry.RegisterInstance(new SelfTestController(_registry, selfTestRepo, _registry.Resolve<IScoringSystem>()));

            // 数据导出
            _registry.RegisterInstance<IDataExportService>(new DataExportService());

            // 玩家战术道具控制器（手雷/烟雾，2026-10-20）。
            // 先建壳再注入：ITrainingHUD 要等 UI 注册完才存在，Bind 由 TrainingLoopController 在构造期完成。
            _registry.RegisterInstance(new GadgetController());
        }

        // ========== 辅助：创建 MonoBehaviour 服务 ==========
        private FPSController CreateFPSController()
        {
            var go = new GameObject("FPSController");
            go.transform.SetParent(_parent);
            // 出生在地面之上：地面顶面在 y=0，胶囊高 1.8、中心在 transform，故中心 y=0.9 时底部正好贴地。
            go.transform.position = new Vector3(0f, 0.9f, 0f);
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;

            // 相机放进子物体 "CameraRig"，不翻转（localRotation 恒等）。
            // 2026-10-09 更正：Unity 相机视线方向就是 cam.transform.forward（+Z），
            // 之前"相机看本地 -Z"的前提是误解，Ry(180) 翻转约定导致 cam.forward 指向视线
            // 反方向，迫使移动/出弹/靶生成/标记各处各自取负补偿，符号层层反转，
            // 表现为 W/S 前后颠倒、子弹背向视线。移除翻转后：玩家 forward == cam.forward
            // == 视线方向，全链路统一 +Z，无需任何取负。
            // 注意：相机仍不挂玩家 GO 本体 —— FPSController 每帧重写 GO rotation，子物体隔离更安全。
            var rig = new GameObject("CameraRig");
            rig.transform.SetParent(go.transform, false);  // worldPositionStays=false：重置 localPosition 为零，
                                                            // 否则 rig 留在世界原点导致 localY=-0.9（相机低于玩家脚部）。
            rig.transform.localRotation = Quaternion.identity;
            var cam = rig.AddComponent<Camera>();
            cam.tag = "MainCamera";
            // 远裁面拉到 2000（与地面边长一致），否则地面四角被裁掉、世界边缘"缺一块"。
            cam.farClipPlane = 2000f;
            cam.nearClipPlane = 0.05f;
            rig.AddComponent<AudioListener>();

            var ctrl = go.AddComponent<FPSController>();
            return ctrl;
        }

        private Crosshair CreateCrosshair()
        {
            var go = new GameObject("Crosshair");
            go.transform.SetParent(_parent);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(40, 40);   // 容器尺寸；子元素按中心锚点定位，不随此值缩放
            go.AddComponent<CanvasGroup>();
            // 注意：容器上不再挂 Image —— 旧实现会在屏幕中心渲染一个绿色方块盖住画面
            var crosshair = go.AddComponent<Crosshair>();
            crosshair.Hide();
            return crosshair;
        }
    }
}
