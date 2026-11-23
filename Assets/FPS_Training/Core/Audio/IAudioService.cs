using System;

namespace FPS_Training.Core.Audio
{
    /// <summary>
    /// 程序化音效服务（零外部资源依赖）
    /// 由 AudioService 运行时用 AudioClip.Create 合成短音效，无需任何音频文件
    /// </summary>
    public interface IAudioService
    {
        /// <summary>开火音（每次真正扣扳机，含未命中）</summary>
        void PlayShoot();
        /// <summary>命中音（射线命中靶体）</summary>
        void PlayHit();
        /// <summary>近战挥砍音（匕首突进劈砍的"唰"声，与开火/命中区分）</summary>
        void PlayMelee();
        /// <summary>结算音（一局训练结束弹出结算时）</summary>
        void PlayResult();
        /// <summary>换弹音（开始换弹时，给"正在换弹"一个听觉反馈）</summary>
        void PlayReload();
        /// <summary>爆炸音（手雷引爆；低频轰鸣 + 噪声，与枪声的短脉冲明显区分）</summary>
        void PlayExplosion();
        /// <summary>拾取音（血包 / 补给：短促上行两音）</summary>
        void PlayPickup();
        /// <summary>烟雾弹起雾音（"嗤"的漏气声）</summary>
        void PlaySmokePop();
        /// <summary>设置主音量 0~1，立即生效</summary>
        void SetMasterVolume(float volume);
        float MasterVolume { get; }
    }
}
