using System;
using FPS_Training.Data.Models;
using FPS_Training.Core.Character;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 武器服务接口（在 IShootingService 之上叠加"枪械特性"：射速/伤害/后座/抖动/扩散/弹匣）。
    /// 继承自 IShootingService，故既可作为射击服务被 TrainingSession 订阅事件，又可对外暴露换枪/弹道能力。
    /// </summary>
    public interface IWeaponService : IShootingService
    {
        /// <summary>装备一把武器（切换枪型）</summary>
        void Equip(WeaponDef weapon);

        /// <summary>当前装备的武器配方（未装备时为默认手枪）</summary>
        WeaponDef CurrentWeapon { get; }

        /// <summary>弹匣内剩余弹药</summary>
        int AmmoInMag { get; }

        /// <summary>弹匣满匣容量（霰弹枪按设置覆盖，其余为武器自带 MagSize）</summary>
        int MagCapacity { get; }

        /// <summary>备弹（弹匣之外可补充的弹药；近战武器为 0）</summary>
        int ReserveAmmo { get; }

        /// <summary>是否正在换弹</summary>
        bool IsReloading { get; }

        /// <summary>换弹进度 0~1（未换弹时为 0），供 HUD 进度条显示</summary>
        float ReloadProgress01 { get; }

        /// <summary>
        /// 下发弹药策略（由 Boot 在启动与设置变更时调用，避免 Core 反向依赖持久化层）：
        /// reloadOverrideSec &gt; 0 时全局覆盖换弹时长，&lt;= 0 时用武器自带 ReloadSec；
        /// 备弹按"长枪 / 短枪"两类分别给初始值。
        /// </summary>
        void SetAmmoPolicy(float reloadOverrideSec, int reserveLongGun, int reserveSidearm);
        /// <summary>
        /// 自动换弹开关（由设置 AutoReload 下发）：true=弹匣打空时自动开始换弹；
        /// false=打空后停火等待，必须手动按换弹键（手动 Reload() 不受此开关影响）。
        /// </summary>
        void SetAutoReload(bool enabled);
        /// <summary>匕首"突进冲刺"开关（false=原地劈砍，不产生位移）</summary>
        void SetMeleeDash(bool enabled);
        /// <summary>后坐强度系数（0=无后坐，1=武器默认，2=双倍），由设置 RecoilStrength 下发</summary>
        void SetRecoilScale(float scale);

        /// <summary>抖动倍率（0=无抖动，1=武器默认，3=三倍），由设置 RecoilJitterScale 经 Boot 下发；
        /// 只缩放呼吸手抖与随机弹道散布，不碰开火后坐。</summary>
        void SetJitterScale(float scale);

        /// <summary>霰弹枪弹匣容量与单发弹丸（碎片）数（由设置 ShotgunMagSize/ShotgunPellets 经 Boot 下发）</summary>
        void SetShotgunConfig(int magSize, int pellets);

        /// <summary>开局/重开时把所有武器的备弹补满到策略值</summary>
        void RefillReserves();
        /// <summary>补充当前武器备弹（子弹盒使用调用；近战武器不生效，上限为按枪型策略值）</summary>
        void AddReserve(int amount);
        /// <summary>当前武器可持有的备弹上限（长枪=策略长枪值，手枪=策略手枪值，近战=0）；子弹盒补弹以此为顶。</summary>
        int MaxReserve(WeaponDef weapon);

        /// <summary>近战攻击（当前武器 IsMelee 时可用）；命中结果含部位/伤害</summary>
        bool TryMelee(out HitResult hit);
        /// <summary>方向性近战劈砍：slashScreenDir 为屏幕空间八方向（y 向上，零向量=正前方）</summary>
        bool TryMeleeDir(out HitResult hit, Vector2 slashScreenDir);

        /// <summary>近战攻击冷却就绪度 0~1（0=刚挥完，1=可再次挥砍；非近战武器恒为 0）</summary>
        float MeleeCooldown01 { get; }

        /// <summary>当前近战连击段数（1~MeleeComboCount；非近战武器恒为 0）</summary>
        int MeleeComboIndex { get; }

        /// <summary>当前有效弹道扩散（度，含基础扩散+后座累积+抖动），供准星显示</summary>
        float EffectiveSpreadDeg { get; }

        /// <summary>连发热度 0~1（诊断：0=点射基线「设置值×0.4」，1=持续连发抖动达设置值），屏上诊断条消费</summary>
        float BloomHeat { get; }

        /// <summary>确定性后坐累积角度（度，诊断用），屏上诊断条消费</summary>
        float RecoilDeg { get; }

        /// <summary>下发当前倍镜倍率（腰射/1x 为 1）。弹道抖动/散布角会按此倍率反向缩放，
        /// 使倍镜下屏幕上的弹着三角保持常数（三角不变，误差不随倍率放大）。</summary>
        void SetMagnification(float mag);

        /// <summary>注入摄像机控制器（用于取相机位姿计算弹道）</summary>
        void SetController(IFPSController controller);

        /// <summary>
        /// 设置当前激活的武器皮肤（第一人称视图模型换材质/预制体）。null 或非武器类别 = 默认程序化占位（零回归）。
        /// 由设置页"皮肤"子面板经设置变更回调下发；Equip 时也会按当前选择应用。
        /// 视觉白名单约束：只换网格/材质，不改任何判定性字段。
        /// </summary>
        void SetActiveWeaponSkin(SkinDef skin);

        /// <summary>每帧上报扳机状态（半自动武器据此做"按下边沿"只出一发）</summary>
        void SetFiring(bool firing);

        /// <summary>每帧推进：后座回复、抖动相位、换弹计时</summary>
        void Tick(float deltaTime);

        /// <summary>使用当前相机位姿与武器特性开火，返回 enriched 命中结果（含部位/伤害）</summary>
        bool TryFire(out HitResult hit);

        /// <summary>主动换弹</summary>
        void Reload();

        /// <summary>取消换弹（换弹中开火或切枪时调用，不补弹）</summary>
        void CancelReload();

        /// <summary>开火视觉事件：从枪口(origin)到命中点(to)，供曳光/子弹特效订阅。</summary>
        event Action<Vector3, Vector3> OnShotFired;

        /// <summary>2026-10-12 新增：子弹命中点事件（落点 + 法线 + 是否命中靶体 + 命中距离）。
        /// 供 <see cref="ImpactDecalSystem"/> 在墙壁/障碍物/地面贴 5 秒斑点；
        /// 命中靶体时不贴（靶本身有倒下/变红等反馈），由订阅方按 <c>hitTarget</c> 自行决定。
        /// GameBootstrap 拿到的是 IWeaponService 接口，必须在此处声明才能订阅。</summary>
        event Action<Vector3, Vector3, bool, float> OnShotImpact;

        /// <summary>2026-10-12 新增：近战（匕首）命中任意物体事件
        /// （HitResult + 含 up 分量的挥砍世界方向 + 是否重击 + 刚命中的连击段数 1/2/3）。
        /// 供 <see cref="ImpactDecalSystem"/> 在墙壁/障碍物/地面/靶体上画视觉：
        ///   - 段 1（comboIndex=1, heavy=false）→ 细长三角形（"划"动作，0.5m×0.04m，从左下到右上）
        ///   - 段 2（comboIndex=2, heavy=false）→ 短粗三角形（"砍"动作，0.3m×0.10m，从右下到左上）
        ///   - 段 3（comboIndex=3, heavy=true）→ 扁黑点（"刺"动作，捅伤高伤）
        /// comboIndex 反映"刚命中的段"——订阅方按它选不同尺寸的划痕 mesh，让三套动作视觉上明显区分。
        /// 挥空（未碰到任何物体）不触发。slashWorld 含相机 up 分量——"从下往上挥"在垂直墙面上
        /// 是真的斜上画（而非投影到水平面变平挥）。
        /// GameBootstrap 拿到的是 IWeaponService 接口，必须在此处声明才能订阅。</summary>
        event Action<HitResult, Vector3, bool, int> OnMeleeImpact;

        /// <summary>2026-10-12 新增（挥空反馈）：近战挥空时触发，参数 = (空中刀痕中心, 视线方向[伪法线], 挥砍方向)。
        /// 供 ImpactDecalSystem.ShowAirSlash 在视线末端画淡色细线（0.2s 淡出）。
        /// GameBootstrap 拿到的是 IWeaponService 接口，必须在此处声明才能订阅。</summary>
        event Action<Vector3, Vector3, Vector3> OnMeleeSwingMiss;
    }
}
