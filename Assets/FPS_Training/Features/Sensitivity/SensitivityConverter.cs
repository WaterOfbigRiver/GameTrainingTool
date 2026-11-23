using System;
using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.Sensitivity
{
    /// <summary>
    /// 灵敏度换算实现
    /// 公式：CmPer360 = (2.54 * 360) / (DPI * Sensitivity * GameCoefficient)
    ///
    /// 2026-10-14 修正系数表：cs2 原为 1.0，与设置页 <c>ApplySensPreset</c> 里写死的
    /// 「cs2 换算 cm/360 = 360×2.54/(sens × 0.022 × DPI)」自相矛盾——同一项目两套系数。
    /// 以 0.022（CS 系 yaw 系数）为准重排，使 cm/360 与跨游戏换算都落在真实量级：
    ///   · cs2 / apex（同源 Source 引擎）：0.022
    ///   · valorant：0.07 = 0.022 × 3.1818（VAL 0.5 ≈ CS 1.59，业内通用比例）
    ///   · deltaforce：暂按 0.022（与 CS 同口径），待真机校准后单独定标
    /// 旧值（cs2=1.0 / valorant=0.001465）会让引导页显示 cm/360≈0.6（真实约 26），
    /// 且把"VALORANT → cs2"换算成 ≈0.0007 的灵敏度写进设置——进游戏后鼠标几乎转不动。
    /// </summary>
    public class SensitivityConverter : ISensitivityConverter
    {
        private static readonly Dictionary<string, float> Coefficients = new Dictionary<string, float>
        {
            { "cs2", 0.022f },
            { "apex", 0.022f },
            { "valorant", 0.07f },
            { "deltaforce", 0.022f }
        };

        public IReadOnlyList<string> SupportedGames => new List<string>(Coefficients.Keys);

        public float Convert(SensitivityProfile from, string toGameId)
        {
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (string.IsNullOrEmpty(toGameId) || !Coefficients.ContainsKey(toGameId))
                throw new ArgumentException($"不支持的游戏: {toGameId}", nameof(toGameId));

            var cm360 = GetCmPer360(from);
            var toCoef = Coefficients[toGameId];
            // 反推目标灵敏度：Sensitivity = (2.54 * 360) / (DPI * CmPer360 * Coefficient)
            var toSensitivity = (2.54f * 360f) / (from.DPI * cm360 * toCoef);
            return toSensitivity;
        }

        public SensitivityProfile Normalize(SensitivityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.CmPer360 <= 0)
                profile.CmPer360 = GetCmPer360(profile);
            return profile;
        }

        public float GetCmPer360(SensitivityProfile profile)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (profile.CmPer360 > 0) return profile.CmPer360;

            if (string.IsNullOrEmpty(profile.GameId) || !Coefficients.ContainsKey(profile.GameId))
                throw new ArgumentException($"不支持的游戏: {profile.GameId}", nameof(profile));

            var coef = Coefficients[profile.GameId];
            return (2.54f * 360f) / (profile.DPI * profile.Sensitivity * coef);
        }
    }
}
