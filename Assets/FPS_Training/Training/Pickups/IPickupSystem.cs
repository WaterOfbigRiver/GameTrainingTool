using System;
using FPS_Training.Training.Targets;
using UnityEngine;

namespace FPS_Training.Training.Pickups
{
    /// <summary>
    /// 拾取物系统（血包 / 手雷补给 / 烟雾补给 / 子弹盒）。
    /// 玩家走近 → HUD 提示「按 E 拾取」→ 按 E 结算（2026-10-22 由静默自动拾取改为按键交互）。
    /// 拾取与使用解耦：玩家任意血量都可把血包捡进背包囤积，"满血时使用无效"的提示由
    /// GadgetController.UseHealthPack 在按血包键使用时给出；敌人满血则不会去抢血包（避免浪费）。
    /// 另含定时随机补投（EnableTimedSpawn）：不定时在场地随机空位补投补给，保证中后期持续供给。
    /// </summary>
    public interface IPickupSystem
    {
        /// <summary>
        /// 在出生点周围撒点（环形，种子固定 → 同种子可复现）。
        /// 落在环境物（墙/树/车）里的点位会重采样，最多 12 次。
        /// </summary>
        void Scatter(Vector3 origin, int healthCount, int grenadeCount, int smokeCount,
            int ammoCount, float minDist, float maxDist, int seed);

        /// <summary>
        /// 开启定时随机补投（2026-10-22）：每隔 [intervalMin, intervalMax] 秒在场地随机空位补投 1 个补给，
        /// 场上总数不超过 cap，首投尽快出现。与 Scatter 的初始布点叠加，负责中后期持续供给、散落各地。
        /// </summary>
        void EnableTimedSpawn(Vector3 origin, float intervalMin, float intervalMax,
            float minDist, float maxDist, float cap, int seed);

        /// <summary>推进一帧（浮动动画 + 重生倒计时 + 定时补投）。</summary>
        void Tick(float dt);

        /// <summary>清场（换局/换图）。</summary>
        void Clear();

        /// <summary>找最近的同类可用拾取物（敌人 AI 用）；没有返回 null。</summary>
        PickupItem FindNearest(Vector3 pos, PickupKind kind, float maxDist);

        /// <summary>
        /// 尝试拾取（距离/敌我/敌人满血判定都在 PickupDef.ShouldPickup 里）。
        /// 敌人侧由 AI 走到点上后调用，玩家侧由 UpdatePlayerInteraction 按 E 调用。
        /// </summary>
        bool TryConsume(PickupItem item, bool isEnemy, ITarget consumer);

        /// <summary>场上可用的指定种类数量。</summary>
        int AvailableCount(PickupKind kind);

        /// <summary>
        /// 玩家侧按键拾取交互：扫描玩家半径内的可用拾取物，经 OnPromptChanged 推送
        /// 「按 E 拾取 ×」提示（null = 无提示），并响应拾取键结算。
        /// 由 GadgetController 每帧传入输入服务调用（本层不直接依赖输入，保持可测）。
        /// </summary>
        void UpdatePlayerInteraction(FPS_Training.Core.Input.IInputService input);

        /// <summary>玩家拾到东西；amount 是背包入库个数，血包/子弹盒的效果量在使用时另行读取。</summary>
        event Action<PickupKind, float> OnPlayerPickedUp;

        /// <summary>玩家拾取提示文本变化（null = 隐藏提示），供 HUD 显示「按 E 拾取」。</summary>
        event Action<string> OnPromptChanged;
    }
}
