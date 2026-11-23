using System;

namespace FPS_Training.Data.Models
{
    /// <summary>
    /// 单游戏灵敏度配置
    /// </summary>
    [Serializable]
    public class SensitivityProfile
    {
        public string GameId;
        public float Sensitivity;
        public int DPI;
        public float CmPer360;

        public SensitivityProfile() { }

        public SensitivityProfile(string gameId, float sensitivity, int dpi)
        {
            GameId = gameId;
            Sensitivity = sensitivity;
            DPI = dpi;
        }
    }
}
