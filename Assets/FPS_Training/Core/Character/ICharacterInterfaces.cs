using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Core.Character
{
    /// <summary>角色姿态：站 / 蹲 / 趴（2026-10-10 新增，对齐 PUBG/和平精英身法）</summary>
    public enum Stance { Stand, Crouch, Prone }

    /// <summary>
    /// 第一人称控制器接口
    /// </summary>
    public interface IFPSController
    {
        Transform CameraTransform { get; }
        Stance CurrentStance { get; }   // 当前姿态（供武器扩散/后坐等读取，P2 接入）
        /// <summary>本帧实际水平速度向量（m/s，y 恒为 0）。由位移实测得出（见 HorizontalSpeed 同处），
        /// 故被碰撞/掩体裁剪、且天然含滑铲突进、近战突进与车载位移——不需要逐个来源累加。
        /// M1 镜像/反镜像跟枪靶据此把"玩家的移动"映射为靶的位移。</summary>
        Vector3 HorizontalVelocity { get; }
        void SetMoveSpeed(float speed);
        void SetFOV(float fov);
        void Teleport(Vector3 position, Quaternion rotation);
        /// <summary>每帧移动更新；crouchPressed/pronePressed 为对应键的本帧边沿（按下），由 InputService 驱动姿态切换；sprintHeld 为奔跑键按住状态（仅站姿前进时生效）。</summary>
        void TickMovement(Vector2 moveAxis, Vector2 lookDelta, bool jump, bool crouchPressed, bool pronePressed, bool sprintHeld);
        /// <summary>近战突进：在 duration 秒内朝 dir（会被压平到水平面）逼近 distance 米，
        /// 由 TickMovement 在位移中叠加，遇墙/靶由 CharacterController 自然停下。</summary>
        void Lunge(Vector3 dir, float distance, float duration);
    }

    /// <summary>
    /// 准星接口
    /// </summary>
    public interface ICrosshair
    {
        void Show();
        void Hide();
        void SetSpread(float spread);
        void SetColor(Color color);
        /// <summary>倍镜放大时按比例放大准星（scale = 倍率），使开镜后准星相对目标保持合适大小；未开镜传 1。</summary>
        void SetScopeScale(float scale);

        /// <summary>
        /// 应用准星定制配置（中心点开关/大小、内臂长/粗/间隙、描边开关/厚度、主色/描边色、扩散系数）。
        /// 由设置页"准星"分区与启动时套用存档共同调用。
        /// </summary>
        void ApplyConfig(CrosshairConfig config);
    }
}
