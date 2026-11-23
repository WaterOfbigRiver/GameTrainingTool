using System.Text;
using FPS_Training.Data;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FPS_Training.Core.Input
{
    /// <summary>
    /// InputService 的每帧主循环（Tick）：视角输入多路径裁决（RAW / 零轴探测 / 像素兜底）、
    /// 焦点与光标锁漂移监视、移动键逻辑按住态机（UpdateMoveKeys 系列）、诊断汇总。
    /// 字段、绑定查询与光标锁定管线分别定义在主文件与 InputService.Cursor.cs。
    /// </summary>
    public partial class InputService
    {
        public void Tick()
        {
            _aimPressed = UnityEngine.Input.GetMouseButtonDown(1);   // 右键开镜边沿（菜单下也采集，但仅训练中响应）
            // 起跳瞬间开启"移动键保持窗口"：滞空期间 W 的 keydown/keyup 常因 W+Space 同时按下
            // （键盘 N-key rollover）而丢失或误报，若照常释放就会出现"落地后必须重按方向键"。
            if (IsJumping)
            {
                _jumpHoldUntil = UnityEngine.Time.time + JUMP_MOVE_HOLD_SECONDS;
                GameDebugger.Event("Input", $"跳跃键按下 -> 移动键保持窗口 {JUMP_MOVE_HOLD_SECONDS}s（滞空期间的漏报/误报不再中断移动）");
            }
            UpdateMoveKeys();   // 每帧刷新移动键逻辑按住态（即使菜单提前 return 也会执行，保证状态始终最新）
            TickGamepad();      // 手柄：扳机边沿 / 活动检测 / Auto 模式裁决 / Start(暂停)；无手柄时近乎零开销
            // 焦点监视：Linux 编辑器里点了 Console / 层级面板 / 其它页签后，Game View 会失焦，
            // Unity 从此不再向游戏派发鼠标/键盘事件——表现为"画面还在动，但点什么都没反应"，
            // 而日志里连一次点击都记录不到（曾据此误判为按钮接线失效）。此处显式提示，便于一眼定位。
            bool focused = Application.isFocused;
            if (focused != _lastFocused)
            {
                _lastFocused = focused;
                if (focused)
                {
                    GameDebugger.Event("Input", "窗口重新获得焦点，鼠标/键盘恢复派发（移动键以 GetKey 为基准，聚焦后自动恢复）");
                    // Linux 下应用失焦时系统会释放光标锁（lockState 被重置为 None），Unity/GTK 重新聚焦后
                    // 不会自动恢复；而本服务 _locked 标志仍为 true -> 主路径 GetAxisRaw 恒 0，视角转不动，
                    // 表现为"开局/开始自测后鼠标不能控制视野方向"（2026-10-15 用户实测）。
                    // 焦点恢复时若处于锁定态，立即重新套用光标模式，不等零轴探测自愈
                    // （探测依赖 mousePosition，失焦回来后同样不可靠）。
                    if (_locked) ReapplyCursorLock("焦点恢复");
                }
                else
                {
                    GameDebugger.Warn("Input", "窗口失去焦点：Unity 不再向游戏派发鼠标/键盘事件（Linux 编辑器常见——点了 Console/层级/其它页签会使 Game View 失焦）。请点回 Game View 恢复（建议勾选 Maximize on Play）；失焦期间点击不会有任何反应");
                    // true→false 边沿通知：对局运行中由 Boot 层自动暂停（状态可见化），避免
                    // "光标锁被系统释放 → 静默漂移 → 玩家回来后没准星/不能转"的困惑（2026-10-15 用户实测）。
                    OnFocusLost?.Invoke();
                }
            }

            // 光标锁漂移守卫：聚焦状态下 _locked=true 但实际 lockState 已被释放（Alt-Tab 残留、
            // WM 抖动、Unity 聚焦恢复失败）——不重抓则视角永远转不动。重新锁定成功后
            // lockState != None，此条件天然不再触发，无每帧开销与日志刷屏。
            // 排除态：轴已判失效 / None 常驻兜底 / 解锁探测窗——None 是这些态的目标模式，重抓反而破坏兜底。
            if (_locked && focused && Cursor.lockState == CursorLockMode.None
                && !_useConfined && !_axisDead && !_unlockFallback && _unlockProbeRemain <= 0)
            {
                // W1（2026-10-21，WebGL）：桌面端继续走自动重抓；WebGL 下改为"触发暂停"。
                // 浏览器保留 ESC 作为解锁手势（Unity 收不到该 keydown），且重锁必须在用户手势内
                // 发起、Chrome 解锁后还有约 1.25s 冷却 —— 自动重抓在 WebGL 必然失败。
                // 这里把"锁丢了"从"需要自愈的故障"重新定义为"玩家请求暂停"：不重抓，
                // 改派 OnPausePressed；玩家点暂停菜单的「继续」即是一次点击手势，
                // TogglePause 恢复分支里的 SetLockState(true) 正好落在手势内，重锁得以成功。
                if (PlatformIsWebGL)
                {
                    if (!_webglLockLostNotified)
                    {
                        _webglLockLostNotified = true;
                        GameDebugger.Event("Input", "WebGL：指针锁丢失（浏览器 ESC 解锁）-> 不自动重抓，"
                            + "转为触发暂停；恢复请点击暂停菜单的『继续』（在点击手势内重新锁定）");
                        OnPausePressed?.Invoke();
                    }
                }
                else
                {
                    ReapplyCursorLock("锁定漂移");
                }
            }
            else
            {
                // 离开"锁漂移"态（锁已恢复 / 未锁定 / 处于兜底态）→ 复位边沿，
                // 保证下一次真正丢失时仍能触发一次暂停（否则一局内只能暂停一次）
                _webglLockLostNotified = false;
            }

            // 重抓生效验证（下一帧复核）：GTK 下设 Locked 可能静默失败（读回值不变）。
            // 验证失败即打 WARN——这是"自愈为何没生效"的直接证据（2026-10-15 用户实测仍不能转）。
            if (_pendingVerifyFrame >= 0 && UnityEngine.Time.frameCount >= _pendingVerifyFrame)
            {
                if (Cursor.lockState != _pendingVerifyMode)
                    GameDebugger.Warn("Input", $"重抓验证失败[{_pendingVerifyReason}]: 上帧设 {_pendingVerifyMode} 本帧实际 {Cursor.lockState}"
                        + $"（GTK 未生效；漂移守卫会持续重试，若持续失败请把本条与快照发开发者）");
                else
                    GameDebugger.Event("Input", $"重抓验证通过[{_pendingVerifyReason}]: lockState={Cursor.lockState}");
                _pendingVerifyFrame = -1;
            }

            // 状态指纹：聚焦/锁标志/光标模式/可见性 任一变化打一条 EVENT（其余帧静默，不刷屏）
            string fingerprint = $"{Application.isFocused}|{_locked}|{Cursor.lockState}|{Cursor.visible}";
            if (fingerprint != _lastFingerprint)
            {
                _lastFingerprint = fingerprint;
                GameDebugger.Event("Input", $"输入状态变化: 聚焦={Application.isFocused} 锁标志={_locked} 光标={Cursor.lockState}/{(Cursor.visible ? "可见" : "隐藏")}"
                    + $" axisDead={_axisDead} lookPath={LastLookPath}");
            }

            // 未锁定时（主菜单/暂停/结算）不处理视角输入：
            // 1) 避免菜单下鼠标移动旋转背景相机；
            // 2) 避免 fallback 读 mousePosition 触发 Linux Gtk 位置警告。
            if (!_locked)
            {
                _unlockProbeRemain = 0;   // 暂停/结算会打断探测窗（SetLockState(false) 已恢复可见光标）
                _frameLookDelta = Vector2.zero;
                LastLookPath = Localization.Tr("未锁定(视角门控)");
                DiagLine = $"{Localization.Tr("聚焦")}:{(Application.isFocused ? 1 : 0)} {Localization.Tr("锁")}:0/{Cursor.lockState}/{(Cursor.visible ? Localization.Tr("光标可见") : Localization.Tr("隐藏"))} {Localization.Tr("增量")}:0 {Localization.Tr("轴")}:{Localization.Tr("未锁定")}";
                // 仍需响应开火/暂停按键
                if (UnityEngine.Input.GetMouseButtonDown(0))
                {
                    GameDebugger.Event("Input", $"未锁定状态下鼠标左键按下（UI 点击）cursor={Cursor.lockState}/{(Cursor.visible ? "可见" : "隐藏")}");
                }
                if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
                {
                    GameDebugger.Event("Input", "未锁定状态下 Esc 按下 -> 触发 OnPausePressed");
                    OnPausePressed?.Invoke();
                }
                return;
            }

            var ax = UnityEngine.Input.GetAxisRaw("Mouse X");
            var ay = UnityEngine.Input.GetAxisRaw("Mouse Y");
            bool axisAlive = Mathf.Abs(ax) > AXIS_EPS || Mathf.Abs(ay) > AXIS_EPS;
            string path;                       // 本帧视角输入实际走的路径（日志诊断用）
            var mpos = Vector3.zero;
            bool mposRead = false;             // 只在真正需要时读 mousePosition（减少 GTK 查询）

            if (_unlockProbeRemain > 0)
            {
                // 解锁探测窗：Locked 下 mousePosition 冻结、位置证据不可得（2026-10-17 实测 1700+ 帧
                // 探测零命中），短暂 None 直接采样——None 下轴复现或指针位移任一出现即实锤"抓取吞事件"。
                _framesProbe++;
                mpos = UnityEngine.Input.mousePosition;
                mposRead = true;
                var cur = new Vector2(mpos.x, mpos.y);
                var moved = _hasLastMouse ? cur - _lastMousePos : Vector2.zero;
                _lastMousePos = cur;
                _hasLastMouse = true;
                _unlockProbeRemain--;
                if (axisAlive || moved.sqrMagnitude > POINTER_MOVE_EPS_SQ)
                {
                    // 实锤：Locked 下轴恒 0，解锁即有量/有位移 -> 常驻 None+像素差值兜底，本帧立即出视角
                    _unlockProbeRemain = 0;
                    _axisDead = true;
                    _axisDeadProven = true;    // 进程内保持：下一局开局直接走兜底，不再重熬零轴帧
                    _unlockFallback = true;
                    _unlockProven = true;
                    _probeConfirmed++;
                    _hasLastMouse = false;   // 切模式重定位光标，旧基准不可比
                    GameDebugger.Event("Input", $"解锁探测实锤（零轴 {_zeroAxisFrames} 帧且 Locked 下位置证据不可得；解锁即{(axisAlive ? "轴复现" : $"指针位移 {GameDebugger.Fmt(moved)}px")}）——Locked 抓取吞掉本输入源的鼠标事件，常驻切 None+像素差值兜底（本会话保持；光标全程隐藏，回中自动处理屏幕边界）");
                    path = TickPixelDelta(mpos);
                }
                else if (_unlockProbeRemain == 0)
                {
                    // 未见位移：鼠标确实没动。回 Locked 并冷却（不重置零轴计数，由冷却门控下次探测）
                    _nextUnlockProbeTime = UnityEngine.Time.time + UNLOCK_PROBE_COOLDOWN;
                    Cursor.lockState = _useConfined ? CursorLockMode.Confined : CursorLockMode.Locked;
                    if (Cursor.lockState == CursorLockMode.None && !_useConfined)
                        Cursor.lockState = CursorLockMode.Confined;
                    Cursor.visible = false;
                    _hasLastMouse = false;
                    _pendingVerifyMode = Cursor.lockState;
                    _pendingVerifyFrame = UnityEngine.Time.frameCount + 1;
                    _pendingVerifyReason = "解锁探测复位";
                    _frameLookDelta = Vector2.zero;
                    path = Localization.Tr("PROBE(未见位移，回锁定)");
                    GameDebugger.Event("Input", $"解锁探测 {UNLOCK_PROBE_FRAMES} 帧未见指针位移——鼠标确实未动，回 Locked（{UNLOCK_PROBE_COOLDOWN:F0}s 冷却后再探）");
                }
                else
                {
                    _frameLookDelta = Vector2.zero;
                    path = Localization.Tr("PROBE(解锁探测 剩{0}帧)", _unlockProbeRemain);
                }
            }
            else if (axisAlive && !_unlockFallback)
            {
                // 主路径：相对位移轴（Locked 抓取成功 / Confined 下同样可用）。
                // 轴非零即说明该路径健康，直接接管——像素差值只在轴失效时才用，
                // 因为 Linux 编辑器的 mousePosition 实测会在 400~500px 量级来回跳（GTK 错报坐标）。
                // 尖刺过滤：Linux GTK 偶发上报错误鼠标坐标，单帧轴值可达数百 px（阈值 40≈400px）；
                // 真实甩枪 60fps 下单帧很难超 400px（≈24000px/s），超过即判为平台层跳变并丢弃该轴分量，
                // 否则表现为"横向移动鼠标，视角动不动看到天上/地上"。
                if (Mathf.Abs(ax) > SPIKE_AXIS_LIMIT) { WarnSpike($"X 轴尖刺被丢弃 rawAx={ax:F3}(≈{ax * 10f:F0}px)"); ax = 0f; }
                if (Mathf.Abs(ay) > SPIKE_AXIS_LIMIT) { WarnSpike($"Y 轴尖刺被丢弃 rawAy={ay:F3}(≈{ay * 10f:F0}px)"); ay = 0f; }
                _frameLookDelta = ApplyLook(new Vector2(ax, ay) * LOOK_AXIS_SCALE);
                _zeroAxisFrames = 0;
                _framesRaw++;
                path = "RAW(GetAxisRaw)";
            }
            else if (_axisDead || _unlockFallback)
            {
                // 兜底路径：轴已被确认失效（指针在动但轴恒为 0），或已常驻 None 兜底——用像素差值。
                mpos = UnityEngine.Input.mousePosition;
                mposRead = true;
                var pixelPath = TickPixelDelta(mpos);
                if (pixelPath.StartsWith("PIXEL", System.StringComparison.Ordinal)) _framesPixel++;
                else _framesSwitch++;   // 回中帧（下一帧恢复 None 并重置基准）
                path = pixelPath;
            }
            else
            {
                // 轴为 0：可能只是鼠标没动（正常），也可能是轴路径失效。
                // 每 ZERO_AXIS_PROBE_FRAMES 帧抽样一次指针位置：只有"指针确实移动了、轴仍为 0"才判失效。
                _zeroAxisFrames++;
                if (_zeroAxisFrames % ZERO_AXIS_PROBE_FRAMES == 0)
                {
                    var probe = UnityEngine.Input.mousePosition;
                    mpos = probe;
                    mposRead = true;
                    bool firstSample = !_hasLastMouse;
                    var moved = firstSample ? Vector2.zero : new Vector2(probe.x - _lastMousePos.x, probe.y - _lastMousePos.y);
                    _lastMousePos = new Vector2(probe.x, probe.y);
                    _hasLastMouse = true;
                    if (!firstSample && moved.sqrMagnitude > POINTER_MOVE_EPS_SQ)
                    {
                        _axisDead = true;
                        _axisDeadProven = true;   // 进程内保持：避免每局重新熬一轮零轴才降级
                        _hasLastMouse = false;   // 切模式会重定位光标，旧基准不可比
                        if (!_axisDeadLogged)
                        {
                            _axisDeadLogged = true;
                            // 用 Event 而非 Warn：Linux 编辑器上这是"预期内的平台降级"（实测 RAW 与 PIXEL
                            // 会交替出现），不是异常，不必刷黄；仍完整写入日志文件供排查。
                            GameDebugger.Event("Input", $"零轴 {_zeroAxisFrames} 帧且指针位移 {GameDebugger.Fmt(moved)}px（指针在动但 GetAxisRaw 为 0），判定轴路径失效 -> 转 {FallbackLockMode}+像素差值兜底；轴恢复后会自动切回主路径（不再定时重试 Locked，避免反复拽光标刷新 GTK 错误）");
                        }
                    }
                }
                if (_axisDead)
                {
                    _frameLookDelta = Vector2.zero;
                    _framesSwitch++;
                    path = Localization.Tr("SWITCH(轴失效，下一帧起用像素差值)");
                }
                else if (_zeroAxisFrames >= LOCKED_ZERO_STUCK_FRAMES
                         && UnityEngine.Time.time >= _nextUnlockProbeTime
                         && !_useConfined)
                {
                    // Locked 下 mousePosition 冻结，位置证据永远拿不到 -> 隐形解锁探测（详见字段区注释）
                    _unlockProbeRemain = UNLOCK_PROBE_FRAMES;
                    _probeLaunched++;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = false;   // 光标保持隐藏：探测全程无视觉变化
                    _hasLastMouse = false;
                    mpos = UnityEngine.Input.mousePosition;
                    mposRead = true;
                    _lastMousePos = new Vector2(mpos.x, mpos.y);
                    _hasLastMouse = true;
                    _frameLookDelta = Vector2.zero;
                    path = Localization.Tr("PROBE(零轴 {0} 帧 -> 隐形解锁探测 {1} 帧)", _zeroAxisFrames, UNLOCK_PROBE_FRAMES);
                    GameDebugger.Event("Input", $"零轴 {_zeroAxisFrames} 帧且 Locked 下 mousePosition 冻结（位置证据不可得）-> 隐形解锁探测 {UNLOCK_PROBE_FRAMES} 帧（光标保持隐藏；此间移动鼠标即实锤切兜底）");
                }
                else
                {
                    _frameLookDelta = Vector2.zero;
                    _framesZero++;
                    path = Localization.Tr("ZERO(零轴 {0} 帧；指针未动属正常，不切模式)", _zeroAxisFrames);
                }
            }

            if (UnityEngine.Input.GetMouseButtonDown(0))
            {
                GameDebugger.Event("Input", $"开火键按下(左键边沿) | path={path} lookDelta={GameDebugger.Fmt(_frameLookDelta)} mousePosition={(mposRead ? FmtMouse(mpos) : "(未读)")}");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                GameDebugger.Event("Input", $"Esc 按下 -> 触发 OnPausePressed | cursor={Cursor.lockState}");
                OnPausePressed?.Invoke();
            }

            // 手柄右摇杆视角：在鼠标 RAW / 像素兜底各路径都算完后**追加**（§5.3）。
            // 摇杆是"位置输入"（持续转动），已在 GamepadLookDelta 内乘 dt 换算成本帧角度，
            // 与鼠标增量量纲对齐；未接手柄或 KBM 模式时恒为零，此段不生效（零回归）。
            var padLook = GamepadLookDelta();
            if (padLook.sqrMagnitude > 1e-8f)
            {
                _frameLookDelta += padLook;
                path = "PAD";   // 诊断：一眼看出这局视角走的是手柄还是鼠标
            }

            // 输入链路逐帧汇总：鼠标原始量 -> 路径 -> 最终视角增量 + 移动轴/开火/跳跃。
            // 与同帧号的 [Move] 日志对照即可看到"鼠标移动→空间转向/移动"的完整关系。
            var move = MoveAxis;
            bool firing = UnityEngine.Input.GetMouseButton(0);
            bool jump = UnityEngine.Input.GetKeyDown(KeyCode.Space);
            bool crouch = IsCrouchPressed;
            bool prone = IsPronePressed;
            bool sprint = IsSprintHeld;
            bool hasInput = _frameLookDelta.sqrMagnitude > 1e-8f || move.sqrMagnitude > 1e-8f || firing || jump || crouch || prone || sprint;
            // X1（2026-10-21）：关闭调试时跳过整条字符串的构造（含 MoveKeysDebug() 与多次 Fmt）
            if (GameDebugger.Enabled)
                GameDebugger.Trace("Input",
                    $"path={path} cursor={Cursor.lockState}/{(Cursor.visible ? "可见" : "隐藏")} axisDead={_axisDead} unlockFb={_unlockFallback} zeroAxis={_zeroAxisFrames} | "
                    + $"rawAxis=({ax:F4},{ay:F4}) mpos={(mposRead ? FmtMouse(mpos) : "(未读)")} -> lookDelta={GameDebugger.Fmt(_frameLookDelta)}° | "
                    + $"moveAxis={GameDebugger.Fmt(move)} keys=[{MoveKeysDebug()}] firing={firing} jump={jump} crouch={crouch} prone={prone} sprint={sprint}",
                    hasInput);

            // 周期摘要（每 30s 一条）：把"这一局视角到底走的哪条路"固化到日志里。
            // 排查"转不动 / 忽快忽慢"时不必逐帧翻 TRACE——RAW 与 PIXEL 的占比就是结论。
            if (UnityEngine.Time.time >= _nextInputSummaryTime)
            {
                _nextInputSummaryTime = UnityEngine.Time.time + INPUT_SUMMARY_SECONDS;
                GameDebugger.Event("Input", LookStatsLine());
            }

            LastLookPath = path;
            DiagLine = $"{Localization.Tr("聚焦")}:{(Application.isFocused ? 1 : 0)} {Localization.Tr("锁")}:1/{Cursor.lockState}/{(Cursor.visible ? Localization.Tr("光标可见") : Localization.Tr("隐藏"))} "
                + $"{Localization.Tr("轴")}:{(_axisDead || _unlockFallback ? Localization.Tr("像素兜底") : "RAW")} {Localization.Tr("路径")}:{path} {Localization.Tr("增量")}:{GameDebugger.Fmt2(_frameLookDelta.x)},{GameDebugger.Fmt2(_frameLookDelta.y)}";
        }

        /// <summary>每帧刷新 8 个移动键的"逻辑按住"态（即使菜单/未锁定也会执行，保证状态始终最新）。</summary>
        private void UpdateMoveKeys()
        {
            for (int i = 0; i < MOVE_KEY_COUNT; i++)
                TickMoveKey(i);
        }

        /// <summary>单键逻辑态机（2026-10-12 二次修正）：
        ///  · GetKey 为真 → 锁存按住（并撤销任何进行中的释放确认，即"伪 keyup"被忽略）；
        ///  · 释放判据改为【连续 MOVE_RELEASE_CONFIRM_FRAMES 帧无 GetKey】，不再信任单次 keyup
        ///    —— 本环境 keyup 既会被吞也会被误报：吞掉时旧逻辑要等 1s 兜底才停（"松手还走一会"），
        ///      误报时旧逻辑立刻停（"跳跃落地后必须重按"），两头都不对；
        ///  · 起跳后的 JUMP_MOVE_HOLD_SECONDS 窗口内不释放，根治"落地后需重按"。</summary>
        private void TickMoveKey(int i)
        {
            var k = MoveKeyCodes[i];
            bool raw = UnityEngine.Input.GetKey(k);
            bool down = UnityEngine.Input.GetKeyDown(k);
            bool up = UnityEngine.Input.GetKeyUp(k);
            _raw[i] = raw || down;

            if (raw || down)
            {
                if (_releaseFrames[i] > 0 && _held[i])
                    GameDebugger.Event("Input", $"移动键 {MoveKeyNames[i]}：释放确认期间又收到 GetKey，判定【伪 keyup】已忽略（保留按住态）");
                else if (!_held[i])
                {
                    GameDebugger.Event("Input", $"移动键按下 {MoveKeyNames[i]}（锁存按住；释放需连续 {MOVE_RELEASE_CONFIRM_FRAMES} 帧无 GetKey）");
                    if (!_moveSelfCheckDone) { _moveSelfCheckDone = true; LogMoveSelfCheck(MoveKeyNames[i]); }
                }
                _held[i] = true;
                _releaseFrames[i] = 0;
                return;
            }

            if (!_held[i]) { _releaseFrames[i] = 0; return; }

            // 跳跃滞空保持窗口：起跳后这段时间内不释放移动键（见方法注释）
            if (UnityEngine.Time.time < _jumpHoldUntil)
            {
                _releaseFrames[i] = 0;
                return;
            }

            if (up)
                GameDebugger.Event("Input", $"移动键 {MoveKeyNames[i]} 收到 keyup（不作释放依据：本环境 keyup 会被吞也会误报；按连续 {MOVE_RELEASE_CONFIRM_FRAMES} 帧无按键判定）");

            _releaseFrames[i]++;
            if (_releaseFrames[i] >= MOVE_RELEASE_CONFIRM_FRAMES)
            {
                _held[i] = false;
                _releaseFrames[i] = 0;
                GameDebugger.Event("Input", $"移动键释放 {MoveKeyNames[i]}（连续 {MOVE_RELEASE_CONFIRM_FRAMES} 帧无 GetKey）");
            }
        }

        /// <summary>移动键首次按下时的链路自检：把"键盘事件能不能被 Unity 收到"相关的环境状态
        /// （窗口焦点 / 输入法 / UI 键盘导航 / 光标模式 / 按键轴可用性）一次性打出，
        /// 供"WASD 按了没反应"时一眼定位是环境吞键还是逻辑问题。</summary>
        private void LogMoveSelfCheck(string keyName)
        {
            var es = EventSystem.current;
            float axh = UnityEngine.Input.GetAxisRaw("Horizontal");
            float axv = UnityEngine.Input.GetAxisRaw("Vertical");
            GameDebugger.Event("Input",
                $"【移动链路自检】首次按下 {keyName} | 焦点={Application.isFocused}（false=Unity 收不到键盘，点回 Game View）"
                + $" | IME={UnityEngine.Input.imeCompositionMode}（输入法激活会吞键，进训练已强制 Off）"
                + $" | UI键盘导航={(es != null ? es.sendNavigationEvents.ToString() : "无EventSystem")}（训练中应为 False，否则方向键被 UI 吃掉）"
                + $" | 按键轴(H/V)=({axh.ToString("F2")},{axv.ToString("F2")})（非 0 说明轴路径可用，可作为冗余源）"
                + $" | 光标={Cursor.lockState} 平台={Application.platform}");
        }

        /// <summary>移动键诊断串（每键"逻辑态/原始态"）：一眼区分
        /// "Unity 根本没上报按键"（原始态为 -，多为失焦 / 输入法拦截）与
        /// "逻辑态机吞了输入"（原始态为按却未锁存，标记"未锁存!"）。</summary>
        private string MoveKeysDebug()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < MOVE_KEY_COUNT; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(MoveKeyNames[i]).Append(':').Append(_held[i] ? "按住" : (_raw[i] ? "未锁存!" : "-"));
            }
            if (_axisFallbackUsed) sb.Append(" [走轴冗余源]");
            return sb.ToString();
        }

        /// <summary>鼠标像素坐标格式化（整数，便于与屏幕分辨率对照）</summary>
        private static string FmtMouse(Vector3 p) => $"({p.x:F0},{p.y:F0})";
    }
}
