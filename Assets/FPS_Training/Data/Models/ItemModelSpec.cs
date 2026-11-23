using UnityEngine;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 物资占位模型规格（2026-10-22 锁定，供后期只做皮肤）。
    ///
    /// 本项目的枪械 / 手雷 / 烟雾弹 / 血包等一律用 Unity 基础体（Cube / Sphere / Cylinder）
    /// 即时拼装的占位模型；真实外观由皮肤系统替换（枪械 Tier B = ViewModelPrefab；
    /// 投掷物 / 拾取物未来同样可接预制体）。本文件是"占位造型"与"皮肤预制体必须遵循的
    /// 锚点 / 比例约定"的**唯一权威来源**：
    ///  · 改占位尺寸 / 配色只改这里；
    ///  · 做皮肤时按本文件的锚点约定建模，即可无缝替换、无需动任何判定逻辑。
    ///
    /// ── 锚点约定（皮肤作者必读）──────────────────────────────────────────
    /// ① 第一人称枪模（WeaponViewmodel）：
    ///    占位物体挂在相机下，本地坐标 LocalPosition、本地旋转 LocalEuler；
    ///    皮肤预制体以 Instantiate(prefab, 该物体, false) 挂在其下，
    ///    故预制体本地原点 = 握把根部，枪管沿 +Z 指向场景内，枪口约在本地 +Z*(长度/2)。
    ///    横截面粗细 = ThicknessX/Y；长度沿 +Z，由 LengthOf(枪型) 决定。
    /// ② 投掷物（飞行中，ThrowableItem）：世界坐标摆放，根物体原点 = 物体几何中心；
    ///    手雷 = 圆球（半径 GrenadeRadius），烟雾弹 = 易拉罐圆柱（半径 SmokeRadius、高 SmokeHeight），
    ///    圆柱默认轴沿 +Y 立放、飞行中随运动翻转。
    /// ③ 地面拾取物（PickupItem）：世界坐标摆放，根 = 几何中心；
    ///    方块底座 BaseScale 提供地面可见性，标识件（球/柱/十字）置于 MarkY 高度。
    /// ───────────────────────────────────────────────────────────────────
    /// </summary>
    public static class ItemModelSpec
    {
        // ===== 第一人称枪模（占位立方体）=====
        public static class Weapon
        {
            /// <summary>占位枪模横截面（粗细，单位米）：x=宽, y=高；z=长度由枪型决定。</summary>
            public const float ThicknessX = 0.06f;
            public const float ThicknessY = 0.06f;
            /// <summary>未装备具体枪型前的默认长度（被 Equip→SetShape 立即覆盖）。</summary>
            public const float DefaultLength = 0.36f;

            /// <summary>本地挂点（相对相机）：右下角、贴近相机。</summary>
            public static readonly Vector3 LocalPosition = new Vector3(0.22f, -0.2f, 0.5f);
            /// <summary>本地旋转（欧拉角，度）。</summary>
            public static readonly Vector3 LocalEuler = new Vector3(0f, -8f, 0f);

            /// <summary>
            /// 各枪型占位长度（沿 +Z，单位米）：手枪/匕首为短条，长枪类为长条，狙击最长。
            /// 纯视觉，与弹道 / 后坐 / 判定无关。
            /// </summary>
            public static float LengthOf(WeaponCategory c) => c switch
            {
                WeaponCategory.Pistol => 0.18f,        // 短长条
                WeaponCategory.Smg => 0.26f,
                WeaponCategory.Shotgun => 0.30f,
                WeaponCategory.AssaultRifle => 0.36f,  // 长长条
                WeaponCategory.MachineGun => 0.42f,
                WeaponCategory.Sniper => 0.46f,        // 最长
                WeaponCategory.Knife => 0.16f,
                _ => DefaultLength
            };
        }

        // ===== 投掷物（飞行中，世界坐标，根=几何中心）=====
        public static class Throwable
        {
            /// <summary>手雷圆球半径（米）。= max(0.06, def.Radius)=0.12。</summary>
            public const float GrenadeRadius = 0.12f;
            /// <summary>烟雾弹易拉罐半径（米）。</summary>
            public const float SmokeRadius = 0.12f;
            /// <summary>烟雾弹易拉罐高度（米，沿 +Y 立放）。</summary>
            public const float SmokeHeight = 0.20f;

            // 配色（运行时按 team/kind 决定，见 ThrowableSystem.Spawn）：一眼分辨敌我
            public static readonly Color PlayerFragColor = new Color(0.22f, 0.34f, 0.20f); // 玩家手雷：深绿
            public static readonly Color EnemyFragColor = new Color(0.42f, 0.16f, 0.14f);  // 敌雷：暗红
            public static readonly Color SmokeColor = new Color(0.72f, 0.74f, 0.76f);      // 烟雾弹：浅灰
        }

        // ===== 地面拾取物（世界坐标，根=几何中心，浮动）=====
        /// <summary>
        /// 视觉重构（2026-10-22）：底座按种类上色作为“一眼识别”主色块，标识件放大并采用分部件拟真配色。
        /// 旧版所有底座都是红色、标识件又小又同色（绿/灰/橙），远看全是红方块、难以区分；
        /// 现改为 底座(红/绿/蓝/橙) + 白十字/橄榄手雷/钢灰烟雾罐/橄榄子弹盒，颜色与形状双重识别。
        /// </summary>
        public static class Pickup
        {
            /// <summary>底座方块缩放（米）：按种类上色，是远处最先看到的主色块。</summary>
            public static readonly Vector3 BaseScale = new Vector3(0.46f, 0.30f, 0.46f);
            /// <summary>标识件离地高度（米，相对根中心）：抬高使识别零件明显浮在底座之上。</summary>
            public const float MarkY = 0.32f;

            // 标识件尺寸（米）：多零件拟真拼装
            // 手雷：橄榄弹体 + 深色环带 + 引信帽 + 侧保险握片
            public const float GrenadeDiameter = 0.28f;                         // 弹体球径
            public const float GrenadeBandD = 0.30f, GrenadeBandH = 0.07f;      // 弹体环带
            public const float FuseD = 0.10f, FuseH = 0.10f;                     // 引信帽
            public const float LeverW = 0.05f, LeverH = 0.18f, LeverD = 0.045f;  // 保险握片
            // 烟雾罐：罐体 + 识别色带 + 顶盖（发射口）
            public const float SmokeRadius = 0.09f, SmokeHeight = 0.26f;
            public const float SmokeBandR = 0.095f, SmokeBandH = 0.08f;
            public const float SmokeCapR = 0.078f, SmokeCapH = 0.07f;
            // 子弹盒：箱体 + 盒盖 + 前脸卡扣 + 顶部提手
            public const float AmmoBoxX = 0.30f, AmmoBoxY = 0.18f, AmmoBoxZ = 0.20f;
            public const float AmmoLidX = 0.32f, AmmoLidY = 0.045f, AmmoLidZ = 0.22f;
            public const float LatchX = 0.06f, LatchY = 0.07f, LatchD = 0.03f;
            public const float HandleBarX = 0.24f, HandleBarT = 0.03f, HandlePostY = 0.055f;
            // 血包白十字
            public const float CrossW = 0.40f, CrossT = 0.08f, CrossL = 0.13f;

            // ===== 配色：底座按种类上色（主识别色块）+ 标识件拟真配色 =====
            public static readonly Color BaseHealth = new Color(0.86f, 0.20f, 0.22f); // 血包底座：红
            public static readonly Color BaseGrenade = new Color(0.20f, 0.55f, 0.22f); // 手雷底座：绿
            public static readonly Color BaseSmoke = new Color(0.22f, 0.50f, 0.92f);   // 烟雾底座：蓝
            public static readonly Color BaseAmmo = new Color(0.95f, 0.55f, 0.10f);    // 子弹盒底座：橙
            // 标识件拟真配色（金属 / 橄榄 / 钢灰）；与底座保持明度差，远看仍可区分
            public static readonly Color CrossWhite = new Color(0.97f, 0.97f, 0.97f);  // 血包十字：白
            public static readonly Color GrenadeBody = new Color(0.34f, 0.40f, 0.26f);  // 手雷弹体：橄榄
            public static readonly Color MetalDark = new Color(0.26f, 0.28f, 0.30f);   // 金属件（引信/握片/卡扣/提手）
            public static readonly Color SmokeBody = new Color(0.72f, 0.74f, 0.78f);   // 烟雾罐体：浅钢灰
            public static readonly Color SmokeCap = new Color(0.46f, 0.48f, 0.52f);   // 烟雾罐顶盖：深钢灰
            public static readonly Color AmmoBody = new Color(0.30f, 0.34f, 0.28f);   // 子弹盒箱体：深橄榄
            public static readonly Color AmmoLid = new Color(0.42f, 0.46f, 0.38f);   // 子弹盒盒盖：浅橄榄

            // 浮动动画（暂停时随 Tick 冻结，与 GamePause 口径一致）
            public const float Height = 0.55f;
            public const float BobAmp = 0.08f;
            public const float BobSpeed = 2.2f;
            public const float SpinSpeed = 40f;
        }
    }
}
