using System;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 靶体生成器接口
    /// </summary>
    public interface ITargetSpawner
    {
        void Configure(SpawnConfig config);
        /// <summary>
        /// D8（2026-10-21）：只改生成速度，不重置投放账本。
        /// <c>Configure()</c> 的语义是"新局新账本"（清零 <c>_deployedTotal</c> 与补靶时钟），
        /// 变速类需求每隔几秒调一次 Configure 会让投放额度被反复清零、额度永不生效
        /// （LongRangeTrackMode 每 3s 变速即踩此坑）。运行期调速一律用本方法。
        /// </summary>
        void SetSpeed(float speed);
        ITarget SpawnNext();
        void DespawnAll();
        /// <summary>维持活跃靶数到 MaxActive：出现空位即补（击杀即补），避免靶场半程空场。</summary>
        void MaintainTargetCount();

        /// <summary>
        /// 靶体生成成功事件（参数 = 生成世界坐标）：供"生成方向预告"HUD 在靶出现瞬间提示方位。
        /// 同帧多靶（如 flick 补靶、MaintainTargetCount 循环补齐）会连续触发多次。
        /// </summary>
        event Action<Vector3> OnTargetSpawned;

        /// <summary>
        /// 设置靶体外观（颜色 / 尺寸倍率），由设置页下发。
        /// 仅对之后生成的靶生效（已生成的不变），符合"下一局生效"的预期。
        /// </summary>
        void SetAppearance(Color color, float sizeScale);
        /// <summary>
        /// 设置当前激活的人物皮肤（靶体人形）。null = 内置程序化外观（default），零回归。
        /// 仅对之后生成的靶生效（下一局生效），符合 SetAppearance 同口径。
        /// 皮肤的 tint 优先于 SetAppearance 的颜色；sizeScale 与 SetAppearance 的尺寸倍率相乘。
        /// </summary>
        void SetCharacterSkin(SkinDef skin);
        /// <summary>当前活跃靶体数量（供测试/调试观察）。</summary>
        int ActiveCount { get; }
    }

    /// <summary>
    /// 靶体对象池接口
    /// </summary>
    public interface ITargetPool
    {
        ITarget Get();
        void Return(ITarget target);
        void PreWarm(int count);
    }
}
