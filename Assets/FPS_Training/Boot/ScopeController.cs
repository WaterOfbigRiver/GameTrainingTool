using System;
using System.Collections.Generic;
using FPS_Training.Core;
using FPS_Training.Core.Audio;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Core.Input;
using FPS_Training.Core.Time;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.UI;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 倍镜（右键循环切换）控制器：维护倍镜列表/基础 FOV/开镜状态，每帧套用相机 FOV、
    /// 瞄准灵敏度倍率与 HUD 倍率显示。从 GameBootstrap 拆出，缩减 god-object。
    /// </summary>
    public sealed class ScopeController
    {
        // 倍镜状态（仅本控制器使用）
        private float _baseFov = 90f;
        private readonly List<float> _scopeMags = new List<float>();
        private int _scopeIndex = -1;   // -1 = 腰射（未开镜）；>=0 = 当前倍镜在 _scopeMags 中的索引
        private bool _aiming;
        // 调试日志去重缓存：仅当倍镜状态/倍率变化时写 [Scope] 日志
        private float _dbgMag = -1f;
        private bool _dbgAiming = false;

        private readonly IFPSController _controller;
        private readonly IInputService _input;
        private readonly ITrainingHUD _hud;
        private GameSettings _settings;   // 设置可在运行时被替换，故用 SetSettings 重新指向

        public ScopeController(IFPSController controller, IInputService input, ITrainingHUD hud, GameSettings settings)
        {
            _controller = controller;
            _input = input;
            _hud = hud;
            _settings = settings;
        }

        /// <summary>运行期设置对象被替换时重新指向（避免持有过期引用）。</summary>
        public void SetSettings(GameSettings settings) => _settings = settings;

        /// <summary>从设置刷新倍镜列表与基础 FOV，并复位到第 0 项（默认 1x 腰射）。
        /// 列表在此统一升序去重，右键循环恒为"从小到大"。</summary>
        public void InitScopes()
        {
            _scopeMags.Clear();
            if (_settings != null)
            {
                _baseFov = _settings.FOV;
                if (_settings.Scopes != null)
                    foreach (var m in _settings.Scopes.Magnifications) _scopeMags.Add(m);
            }
            else _baseFov = 90f;
            // 2026-10-15：右键循环一律"从小到大"。设置页按点击顺序 Add 进列表（如先点 6x 再点 1x
            // 得到 [6,1,3]），旧版直接照抄该顺序 → 训练时右键切换倍率忽大忽小。这里统一升序去重。
            _scopeMags.Sort();
            for (int i = _scopeMags.Count - 1; i > 0; i--)
                if (Mathf.Approximately(_scopeMags[i], _scopeMags[i - 1])) _scopeMags.RemoveAt(i);
            // 循环首项必须是 1x（腰射位）：缺少 1x 时右键永远回不到"不放大"状态，且首个镜头会被跳过
            // （起始 _aiming=false 指向索引 0，首次右键直接跳到索引 1）。1x 不放大，等于"关闭倍镜"。
            if (_scopeMags.Count == 0 || _scopeMags[0] > 1.001f) _scopeMags.Insert(0, 1f);
            // 2026-10-12：1f（腰射式红点）作为循环第 0 项进 scopes 列表，索引 0 = 1x 起点。
            // 旧版用 _aiming=false/_scopeIndex=-1 表达"无倍镜"独立状态，3 个倍镜要按 4 次回 1x；
            // 现 3 元素 [1f, 3f, 6f] 3 步循环回 1f，匹配 UI 设置页"3 个镜头"按钮的语义。
            _aiming = false;
            _scopeIndex = 0;
            GameDebugger.Event("Scope", $"InitScopes 完成 | baseFov={_baseFov:F1} 镜头=[{string.Join(",", _scopeMags)}] 起点索引={_scopeIndex} mag={(_scopeMags.Count > 0 ? _scopeMags[0] : 0f):F1}x");
        }

        /// <summary>右键切换倍镜：在升序后的 scopes 数组内循环（默认 [1f, 3f, 6f]，按 3 次回 1x 起点），
        /// 即 1x → 小倍率 → 大倍率 → 回 1x。
        /// 1f 在列表内但不开镜（FOV/灵敏度不缩放），仅作为循环的"腰射位"占位；
        /// 用户设置 >3 个倍镜时按 scopes.Count 步循环（如 4 个则 4 步回 1x）。</summary>
        public void CycleScope()
        {
            if (_scopeMags.Count == 0) { _aiming = false; _scopeIndex = 0; return; }
            // 永远在 scopes 数组内循环：1f 在索引 0（腰射）→ 3f（索引 1）→ 6f（索引 2）→ 1f（回到 0）
            _scopeIndex = (_scopeIndex + 1) % _scopeMags.Count;
            float mag = _scopeMags[_scopeIndex];
            // 仅当倍率 > 1f 时才算"开镜"——索引 0（1f）不缩 FOV/灵敏度，与原 1x 腰射行为一致
            _aiming = mag > 1.001f;
            GameDebugger.Event("Scope", $"右键切换倍镜 -> 索引={_scopeIndex} mag={mag:F1}x 开镜={_aiming} baseFov={_baseFov:F1}");
        }

        /// <summary>每帧套用倍镜：相机 FOV（缩放）、瞄准灵敏度倍率、HUD 倍率显示。</summary>
        public void ApplyScopeVisuals()
        {
            if (_controller == null || _input == null) return;
            float fov = _baseFov;
            float aimScale = 1f;
            bool aimingNow = _aiming && _scopeIndex >= 0 && _scopeIndex < _scopeMags.Count;
            if (aimingNow)
            {
                float mag = _scopeMags[_scopeIndex];
                fov = _baseFov / Mathf.Max(1f, mag);
                float sens = (_settings != null && _settings.Scopes != null) ? _settings.Scopes.AimSensitivityScale : 1f;
                aimScale = sens / Mathf.Max(1f, mag);
            }
            _controller.SetFOV(fov);
            _input.SetAimScale(aimScale);
            bool vig = _settings != null && _settings.Scopes != null && _settings.Scopes.Vignette;
            if (_hud != null)
                _hud.SetScope(aimingNow ? _scopeMags[_scopeIndex] : 0f, aimingNow, vig);

            // 调试日志：倍镜状态/倍率变化时记录镜头快照（FOV/灵敏度/暗角/可见窗口），验证倍镜是否真生效
            float magNow = aimingNow ? _scopeMags[_scopeIndex] : 0f;
            if (!Mathf.Approximately(_dbgMag, magNow) || _dbgAiming != aimingNow)
            {
                // 与 TrainingHUDView.SetScope 的光圈定义保持一致：固定 0.85 屏高（倍率由 FOV 表达，光圈不缩放）
                float clearRadius = aimingNow ? 0.85f : 0f;
                GameDebugger.Event("Scope",
                    $"[镜头] 开镜={aimingNow} 倍率={magNow:F1}x FOV={fov:F1} 灵敏度倍率={aimScale:F2} 暗角={vig} 可见窗口clearRadius={clearRadius:F2}");
                _dbgMag = magNow;
                _dbgAiming = aimingNow;
            }
        }

        /// <summary>会话结束复位倍镜到第 0 项（默认 1x 腰射），避免菜单仍处放大状态。</summary>
        public void Reset()
        {
            _aiming = false;
            _scopeIndex = 0;
        }

        /// <summary>当前倍率（腰射/1x 返回 1）。供主循环把倍镜放大同步到准星尺寸。</summary>
        public float CurrentMagnification =>
            _scopeIndex >= 0 && _scopeIndex < _scopeMags.Count ? _scopeMags[_scopeIndex] : 1f;

        /// <summary>是否处于放大倍镜状态（腰射/1x 倍率为 false）。</summary>
        public bool IsAiming =>
            _aiming && _scopeIndex >= 0 && _scopeIndex < _scopeMags.Count && _scopeMags[_scopeIndex] > 1.001f;
    }
}
