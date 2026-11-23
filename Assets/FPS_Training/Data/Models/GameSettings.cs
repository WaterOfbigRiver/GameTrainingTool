using System;
using System.Collections.Generic;
using UnityEngine;
using FPS_Training.Data;
using FPS_Training.Data.Persistence;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 全局游戏设置
    /// </summary>
    [Serializable]
    public class GameSettings : SaveDataBase
    {
        public float MasterVolume = 1.0f;
        public float MouseSensitivity = 1.0f;   // 鼠标 X 轴灵敏度倍率（以 cs2 等效值存储，与灵敏度换算共用）
        public float MouseSensitivityY = 1.0f;  // 鼠标 Y 轴灵敏度倍率（默认 1 = 与 X 一致；真实 FPS 常将纵向调低）
        public bool MouseSmoothing = false;      // 鼠标平滑开关：false=RAW 原始输入（真实 FPS 默认），true=一阶低通
        public float MouseSmoothingAmount = 0.5f;// 平滑强度 0~1（越大越跟手滞后），仅 MouseSmoothing=true 时生效
        public int ResolutionX = 1920;
        public int ResolutionY = 1080;
        public bool Fullscreen = true;
        // 2026-10-15：FOV 语义 = 水平视野（主流 FPS 惯例），FPSController.SetFOV 负责换算成 Unity 的垂直视野
        public float FOV = 90.0f;
        public float TrainingDurationSec = 60f;   // 训练默认时长（秒）；各场景可在 ScenarioLibrary 中按模式覆盖
        public float ComprehensiveDurationSec = 300f;   // 综合训练时长（秒），默认 5 分钟；可在设置页自定义，综合模式优先取此值
        public int DPI = 800;                    // 鼠标 DPI（与灵敏度换算 / 新手引导共用同一数据源）
        public string SensitivityGameId = "cs2";  // 当前所选目标游戏（cs2/valorant/deltaforce/apex）
        public string Language = "zh-CN";          // 界面语言；缺省简体中文（可选 14 种：zh-CN/zh-TW/en/ja/ko/ru/de/fr/pt-BR/es/it/nl/pl/tr）
        // UI 字体套 id（2026-10-17 新增，0.4.0 收敛为三套纯内置套）：sans=现代黑体 / serif=古典宋体 / jpserif=日式明朝，
        // 与 UITheme.FontPacks 注册表对齐；Sanitize 对未知 id 回落默认套（防手改存档后字体失效）。
        public string UiFontPackId = "sans";

        // ===== M2 按游戏预设联动（2026-10-17 新增） =====
        // 目标游戏 id（cs2/apex/valorant/deltaforce，与 gameprofiles.json 对齐）；空 = 未联动（不叠加场景参数）。
        // 主菜单选择器写入并随设置持久化；Sanitize 对库内不存在的 id 置空（外置 JSON 事后被移除也不残留幽灵引用）。
        public string TargetGameProfileId = "";
        // 套用预设时记录的推荐训练计划 id（训练计划页据此显示「推荐」徽标，不自动开训）；空 = 无推荐。
        public string RecommendedPlanId = "";

        // ===== 拯救人质 · 劫匪人数（2026-10-20 训练库自定义） =====
        // 训练库选中人质场景时用步进控件写入并随设置持久化；0 = 沿用场景默认（GoalValue）。
        // 生效口径：HostageRescueMode 的匪徒数 = EndRule.GoalValue，开局组装点（ScenarioToConfig）
        // 在克隆副本上把 GoalValue 覆盖为此值（UI 侧已按 [1, TargetCount-1] 钳制，保证无辜者 ≥1）。
        public int HostageTerroristCount = 0;

        // ===== 战斗：换弹时长与备弹（2026-10-10 新增） =====
        // 换弹时长：>0 时全局覆盖所有武器；<=0 表示"按武器自带 ReloadSec"（保留手枪快/机枪慢的差异）。
        // 2026-10-15 收口：设置页滑块范围定为 0.2~5 秒、默认 1 秒（Sanitize 同样钳到 [0.2,5]），
        // 不再提供"0=按武器自带"档——玩家反馈 0 档语义含糊（看不到实际时长），统一为显式秒数。
        public float ReloadSecOverride = 1f;   // 默认 1 秒（设置页"弹药与换弹"可调，范围 0.2~5 秒）

        // ===== 手柄（2026-10-21，见《手柄输入接入方案设计文档_20261020.md》§6-6）=====
        // 输入模式："KeyboardMouse" / "Gamepad" / "Auto"（默认 Auto：插上手柄即生效、拔掉回键鼠）
        public string InputMode = "Auto";
        public string GamepadProfile = "Xbox";     // "Xbox" | "PlayStation"（只换按钮序号表）
        public float GamepadLookSensX = 1f;        // 手柄视角灵敏度 X（0.1~5），独立于鼠标灵敏度
        public float GamepadLookSensY = 1f;
        public bool GamepadInvertY = true;         // 右摇杆 Y 反转（推上 = 看上）
        public float GamepadDeadzoneLeft = 0.15f;  // 左摇杆死区（径向，0~0.5）
        public float GamepadDeadzoneRight = 0.08f; // 右摇杆死区（视角需更灵敏）
        // 自动换弹：弹匣打空时是否自动开始换弹（关闭后必须手动按换弹键 R/自定义键）。
        // 默认开（真实 FPS 惯例）；关掉用于练"空仓管理 / 手动换弹节奏"。手动按换弹键不受此开关影响。
        public bool AutoReload = true;
        public int ReserveAmmoLongGun = 250;   // 长枪备弹（步枪/冲锋枪/机枪/狙击/霰弹）
        public int ReserveAmmoSidearm = 50;    // 短枪备弹（手枪）
        // 霰弹枪可调（2026-10-14）：弹匣容量与单发弹丸（碎片）数，设置页"弹药与换弹"可调。
        public int ShotgunMagSize = 10;        // 霰弹枪弹匣容量（默认 10；武器自带默认同为 10）
        public int ShotgunPellets = 16;        // 霰弹枪单发弹丸（碎片）数（默认 16，>0 覆盖原硬编码 8）
        public bool MeleeDashEnabled = true;     // 匕首攻击是否带"突进冲刺"（false=原地劈砍，不位移）

        // 后坐强度：0=无后坐（完全压住），1=武器默认，2=双倍后坐。设置页"弹药与换弹"→"后坐强度"控制（由 WeaponService 应用）。
        public float RecoilStrength = 1f;

        // 抖动倍率（2026-10-15，设置页"后坐力与抖动"子面板可调）：呼吸手抖（SwayAmplitudeDeg）
        // 与随机弹道散布（SpreadDeg）的整体倍率。0=无抖动（纯机械弹道），1=武器默认，最大 3。
        // 与 RecoilStrength 独立：后者只缩放开火后坐（上爬/水平随机/随机环），不碰呼吸抖动与基础散布。
        public float RecoilJitterScale = 1f;
        public string JumpBinding = "Space";      // 跳跃键绑定：Space/LeftShift/LeftControl/C/MiddleMouse（避开 W+Space 键盘冲突）
        public string MeleeTriggerBinding = "RightMouse";  // 近战/滑铲触发键：RightMouse/MiddleMouse/V/F/C（默认右键；可设 PUBG 风格键盘键）
        // 2026-10-14：蹲/趴默认对调为「Z=蹲下、C=趴下」，对齐 PUBG/三角洲等主流战术射击的默认手感。
        public string CrouchBinding = "Z";        // 蹲下键：Z/C/LeftControl/LeftShift/X/V/B（默认 Z）
        public string ProneBinding = "C";         // 趴下键：C/Z/LeftControl/X/V/B（默认 C）
        public string SprintBinding = "LeftShift"; // 奔跑键：LeftShift/LeftControl/LeftAlt（默认左Shift）
        public string ReloadBinding = "R";        // 换弹键：R/F/E/G/X（默认 R；原先硬编码 KeyCode.R，现可自定义）
        public string PrevWeaponBinding = "Q";    // 回切上一次武器键：Q/E/Tab/X/V/F（默认 Q；原先硬编码 KeyCode.Q）
        public string SlotKeyScheme = "Alpha";    // 槽位直选键方案：Alpha=数字键1-4 / Function=F1-F4 / Numpad=小键盘1-4

        // ===== 战术对抗：投掷键与手雷自伤（2026-10-20） =====
        // 手雷/烟雾各占一键（不做"先选道具再投"的两段式）：乱斗里没时间切道具。
        // 可选键：G/H/T/Y/F + Mouse3/Mouse4（鼠标侧键，与既有键位体系同风格）。
        public string GrenadeBinding = "G";       // 手雷键（默认 G）
        public string SmokeBinding = "H";         // 烟雾弹键（默认 H）
        /// <summary>玩家手雷是否也炸自己。默认开（真实手感）；关掉用于新手期或纯爽局。</summary>
        public bool GrenadeSelfDamage = true;

        // ===== 训练前背包（战术道具）配置（2026-10-20 引入，2026-10-22 改为按场景记忆） =====
        // 进入训练前可对每个场景单独设定带入的道具数量；未设置的槽位 = -1 沿用模式默认（乱斗 3 手雷/2 烟雾，其余 0）。
        // 键 = 场景 DisplayName：切换场景互不影响——修复旧全局单值跨场景泄漏（对抗设的数值沾到其它场景）的问题。
        // 旧存档里的全局 loadoutGrenades/Smokes/HealthPacks 字段已移除，JsonUtility 反序列化自动忽略多余键。
        // 血包使用键（默认 V）；可在设置→弹药与换弹→战术道具里改键
        public string HealthPackBinding = "V";   // 血包使用键（默认 V；B 已让位给背包栏折叠键，2026-10-22 迁移）
        // 子弹盒使用键（默认 T）；Ctrl+4 恒可用。与手雷/烟雾/血包共用背包栏第四格按键逻辑
        public string AmmoBoxBinding = "T";      // 子弹盒使用键（默认 T；可按场景记忆、与战术道具共用设置页）

        // 开局配装（背包）：2 把长枪 + 1 把手枪 + 1 把匕首
        public LoadoutConfig Loadout = new LoadoutConfig();

        // 生成方向预告：靶体生成瞬间在屏幕边缘楔形闪光（0.4s）提示方位，帮玩家快速找到
        // 屏外/侧向新靶（默认扇形 ±70° 超出 FOV 视野，约 1/3 靶不在屏内）。属 HUD 组件配置：
        // HUD 页「重置 HUD」与高级页「恢复默认设置」都会把它还原为默认开。
        public bool ShowSpawnHint = true;

        // HUD 小组件配置（开关 / 透明度 / 偏移），与对局 HUD 共用同一数据源
        public System.Collections.Generic.List<HudComponentConfig> HudComponents =
            new System.Collections.Generic.List<HudComponentConfig>
            {
                new HudComponentConfig("status") { Enabled = true, Opacity = 1f },
                new HudComponentConfig("fps") { Enabled = false, Opacity = 1f },
                new HudComponentConfig("prompt") { Enabled = true, Opacity = 1f },
                new HudComponentConfig("crosshair") { Enabled = true, Opacity = 1f }
            };

        // 准星定制配置（与设置页"准星"分区共用同一数据源，随设置一起持久化）
        public CrosshairConfig Crosshair = new CrosshairConfig();
        public ScopeConfig Scopes = new ScopeConfig();   // 倍镜（背包镜头列表 / 瞄准灵敏度倍率 / 暗角）

        // 靶体外观（与设置页"靶体"分区共用同一数据源）；改动对下一局生成的靶生效
        public string TargetColorHex = "#FFFFFF";   // 靶体颜色
        public float TargetSizeScale = 1f;          // 靶体尺寸倍率（0.5~2）
        public Color TargetColor
        {
            get
            {
                Color c;
                if (!string.IsNullOrEmpty(TargetColorHex) && ColorUtility.TryParseHtmlString(TargetColorHex, out c)) return c;
                return Color.white;
            }
        }

        // ===== 皮肤换装（2026-10-20，见《皮肤换装系统设计文档》）=====
        // 激活皮肤 id：分别针对人物（靶体人形）/ 武器（第一人称视图模型）/ 配件。
        // 默认 "default" = 内置程序化外观（零回归）；选择持久化后由 SkinController 注入生成/装备流程。
        // 非法 / 未知 id 在运行期由 SkinStore 回落 default，不在 Sanitize 强校验（注册表加载晚于净化）。
        public string ActiveCharacterSkinId = "default";   // 人物皮肤（靶体人形：头型/服装/护甲）
        public string ActiveWeaponSkinId = "default";       // 武器皮肤（枪身材质/贴图；对应 WeaponDefinition.appearance.skinId）
        public string ActiveAccessorySkinId = "default";    // 配件皮肤（头盔/背包/倍镜/枪口，单一激活项，phase1 简化）

        public Vector2Int Resolution => new Vector2Int(ResolutionX, ResolutionY);

        /// <summary>必须存在的 HUD 组件 id（新增组件时在此登记，旧存档会自动补齐）</summary>
        private static readonly string[] RequiredHudIds = { "status", "fps", "prompt", "crosshair", "ammo" };

        // 兼容旧版 settings.json（不含 HUD 组件配置时补默认），保证 HUD 配置可持久化
        public void EnsureHudDefaults()
        {
            if (HudComponents == null || HudComponents.Count == 0)
            {
                HudComponents = new System.Collections.Generic.List<HudComponentConfig>
                {
                    new HudComponentConfig("status") { Enabled = true, Opacity = 1f },
                    new HudComponentConfig("fps") { Enabled = false, Opacity = 1f },
                    new HudComponentConfig("prompt") { Enabled = true, Opacity = 1f },
                    new HudComponentConfig("crosshair") { Enabled = true, Opacity = 1f },
                    new HudComponentConfig("ammo") { Enabled = true, Opacity = 1f }
                };
            }
            // 已有配置但缺新增组件（如 ammo）时补齐，避免旧存档永远看不到弹药
            foreach (var id in RequiredHudIds)
            {
                bool exists = false;
                foreach (var c in HudComponents)
                    if (c != null && c.Id == id) { exists = true; break; }
                if (!exists)
                    HudComponents.Add(new HudComponentConfig(id)
                    { Enabled = id != "fps", Opacity = 1f });
            }
            // 兼容旧版 settings.json（不含准星配置时补默认）
            if (Crosshair == null) Crosshair = new CrosshairConfig();
        }

        /// <summary>
        /// 加载后净化：把数值钳制到合法范围，并补齐缺失的子配置。
        /// 目的：存档被手改 / 损坏后不会静默产生非法值
        /// （典型坑：灵敏度被写成 0 → 鼠标完全不动，表现为"游戏坏了"却无报错）。
        /// </summary>
        public void Sanitize()
        {
            EnsureHudDefaults();

            MasterVolume = Mathf.Clamp01(MasterVolume);
            MouseSensitivity = Mathf.Clamp(MouseSensitivity, 0.1f, 10f);
            MouseSensitivityY = Mathf.Clamp(MouseSensitivityY, 0.1f, 10f);
            MouseSmoothingAmount = Mathf.Clamp01(MouseSmoothingAmount);
            FOV = Mathf.Clamp(FOV, 60f, 120f);   // 水平视野（2026-10-15 起语义），非 Unity 垂直 FOV
            DPI = Mathf.Clamp(DPI, 100, 20000);
            TrainingDurationSec = Mathf.Max(5f, TrainingDurationSec);
            ComprehensiveDurationSec = Mathf.Clamp(ComprehensiveDurationSec, 30f, 3600f);   // 30s~60min
            // 劫匪人数：0=沿用场景默认；非 0 时钳到 [1,60]（实际生效上限由 UI 按场景 TargetCount-1 再钳）
            if (HostageTerroristCount != 0) HostageTerroristCount = Mathf.Clamp(HostageTerroristCount, 1, 60);
            ResolutionX = Mathf.Max(320, ResolutionX);
            ResolutionY = Mathf.Max(240, ResolutionY);
            TargetSizeScale = Mathf.Clamp(TargetSizeScale, 0.5f, 2f);
            ReloadSecOverride = Mathf.Clamp(ReloadSecOverride, 0.2f, 5f);   // 0.2~5 秒（默认 1）
            // 手柄（2026-10-21）：非法值一律回落默认，避免坏存档让手柄"完全没反应"又无提示
            if (string.IsNullOrEmpty(InputMode)) InputMode = "Auto";
            if (InputMode != "KeyboardMouse" && InputMode != "Gamepad" && InputMode != "Auto") InputMode = "Auto";
            if (string.IsNullOrEmpty(GamepadProfile)) GamepadProfile = "Xbox";
            if (GamepadProfile != "Xbox" && GamepadProfile != "PlayStation") GamepadProfile = "Xbox";
            GamepadLookSensX = Mathf.Clamp(GamepadLookSensX, 0.1f, 5f);
            GamepadLookSensY = Mathf.Clamp(GamepadLookSensY, 0.1f, 5f);
            GamepadDeadzoneLeft = Mathf.Clamp(GamepadDeadzoneLeft, 0f, 0.5f);
            GamepadDeadzoneRight = Mathf.Clamp(GamepadDeadzoneRight, 0f, 0.5f);
            RecoilStrength = Mathf.Clamp(RecoilStrength, 0f, 2f);   // 0 = 无后坐，2 = 双倍
            RecoilJitterScale = Mathf.Clamp(RecoilJitterScale, 0f, 3f);   // 0 = 无抖动，3 = 三倍
            ReserveAmmoLongGun = Mathf.Clamp(ReserveAmmoLongGun, 0, 9999);
            ReserveAmmoSidearm = Mathf.Clamp(ReserveAmmoSidearm, 0, 9999);
            ShotgunMagSize = Mathf.Clamp(ShotgunMagSize, 1, 999);
            ShotgunPellets = Mathf.Clamp(ShotgunPellets, 1, 64);
            if (Loadout == null) Loadout = new LoadoutConfig();
            Loadout.Sanitize();
            if (Scopes == null) Scopes = new ScopeConfig();
            Scopes.Sanitize();
            if (string.IsNullOrEmpty(TargetColorHex)) TargetColorHex = "#FFFFFF";
            if (string.IsNullOrEmpty(ActiveCharacterSkinId)) ActiveCharacterSkinId = "default";
            if (string.IsNullOrEmpty(ActiveWeaponSkinId)) ActiveWeaponSkinId = "default";
            if (string.IsNullOrEmpty(ActiveAccessorySkinId)) ActiveAccessorySkinId = "default";
            if (string.IsNullOrEmpty(CrouchBinding)) CrouchBinding = "Z";
            if (string.IsNullOrEmpty(ProneBinding)) ProneBinding = "C";
            if (string.IsNullOrEmpty(SprintBinding)) SprintBinding = "LeftShift";
            if (string.IsNullOrEmpty(ReloadBinding)) ReloadBinding = "R";
            if (string.IsNullOrEmpty(PrevWeaponBinding)) PrevWeaponBinding = "Q";
            if (string.IsNullOrEmpty(SlotKeyScheme)) SlotKeyScheme = "Alpha";
            if (string.IsNullOrEmpty(GrenadeBinding)) GrenadeBinding = "G";
            if (string.IsNullOrEmpty(SmokeBinding)) SmokeBinding = "H";
            // 按场景背包条目健壮性：剔除无名条目（槽位值任意整数均合法——负值开局时回落模式默认，无需钳制）
            ScenarioLoadouts.RemoveAll(e => e == null || string.IsNullOrEmpty(e.scenario));
            // 2026-10-22：血包键 B→V 迁移——B 让位给背包栏折叠键（单键 B，见 InputService.IsBackpackTogglePressed），
            // 旧存档里的 "B" 在此自动迁到 "V"；Ctrl+3 组合键恒可用，不受本字段影响
            if (HealthPackBinding == "B") HealthPackBinding = "V";
            if (string.IsNullOrEmpty(HealthPackBinding)) HealthPackBinding = "V";
            if (string.IsNullOrEmpty(AmmoBoxBinding)) AmmoBoxBinding = "T";
            if (string.IsNullOrEmpty(SensitivityGameId)) SensitivityGameId = "cs2";
            // M2：目标游戏 id 完整性——未知/库内不存在（含外置 gameprofiles.json 事后被移除的残留旧 id）
            // 一律置空，避免进局叠加查不到预设产生幽灵联动；RecommendedPlanId 仅做 null 兜底
            //（消费点 PlanSelectionView 按 plan.Id 匹配显示，不匹配即不显示徽标，无校验需求）。
            if (string.IsNullOrEmpty(TargetGameProfileId) || !GameProfileLibrary.TryGet(TargetGameProfileId, out _))
                TargetGameProfileId = "";
            if (RecommendedPlanId == null) RecommendedPlanId = "";
            // 语言：已移除语言（旧存档 zh-HK）先归一到现行语言，再对非受支持项回退源语言
            // （避免存档被改成非法 locale 后界面崩坏，也避免合并繁体后老玩家被弹回简体）
            Language = Localization.NormalizeLanguage(Language);
            if (string.IsNullOrEmpty(Language) || !Localization.IsSupported(Language))
                Language = Localization.SourceLanguage;
            // UI 字体套：仅做非空兜底。合法性校验放在 Boot/UI 层（UITheme.IsKnownPack）——
            // Data 程序集不引用 UI（asmdef 分层），非法 id 由 UIRegistrationController 启动时归一。
            if (string.IsNullOrEmpty(UiFontPackId)) UiFontPackId = "sans";
        }

        // ===== 按场景记忆的训练前背包（2026-10-22）=====

        /// <summary>各场景的背包覆盖条目（键 = 场景 DisplayName，见 ScenarioLoadoutEntry）。</summary>
        public List<ScenarioLoadoutEntry> ScenarioLoadouts = new List<ScenarioLoadoutEntry>();

        /// <summary>取场景的背包覆盖；未设置过返回 null（各槽位随模式默认）。</summary>
        public ScenarioLoadoutEntry GetScenarioLoadout(string scenario)
        {
            if (string.IsNullOrEmpty(scenario)) return null;
            return ScenarioLoadouts.Find(e => e != null && e.scenario == scenario);
        }

        /// <summary>设置场景背包单槽（slot 0雷/1烟/2血）；三槽全为 -1 时移除条目保持存档干净。</summary>
        public void SetScenarioLoadout(string scenario, int slot, int value)
        {
            if (string.IsNullOrEmpty(scenario) || slot < 0 || slot > 2) return;
            var e = GetScenarioLoadout(scenario);
            if (e == null)
            {
                if (value < 0) return;   // 未设置过且想设回 -1：无事可做
                e = new ScenarioLoadoutEntry { scenario = scenario };
                ScenarioLoadouts.Add(e);
            }
            if (slot == 0) e.grenades = value;
            else if (slot == 1) e.smokes = value;
            else e.healthPacks = value;
            if (e.grenades < 0 && e.smokes < 0 && e.healthPacks < 0) ScenarioLoadouts.Remove(e);
        }
    }

    /// <summary>
    /// 准星定制配置（对齐主流练枪软件的准星维度：中心点 / 内臂 / 描边 / 扩散 / 双色）。
    /// 颜色以 #RRGGBB 字符串存储，便于 JSON 可读与设置页直接输入。
    /// </summary>
    [Serializable]
    public class CrosshairConfig
    {
        public bool ShowDot = true;         // 中心点开关
        public float DotSize = 4f;          // 中心点直径(px)
        public bool ShowArms = true;        // 四条内臂开关
        public float ArmLength = 14f;       // 臂长(px)
        public float ArmThickness = 3f;     // 臂粗(px)
        public float ArmGap = 7f;           // 臂到中心的间隙(px)
        public bool ShowOutline = true;     // 描边开关
        public float OutlineSize = 2f;      // 描边厚度(px)
        public float SpreadScale = 2f;      // 开火扩散系数：间隙增量 = spread × 该值(px)
        public string ColorHex = "#00FF00";         // 主色
        public string OutlineColorHex = "#000000";  // 描边色

        public const string DefaultColorHex = "#00FF00";
        public const string DefaultOutlineHex = "#000000";

        public Color Color => ParseHex(ColorHex, DefaultColorHex);
        public Color OutlineColor => ParseHex(OutlineColorHex, DefaultOutlineHex);

        /// <summary>解析 #RRGGBB；非法/空则回退到 fallback（避免设置页填错导致准星变色异常）</summary>
        public static Color ParseHex(string hex, string fallbackHex)
        {
            Color c;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c)) return c;
            ColorUtility.TryParseHtmlString(fallbackHex, out c);
            return c;
        }

        public static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        public static CrosshairConfig Default => new CrosshairConfig();
    }

    /// <summary>
    /// 倍镜（瞄准镜）配置：背包里的可切换镜头列表 + 瞄准灵敏度倍率 + 暗角开关。
    /// 与 FOV/战斗/靶体配置同属 GameSettings，随设置一起持久化；设置页"倍镜设置"子面板读写它。
    /// </summary>
    [Serializable]
    public class ScopeConfig
    {
        // 背包里的镜头倍率列表（默认 3 个：1x / 3x / 6x）—— 2026-10-12 调整：
        // 旧版默认 [2x/4x/6x] 与当时设置页预设按钮 [1f, 3f, 6f] 不一致（2f/4f 当时在 UI 上无法开关）。
        // 现改为 [1f, 3f, 6f]，1f（腰射式红点）作为循环第 0 项进列表，3 步循环 [1f→3f→6f→1f]——
        // 右键按 3 次回 1x 起点（与设置页按钮 1:1 对应，玩家在 UI 看到的"3 个镜头"与循环步数一致）。
        // 2026-10-15：设置页预设扩为 [1,2,3,4,6,8,10,12x]（默认仍只选 1x/3x/6x），
        // 本默认值不变；旧持久化 [2f, 4f, 6f] 仍由 Sanitize 自动迁移到 [1f, 3f, 6f]
        // （该组合在旧版 UI 上不可能手动设出，必为旧默认残留）。倍率 1 表示不放大（腰射式红点）。
        public System.Collections.Generic.List<float> Magnifications =
            new System.Collections.Generic.List<float> { 1f, 3f, 6f };

        // ADS（开镜）时灵敏度的额外倍率，叠加在 1/倍率 之上（0.1~1，默认 1）。
        // 最终 ADS 灵敏度 = 基础灵敏度 × AimSensitivityScale ÷ 当前倍率。
        public float AimSensitivityScale = 1f;

        // 放大倍镜（>1x）显示暗角遮罩，增强"透过倍镜看"的代入感。
        public bool Vignette = true;

        public void Sanitize()
        {
            if (Magnifications == null) Magnifications = new System.Collections.Generic.List<float> { 1f, 3f, 6f };
            // 旧默认 [2f, 4f, 6f] → 新默认 [1f, 3f, 6f]：旧版 UI 预设只有 [1f,3f,6f]，[2f,4f,6f]
            // 在旧版上不可能手动设出（2026-10-15 起 UI 预设虽含 2f/4f，但存量 [2,4,6] 存档仍必为旧默认残留），
            // 迁移到新默认让右键循环按 3 步回 1x。
            if (Magnifications.Count == 3
                && Mathf.Approximately(Magnifications[0], 2f)
                && Mathf.Approximately(Magnifications[1], 4f)
                && Mathf.Approximately(Magnifications[2], 6f))
            {
                Magnifications = new System.Collections.Generic.List<float> { 1f, 3f, 6f };
            }
            var clean = new System.Collections.Generic.List<float>();
            foreach (var m in Magnifications)
            {
                // 2026-10-12：clamp 范围改为 [1f, 15f]（含 1f）—— 旧版 [1f, 15f] 同样含 1f，
                // 但因 1f 之前被设计上排除在 scopes 外，Sanitize 实际不收 1f。现 1f 作为循环第 0 项进列表。
                float v = Mathf.Clamp(m, 1f, 15f);
                if (v >= 1f && !clean.Contains(v)) clean.Add(v);
            }
            // 2026-10-15：恢复升序 —— 该列表的语义是"右键循环顺序"，而设置页是按点击顺序 Add 的，
            // 不排序会让训练里的右键切换忽大忽小（先点 6x 再点 1x → [6,1,3]）。升序即"从小到大切换"。
            clean.Sort();
            // 2026-10-15：最少 3 个镜头（与设置页"最多选 3 个、选第 4 个挤掉第一个"的约束配套，
            // 保证右键循环"腰射→镜1→镜2→镜3"的节奏）。少于 3 个（如旧版高亮不可辨时误停用
            // 后保存的残缺列表 [1f]）一律重置为默认 [1f, 3f, 6f]；想换镜头的正确姿势是
            // "先加新的再减旧的"（同一次应用内总数回到 3），否则应用时会被此规则复位。
            if (clean.Count < 3) clean = new System.Collections.Generic.List<float> { 1f, 3f, 6f };
            Magnifications = clean;
            AimSensitivityScale = Mathf.Clamp(AimSensitivityScale, 0.1f, 1f);
        }

        /// <summary>取索引对应的倍率（越界回退 1x）。</summary>
        public float MagAt(int index)
        {
            if (index < 0 || index >= Magnifications.Count) return 1f;
            return Magnifications[index];
        }
    }

    /// <summary>训练前背包槽位（手雷/烟雾弹/血包）。置于 Data 层：Boot（发装备）与 UI（回显）跨程序集共用。</summary>
    public enum LoadoutSlot { Grenade, Smoke, Health }

    /// <summary>单个场景的背包覆盖条目（-1 = 该槽位随模式默认）。键为场景 DisplayName。</summary>
    [System.Serializable]
    public class ScenarioLoadoutEntry
    {
        public string scenario;
        public int grenades = -1;
        public int smokes = -1;
        public int healthPacks = -1;
    }

    /// <summary>
    /// 「随模式」默认携带量的唯一权威口径（乱斗 3 雷 2 烟，其余纯枪法模式全 0）。
    /// GadgetController.SetupForScenario 开局发装备与场景浏览器背包行「随模式 N」回显共用，避免口径分叉。
    /// </summary>
    public static class LoadoutDefaults
    {
        public const int SkirmishGrenades = 3;
        public const int SkirmishSmokes = 2;

        public static int ModeDefault(string modeId, LoadoutSlot slot)
        {
            switch (slot)
            {
                case LoadoutSlot.Grenade: return modeId == "skirmish" ? SkirmishGrenades : 0;
                case LoadoutSlot.Smoke: return modeId == "skirmish" ? SkirmishSmokes : 0;
                default: return 0;   // 血包任何模式默认不带
            }
        }
    }
}
