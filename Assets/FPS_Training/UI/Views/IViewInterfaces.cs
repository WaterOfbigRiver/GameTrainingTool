using System;
using System.Collections.Generic;
using FPS_Training.Core.Character;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using FPS_Training.Features.Assessment;
using FPS_Training.Training.Scoring;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 主菜单视图
    /// </summary>
    public interface IMainMenuView : IView
    {
        event Action OnStartTraining;
        event Action OnOpenPlans;
        event Action OnOpenStats;
        event Action OnOpenSettings;
        event Action OnOpenAbout;
        /// <summary>打开配装（背包）：开局前可选 2 把长枪</summary>
        event Action OnOpenLoadout;
        event Action OnQuit;
        /// <summary>打开帮助 / FAQ 页（短板 #19 / 主线 B）</summary>
        event Action OnOpenHelp;

        // ===== M2 按游戏预设联动（主菜单选择器） =====
        /// <summary>绑定目标游戏候选（库内全部预设）与当前选中 id（空 = 不联动）。视图内部经 Localization.Tr(profile.DisplayName) 显示。</summary>
        void BindGameProfile(IReadOnlyList<GameProfile> profiles, string selectedId);
        /// <summary>下拉切换目标游戏（"" = 不联动）；接线层写 GameSettings.TargetGameProfileId 并持久化。</summary>
        event Action<string> OnGameProfileSelected;
        /// <summary>「一键套用」：接线层按 TargetGameProfileId 套用灵敏度/FOV/计划/目标游戏。</summary>
        event Action OnApplyGameProfile;
        /// <summary>套用反馈 toast（文案由接线层经本地化生成；视图 3 秒后自动清空）。</summary>
        void ShowApplyFeedback(string message);
    }

    /// <summary>
    /// 训练 HUD 视图
    /// </summary>
    public interface ITrainingHUD : IView
    {
        void UpdateScore(TrainingScore score);
        void UpdateTimer(float elapsedSec);
        /// <summary>设置本局总时长（秒）。&gt;0 时计时显示为倒计时（最后 10 秒变红），&lt;=0 时保持正计时。</summary>
        void SetTimerDuration(float totalSec);
        /// <summary>刷新剩余靶体数量（HUD 实时显示当前场上靶数；totalQuota&gt;0 时显示"活靶/总配额"）</summary>
        void UpdateRemaining(int remaining, int totalQuota);
        /// <summary>标准化自测局的"剩余"显示：5/10（30_1）——活靶/场上最大同场（该项目第 N 轮、每轮 30 靶）。
        /// 仅自测局调用；普通训练局走 <see cref="UpdateRemaining"/>。</summary>
        void UpdateRemainingSelfTest(int alive, int maxActive, string roundTag);
        /// <summary>刷新当前连击数（HUD 实时显示连续命中）</summary>
        void UpdateCombo(int combo);
        void ShowResult(TrainingSessionResult result, int? bestScore = null);
        void HideResult();
        /// <summary>隐藏结算面板并清空缓存的上局结果（新一局开始时调用，防止旧结算被 ReopenResult 重新弹出）。</summary>
        void ClearResult();
        void ApplyHudConfig(System.Collections.Generic.List<HudComponentConfig> config);
        void SetPaused(bool paused);
        void SetWeapon(string weaponName);
        void SetScenePrompt(string text);
        /// <summary>刷新目标进度提示（Goal 类模式显示"目标 击杀 12/30"）；传空串则隐藏该行。</summary>
        void SetGoalProgress(string text);

        /// <summary>刷新倍镜状态：aiming=true 时显示当前倍率（mag，0 表示未开镜），vignette 控制暗角遮罩。</summary>
        void SetScope(float magnification, bool aiming, bool vignette);

        /// <summary>构建底部武器栏（背包方框）：列出配装槽位与对应数字键，并高亮当前武器</summary>
        void SetWeaponSlots(FPS_Training.Data.Models.WeaponDef[] slots, int activeIndex);

        /// <summary>切换高亮：数字键换枪后更新底部武器栏的当前武器（0 基索引）</summary>
        void SetActiveWeapon(int activeIndex);

        /// <summary>
        /// 更新底部武器栏旁的"换枪键位提示"文案。
        /// 槽位直选键方案（数字键/F1-F4/小键盘）与回切键（Q/E/Tab…）都可在设置里改，
        /// 提示必须由当前设置生成，写死在 BuildUI 里会与实际键位不一致。
        /// </summary>
        void SetWeaponSwitchHint(string text);

        /// <summary>刷新弹药：弹匣内 / 弹匣容量 / 备弹（近战武器传 inMag=0、reserve=0）</summary>
        void SetAmmo(int inMag, int magSize, int reserve);

        /// <summary>刷新换弹状态：reloading=true 时显示进度（0~1）与"换弹中"</summary>
        void SetReloading(bool reloading, float progress01);

        /// <summary>近战（匕首）就绪度显示：active=true 时用进度条显示挥砍冷却就绪度（0~1），并在标签显示连击</summary>
        void SetMeleeCooldown(bool active, float progress01);

        /// <summary>近战连击段数（0 表示无连击），供标签"匕首 · 连击 xN"显示</summary>
        void SetMeleeCombo(int combo);

        /// <summary>刷新姿态标识（由主循环下发，形如"姿态: 站 / 蹲 / 趴"）。
        /// 蹲/趴此前没有任何视觉反馈，玩家只能靠猜当前处于哪种姿态，故补一个常驻标识。</summary>
        void SetStance(string label);

        // ===== 战术对抗：战术道具（2026-10-20） =====
        /// <summary>刷新手雷/烟雾弹/血包/子弹盒持有数（四项都 ≤0 时视图自行隐藏该行）。</summary>
        void SetGadgets(int grenades, int smokes, int healthPacks, int ammoBoxes);
        /// <summary>下发四格实际单键绑定（手雷/烟雾/血包/子弹盒），替换旧版写死的 Ctrl+1/2/3/4 标签。</summary>
        void SetGadgetKeys(string grenade, string smoke, string health, string ammo);
        void ToggleBackpack();   // 背包栏折叠/展开（B 键，2026-10-22 背包栏重构）
        void SetPickupPrompt(string text);   // 地面拾取提示（「按 E 拾取 ×」；null=隐藏）
        /// <summary>
        /// 战术提示条（"手雷！"预警 / "没有手雷了" / "捡到手雷"）。
        /// 传空串即隐藏。由 GadgetController 计时控制存续，本视图不负责计时。
        /// </summary>
        void SetGadgetAlert(string text);

        /// <summary>刷新玩家生命值（被攻击型靶扣减）：hp/maxHp 当前与上限，HUD 显示血条与数值</summary>
        void SetPlayerHealth(float hp, float maxHp);

        /// <summary>把当前灵敏度同步到暂停面板的快捷滑块（打开暂停菜单时调用）</summary>
        void BindQuickSensitivity(float sensitivity);

        /// <summary>暂停内快捷调节灵敏度：训练中途即可微调，无需回主菜单</summary>
        event Action<float> OnQuickSensitivityChanged;

        /// <summary>暂停面板"继续训练"（暂停切换本体走 ESC：OnPausePressed → OnEscape，顶栏无暂停按钮）</summary>
        event Action OnResumeRequested;
        event Action OnRestartRequested;
        /// <summary>C9 主动结束：结束本局并弹出结算面板（与"退出到主菜单"的抑制结算路径区分）</summary>
        event Action OnFinishRequested;
        event Action OnQuitRequested;
        event Action OnOpenStatsRequested;
        event Action OnOpenBrowserRequested;

        /// <summary>计划串场（2026-10-18）：结算面板"下一步"——由 TrainingFlowController 推进到计划下一步</summary>
        event Action OnNextStepRequested;

        /// <summary>计划串场结算：显示/隐藏结算面板"下一步"按钮（非计划局保持隐藏）</summary>
        void SetPlanAdvanceVisible(bool visible);
    }

    /// <summary>
    /// 设置面板视图
    /// </summary>
    public interface ISettingsPanel : IView
    {
        void BindSettings(GameSettings settings);
        void BindConverter(FPS_Training.Features.Sensitivity.ISensitivityConverter converter);

        /// <summary>注入准星服务，使设置页"准星"分区的改动可实时作用于准星</summary>
        void BindCrosshair(ICrosshair crosshair);
        event Action<GameSettings> OnSettingsChanged;
    }

    /// <summary>
    /// 成绩统计视图
    /// </summary>
    public interface IStatsPanel : IView
    {
        void BindRecords(System.Collections.Generic.IReadOnlyList<SessionRecord> records);
        void BindTrend(System.Collections.Generic.IReadOnlyList<SessionRecord> trendData);
        /// <summary>绑定多维画像（雷达图 + 维度行 + 诊断处方）。合并自测评估页后，成绩页的"测量"区由它驱动。</summary>
        void BindProfile(AssessmentReport report);
        /// <summary>绑定标准化自测结果：本次 / 上次 / 最佳 / 累计次数 + 短板诊断处方。current 为 null 时只显示历史诊断。</summary>
        void BindSelfTest(SelfTestRecord current, SelfTestRecord previous, SelfTestRecord best, int count, AssessmentAdvice advice);
        event Action<string> OnModeFilterChanged;
        /// <summary>打开本地排行榜（参数为模式 id；null = 全部）。成绩统计页入口。</summary>
        event Action<string> OnOpenLeaderboard;
        /// <summary>开始一轮标准化自测（2026-10-18 六项目版：6 项 × 3 轮 × 每轮 30 靶，约 10~20 分钟）—— 合并后入口在成绩页</summary>
        event Action OnStartSelfTest;
        /// <summary>按处方直接开始推荐训练（参数为推荐模式 id）</summary>
        event Action<string> OnStartRecommended;
        /// <summary>清空全部历史训练记录（视图内做两阶段确认后才触发）</summary>
        event Action OnClearRequested;
    }

    /// <summary>
    /// 训练计划选择视图
    /// </summary>
    public interface IPlanSelectionView : IView
    {
        void BindPlans(System.Collections.Generic.IReadOnlyList<TrainingPlanDefinition> plans);
        /// <summary>M2：绑定推荐训练计划 id（GameProfileApplier 套用预设时记录）；匹配的卡片显示「推荐」徽标，空 = 无推荐。</summary>
        void BindRecommendedPlanId(string planId);
        event Action<string> OnSelectPlan;
    }

    /// <summary>
    /// 关于页视图：项目信息 + 隐私声明 + 免责声明
    /// </summary>
    public interface IAboutView : IView
    {
        event Action OnBackRequested;
    }

    /// <summary>
    /// 训练场景浏览器（Scenario/Task 任务库浏览）
    /// 列出全部训练任务，支持按技能分类筛选、查看个人 PB、启动训练
    /// </summary>
    public interface IScenarioBrowserView : IView
    {
        void BindScenarios(IReadOnlyList<TrainingScenario> scenarios, ISessionRepository repo);
        /// <summary>注入设置对象：人质局劫匪人数步进控件直接读写并触发 OnScenarioSettingsChanged 持久化（2026-10-20）。</summary>
        void BindSettings(GameSettings settings);
        event Action<TrainingScenario> OnPlayScenario;
        event Action<string> OnOpenLeaderboard;
        event Action OnBackRequested;
        /// <summary>训练库内改动了持久化设置（劫匪人数等），宿主应 SaveSettings。</summary>
        event Action OnScenarioSettingsChanged;
    }

    /// <summary>
    /// 配装（背包）视图：开局前选择 2 把长枪（手枪/匕首为固定槽位展示）。
    /// 只有配装内的槽位能在训练中用数字键切换。
    /// </summary>
    public interface ILoadoutView : IView
    {
        /// <summary>绑定当前配装与待开始的场景（用于"确定并开始"回传）</summary>
        void Bind(LoadoutConfig loadout, TrainingScenario scenario);

        /// <summary>
        /// 下发"换弹时长"用于卡片展示：overrideSec &gt; 0 时武器卡显示该值（设置全局覆盖），
        /// &lt;= 0 时显示武器自带 ReloadSec。避免卡片写 1.2s、实战却是设置里的 3s。
        /// </summary>
        void SetReloadDuration(float overrideSec);

        /// <summary>变更长枪槽（slotIndex: 0=长枪1, 1=长枪2）</summary>
        event Action<int, string> OnSlotChanged;

        /// <summary>确定配装并开始（回传待开始的场景）</summary>
        event Action<TrainingScenario> OnConfirm;

        event Action OnBackRequested;
    }

    /// <summary>
    /// 本地排行榜（按「总榜 / 按日 / 按周」筛选；禁联网，仅本地记录）
    /// - 总榜：该模式历史最佳成绩（分数降序）。
    /// - 按日 / 按周：周期聚合（最佳 / 均值 / 局数 / 波动），并给趋势与稳定度分析。
    /// </summary>
    public interface ILeaderboardView : IView
    {
        void BindLeaderboard(string modeId, System.Collections.Generic.IReadOnlyList<SessionRecord> records);
        event Action OnBackRequested;
    }

    /// <summary>
    /// 对局倒计时过渡界面（Pre-run Countdown）
    /// 正式进入 3D 世界前展示 3-2-1-Go 与任务名，可取消返回浏览器
    /// </summary>
    public interface ICountdownView : IView
    {
        void Begin(TrainingScenario scenario);
        event Action<TrainingScenario> OnCountdownFinished;
        event Action OnCancel;
    }

    /// <summary>
    /// 启动闪屏（Splash）：资源加载过渡，结束后回调
    /// </summary>
    public interface ISplashView : IView
    {
        void Begin();
        event Action OnSplashDone;
    }

    /// <summary>
    /// 新手引导（Onboarding）：首次启动采集 DPI / 目标游戏 / 灵敏度，
    /// 写入 GameSettings（与全局设置共用同一数据源）
    /// </summary>
    public interface IOnboardingView : IView
    {
        void BindSettings(GameSettings settings);
        void BindConverter(FPS_Training.Features.Sensitivity.ISensitivityConverter converter);
        event Action<GameSettings> OnOnboardingComplete;
        event Action OnSkip;
    }
}
