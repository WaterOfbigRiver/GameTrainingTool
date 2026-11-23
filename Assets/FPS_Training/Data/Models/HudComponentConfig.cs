using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 单个 HUD 小组件的显示配置（开关 / 透明度 / 偏移），持久化于 GameSettings
    /// </summary>
    [Serializable]
    public class HudComponentConfig
    {
        public string Id;        // status / fps / prompt / crosshair
        public bool Enabled = true;
        public float Opacity = 1f;
        public float OffsetX;
        public float OffsetY;

        public HudComponentConfig() { }
        public HudComponentConfig(string id) { Id = id; }
    }
}
