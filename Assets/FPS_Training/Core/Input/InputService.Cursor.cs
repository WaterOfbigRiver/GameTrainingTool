using FPS_Training.Data;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FPS_Training.Core.Input
{
    /// <summary>
    /// InputService 的光标锁定与视角管线（ReapplyCursorLock / SetLockState / 像素差值兜底 / 尖刺过滤 / 灵敏度平滑）。
    /// 字段、绑定查询、每帧 Tick 分别定义/重放在主文件与 InputService.Tick.cs。
    /// </summary>
    public partial class InputService
    {
        /// <summary>
        /// 重新套用光标锁定（焦点恢复 / 锁定漂移自愈共用）。
        /// Linux 失焦会释放锁且 Unity 不会自动恢复，不重抓则 GetAxisRaw 恒 0，表现为"鼠标不能控制视角"。
        /// </summary>
        private void ReapplyCursorLock(string reason)
        {
            if (_unlockFallback)
            {
                // None 常驻兜底模式下无需重抓：None 即目标态，Locked 正是吞掉本输入源事件的模式
                return;
            }
            Cursor.lockState = _useConfined ? CursorLockMode.Confined : CursorLockMode.Locked;
            // GTK 下重抓可能静默失败（设了 Locked 实际仍 None）——降级 Confined 再试一次：
            // Confined（窗口内限制）对窗口管理器兼容性远好于 Locked（钉中心+隐藏），至少保证光标不跑出游戏窗口。
            if (Cursor.lockState == CursorLockMode.None && !_useConfined)
                Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = false;
            _hasLastMouse = false;   // 光标重定位后旧像素基准不可比
            _zeroAxisFrames = 0;
            // 已实锤轴失效的机器上不要"乐观复位"：重抓 Locked 后轴仍恒 0，
            // 复位只会让玩家再等一轮零轴帧才重新降级（表现为"开局/回焦后又转不动一会儿"）。
            _axisDead = _axisDeadProven;
            // 下一帧复核设置是否真正生效（GTK 静默失败时 WARN 点名），诊断条同步可见
            _pendingVerifyMode = Cursor.lockState;
            _pendingVerifyFrame = UnityEngine.Time.frameCount + 1;
            _pendingVerifyReason = reason;
            GameDebugger.Event("Input", $"光标锁重抓[{reason}]: lockState={Cursor.lockState} visible=false（此前实际已漂移/被系统释放；下帧复核生效性）");
        }

        public void SetLockState(bool locked)
        {
            GameDebugger.Event("Input", $"SetLockState: {_locked}->{locked} | 设置前 cursor.lockState={Cursor.lockState} visible={Cursor.visible} platform={Application.platform} | sensX={_sensX} sensY={_sensY} smoothing={_smoothing}");
            _locked = locked;
            _useConfined = locked && (PlatformPrefersConfined || ForceConfined);
            // 已实锤"Locked 吞事件"的机器上，下一局开局即直接走兜底通道
            // （否则每局都要重新经历 90 帧零轴 + 15 帧探测才恢复转向）。
            _unlockFallback = locked && (ForceUnlockFallback || _unlockProven);
            _unlockProbeRemain = 0;
            _nextUnlockProbeTime = 0f;
            // 中文/日文输入法激活时会拦截键盘消息（Unity 收不到 keydown/keyup），
            // 典型表现正是"WASD 与方向键完全无反应、鼠标却正常"。进入训练（锁定光标）时
            // 强制关闭 IME 合成窗口，避免输入法吞掉移动键。
            UnityEngine.Input.imeCompositionMode = IMECompositionMode.Off;
            Cursor.lockState = !locked ? CursorLockMode.None
                : _unlockFallback ? CursorLockMode.None
                : (_useConfined ? CursorLockMode.Confined : CursorLockMode.Locked);
            Cursor.visible = !locked;
            _hasLastMouse = false;   // 锁定模式切换会重定位光标，旧基准不可比（否则下一帧差值=满屏级跳变）
            _zeroAxisFrames = 0;
            _axisDead = locked && (_axisDeadProven || _unlockFallback);   // 已证实则开局即走兜底，不再重新熬零轴帧
            _axisDeadLogged = false;
            if (_axisDead)
                GameDebugger.Event("Input", $"本次进局沿用已证实的输入结论：axisDead={_axisDead} unlockFallback={_unlockFallback}"
                    + "（本进程此前已实锤该输入源在 Locked 下不可用，直接走像素差值兜底，不再重新探测）");
            // 训练中（光标锁定）关闭 UI 键盘导航：UGUI 会把方向键用于"切换选中项 / 滚动 ScrollRect"，
            // 典型表现正是"方向键按了角色不动，列表却在动"。菜单 / 暂停（解锁）时恢复，
            // 保证纯键盘也能操作设置页与暂停菜单。
            var eventSystem = EventSystem.current;
            if (eventSystem != null && eventSystem.sendNavigationEvents == locked)
            {
                eventSystem.sendNavigationEvents = !locked;
                GameDebugger.Event("Input", $"UI 键盘导航 sendNavigationEvents -> {(!locked)}（训练中禁用，避免方向键被 UI 吃掉）");
            }
            GameDebugger.Event("Input", $"SetLockState 完成 | cursor.lockState={Cursor.lockState} visible={Cursor.visible} 光标模式={(_unlockFallback ? "None(兜底)" : _useConfined ? "Confined" : "Locked")}（视角以 GetAxisRaw 为主；轴失效或 None 兜底时用像素差值）");
        }

        /// <summary>
        /// 兜底光标模式：Linux 编辑器用 Confined（位置可读、防出窗，实测 RAW 与 PIXEL 交替属预期）；
        /// 其余平台（含 LinuxPlayer）用 None——Locked/Confined 同属"抓取"，对会被系统吞掉抓取事件的
        /// 输入源（2026-10-17 实测：真实鼠标在 Locked 下轴与位置全无）同样无效，None（无抓取，
        /// 菜单点击同款通道）是实测唯一仍活着的通道。全屏下 None+隐藏光标≈圈禁在屏幕内；
        /// 窗口模式下指针出窗后收不到位移，靠隐形回中拉回（见 TickPixelDelta）。
        /// </summary>
        private static CursorLockMode FallbackLockMode =>
            Application.platform == RuntimePlatform.LinuxEditor
                ? CursorLockMode.Confined
                : CursorLockMode.None;

        /// <summary>兜底路径：像素差值视角（轴路径失效 / None 常驻兜底时使用）</summary>
        private string TickPixelDelta(Vector3 mpos)
        {
            if (Cursor.lockState != FallbackLockMode)
            {
                Cursor.lockState = FallbackLockMode;
                _hasLastMouse = false;    // 切模式会重定位光标，旧基准不可比（否则下一帧差值=满屏级跳变）
            }
            // 光标可见性单独守卫：None 模式不会自动隐藏，且焦点切换/其它 UI 可能把它显回来。
            // 旧实现只在"切模式"那一帧隐藏一次，之后若被显回来就再也收不回去
            // （表现为兜底跑着跑着屏幕上出现一个跟着视角跑的箭头）。
            if (Cursor.visible) Cursor.visible = false;
            var cur = new Vector2(mpos.x, mpos.y);
            Vector2 delta = _hasLastMouse ? cur - _lastMousePos : Vector2.zero;
            _lastMousePos = cur;
            _hasLastMouse = true;
            // 尖刺过滤：Linux GTK 偶发上报错误鼠标坐标（单帧可达数百 px），真实甩枪 60fps 下很难超 400px/帧
            if (Mathf.Abs(delta.x) > SPIKE_PIXEL_LIMIT) { WarnSpike($"兜底 X 像素尖刺被丢弃 Δx={delta.x:F1}px 当前mpos={FmtMouse(mpos)}"); delta.x = 0f; }
            if (Mathf.Abs(delta.y) > SPIKE_PIXEL_LIMIT) { WarnSpike($"兜底 Y 像素尖刺被丢弃 Δy={delta.y:F1}px 当前mpos={FmtMouse(mpos)}"); delta.y = 0f; }
            _frameLookDelta = ApplyLook(delta * LOOK_PIXEL_SCALE);
            // None 兜底没有 Confined 的窗口圈禁：光标漂到屏幕边缘后 Δpx 归零，视角会卡死在边界。
            // 隐形回中：偏离屏幕中心超过 UNLOCK_RECENTER_RATIO 时把模式置回 Locked 一帧（系统把指针
            // 拽回中心，光标全程隐藏），下一帧模式比较自动恢复 None 并重置基准丢弃跳变帧——
            // 大角度连续甩枪不再被屏幕边界卡住。
            if (FallbackLockMode == CursorLockMode.None
                && (Mathf.Abs(cur.x - Screen.width * 0.5f) > Screen.width * UNLOCK_RECENTER_RATIO
                    || Mathf.Abs(cur.y - Screen.height * 0.5f) > Screen.height * UNLOCK_RECENTER_RATIO))
            {
                Cursor.lockState = CursorLockMode.Locked;
                _hasLastMouse = false;
                _recenterCount++;
                return Localization.Tr("PIXEL(None 回中 #{0})", _recenterCount);
            }
            return $"PIXEL({(FallbackLockMode == CursorLockMode.Confined ? "Confined" : "None")} Δpx={delta.x:F1},{delta.y:F1})";
        }

        /// <summary>
        /// 尖刺告警：节流 + 不可靠判定。
        /// ① 正常偶发尖刺：每 SPIKE_WARN_INTERVAL 帧最多一条；
        /// ② 短窗口内反复尖刺：说明本环境 Input.mousePosition 本身不可靠
        ///    （Linux 编辑器 GTK 错报坐标，实测单帧跳 400~500px 且来回震荡），只提示一次后静默。
        /// </summary>
        private void WarnSpike(string msg)
        {
            _spikeDropped++;   // 统计口径：兜底/主路径各记一次，收尾摘要可见"本局丢了多少次跳变"
            // 已判定 mousePosition 不可靠后彻底静默：否则每过一次统计窗口又会漏出前两条。
            if (_pixelUnreliableLogged) return;

            // 必须写全 UnityEngine.Time：本类命名空间为 FPS_Training.Core.Input，
            // 裸写 Time 会被解析到同级的 FPS_Training.Core.Time（时间服务命名空间），报 CS0234。
            int frame = UnityEngine.Time.frameCount;
            if (frame - _spikeWindowStartFrame > SPIKE_WINDOW_FRAMES)
            {
                _spikeWindowStartFrame = frame;
                _spikeCountInWindow = 0;
            }
            _spikeCountInWindow++;
            if (_spikeCountInWindow >= SPIKE_UNRELIABLE_COUNT)
            {
                if (!_pixelUnreliableLogged)
                {
                    _pixelUnreliableLogged = true;
                    GameDebugger.Event("Input", $"{SPIKE_WINDOW_FRAMES} 帧内已出现 {_spikeCountInWindow} 次像素尖刺（阈值 {SPIKE_PIXEL_LIMIT}px/帧）：本环境 Input.mousePosition 不可靠（Linux 编辑器 GTK 错报坐标），已丢弃这些跳变；视角以 GetAxisRaw 主路径为准，后续同类尖刺不再逐条提示");
                }
                return;
            }
            if (frame - _lastSpikeWarnFrame < SPIKE_WARN_INTERVAL) return;
            _lastSpikeWarnFrame = frame;
            // 2026-10-11：降为 Event（信息级，不刷黄）。像素/轴尖刺是 Linux 编辑器 GTK 错报鼠标坐标
            // 导致的"预期内平台降级"，与上方"轴失效"路径同因，不该以警告色污染 Console。
            GameDebugger.Event("Input", msg);
        }

        // 应用逐轴灵敏度与可选平滑，返回最终视角增量
        private Vector2 ApplyLook(Vector2 raw)
        {
            Vector2 scaled = new Vector2(raw.x * _sensX, raw.y * _sensY);
            if (_smoothing && _smoothAmount > 0f)
            {
                // 一阶低通：alpha 越小越平滑（滞后越大）；amount=0 时 alpha=1 即等价于不平滑
                float alpha = Mathf.Clamp(1f - _smoothAmount, 0.01f, 1f);
                _smoothedPrev = Vector2.Lerp(_smoothedPrev, scaled, alpha);
                return _smoothedPrev * _aimScale;
            }
            _smoothedPrev = scaled;
            return scaled * _aimScale;
        }
    }
}
