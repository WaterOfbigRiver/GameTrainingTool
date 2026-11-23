using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.Sensitivity
{
    /// <summary>
    /// 灵敏度换算接口
    /// </summary>
    public interface ISensitivityConverter
    {
        float Convert(SensitivityProfile from, string toGameId);
        SensitivityProfile Normalize(SensitivityProfile profile);
        float GetCmPer360(SensitivityProfile profile);
        IReadOnlyList<string> SupportedGames { get; }
    }
}
