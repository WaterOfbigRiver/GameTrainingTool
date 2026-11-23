using System;
using System.Globalization;
using System.IO;
using FPS_Training.Data;
using UnityEngine;

namespace FPS_Training.Debugging
{
    /// <summary>
    /// 全局调试日志（独立基础设施模块，不挂任何业务类）。
    ///
    /// 用途：排查跨模块调用链与"鼠标输入 → 视角旋转 → 空间移动 → 出弹命中"的数据一致性。
    ///
    /// 输出：Unity Console + 持久化文件（Application.persistentDataPath/FPS_Training_debug_时间戳.log），
    /// 每次启动一个新文件（不覆盖历史现场）；FileShare.ReadWrite 允许测试期间用其它程序实时查看。
    ///
    /// 级别：
    /// - EVENT 关键流程事件（导航/会话/开火/命中/锁定切换…），只要 Enabled 就输出；
    /// - WARN  非预期但可继续（尖刺被过滤、锁定失败兜底、拒绝开火…）；
    /// - ERROR 逻辑错误；
    /// - TRACE 高频逐帧数据，仅在【有输入的帧】或【到节流间隔的帧】输出（F9 可切每帧）。
    ///
    /// 热键（Play Mode 中）：
    /// - F8 日志总开关；
    /// - F9 TRACE 在"节流(每10帧+输入帧)"与"每帧"之间切换；
    /// - F10 写入一条人工分隔线（标记复现操作点，事后看日志易定位）。
    ///
    /// 每行格式：[t=游戏秒 f=帧号] [级别] [模块] 内容。帧号相同的多条 TRACE 即同一帧的完整链路。
    /// </summary>
    public static partial class GameDebugger
    {
        private const string LogPrefix = "[DBG]";

        private static StreamWriter _writer;
        private static string _logPath;
        private static string _logPathBase;   // 首个日志文件路径（轮转时据此派生 _partN.log）
        private static long _bytesWritten;    // 当前文件已写字节数（用于轮转判定）
        private static int _partIndex;        // 轮转序号
        private static int _flushCounter;
        private static bool _initialized;

        /// <summary>日志总开关（F8 切换）。默认开启：排障期零配置即产出日志。</summary>
        public static bool Enabled = true;

        /// <summary>true=TRACE 每帧输出；false=仅输入帧 + 每 TraceInterval 帧（F9 切换）。</summary>
        public static bool EveryFrame = false;

        /// <summary>节流模式下 TRACE 的输出间隔（帧）。</summary>
        public static int TraceInterval = 10;

        /// <summary>true=无输入帧也按 TraceInterval 节流输出（训练中确认"链路还活着"）；
        /// false=仅输入帧输出。TrainingLoopController 按会话是否运行自动切换：
        /// 主菜单/结算等非会话阶段挂机置 false，Console 不再刷无意义的节流 TRACE。</summary>
        public static bool TraceIdleFrames = true;

        /// <summary>是否同时镜像到 Unity Console（排障期建议开；正式提交可关以减少 Console 噪音）。</summary>
        public static bool EchoToConsole = true;

        /// <summary>当前日志文件绝对路径（启动横幅中也会打印，方便人工取文件）。</summary>
        public static string LogPath => _logPath;

        // ===== 排障辅助：级别计数 + 现场快照回调 =====
        /// <summary>本次会话累计的 ERROR 条数（结束时汇总，一眼看出"这局有没有出错"）。</summary>
        public static int ErrorCount { get; private set; }
        /// <summary>本次会话累计的 WARN 条数。</summary>
        public static int WarnCount { get; private set; }
        /// <summary>本次会话累计的 EVENT 条数。</summary>
        public static int EventCount { get; private set; }
        /// <summary>本次会话累计的 TRACE 条数（判断"TRACE 是否真的在产出"用）。</summary>
        public static int TraceCount { get; private set; }
        /// <summary>本次会话累计写入的日志行数（含所有级别与横幅）。</summary>
        public static int LineCount { get; private set; }

        /// <summary>F11「现场快照」回调：由业务侧（TrainingLoopController）注册，按下 F11 时把
        /// 当前关键状态（界面/会话/玩家位姿/输入/计分/靶数）一次性写进日志。
        /// 排查"跑到一半不对劲"时按一下，日志里就有一个完整的现场切片。</summary>
        public static event Action OnSnapshotRequest;

        // ===== 屏幕诊断条（排查"失焦后不能转/没准星"一类时序问题，2026-10-15 加）=====
        /// <summary>诊断条内容提供者：Boot 侧注册（能同时拿到输入/流程/准星引用），每帧由 Overlay 读取。</summary>
        public static Func<string> OverlayLineProvider;
        /// <summary>诊断条显隐（F7 切换）。默认显示：排障期零配置可见。</summary>
        public static bool OverlayVisible = true;
        /// <summary>诊断条界面抑制：返回 true 时本帧强制隐藏（与 F7 显隐独立叠加）。
        /// Boot 侧注册为「当前在训练 HUD 视图」——IMGUI 恒绘制在 UGUI 之上，对局中常驻左上
        /// 会压住顶栏得分/命中率（2026-10-17 用户截图反馈），菜单页照常显示。</summary>
        public static Func<bool> OverlaySuppress;

        /// <summary>单文件体积上限（字节）：超过则轮转到 _partN.log，避免长时间挂机把磁盘写满，
        /// 也避免单文件过大（曾出现 2.5MB+）导致文本编辑器打不开。</summary>
        public const long MaxLogBytes = 8L * 1024 * 1024;

        // ===== ERROR「现场回看」（2026-10-17 加）=====
        // 痛点：日志里常常只有孤零零一行 [ERROR]，要看"出错前到底发生了什么"得凭记忆
        // 向上翻几千行 TRACE，而 TRACE 默认还被节流（多数帧根本没写）。
        // 做法：维护一个最近 N 行的环形缓冲，每次写 ERROR 时自动把出错前最近的若干行
        // 以 [ERROR-CONTEXT] 块附在后面 —— 打开日志搜 [ERROR] 就能连上下文一起看到。
        private static readonly System.Collections.Generic.List<string> _recent =
            new System.Collections.Generic.List<string>();
        private const int RecentCapacity = 80;      // 环形缓冲容量（行）
        private const int ErrorContextLines = 15;   // 每条 ERROR 附带的上下文行数
        private static bool _inContext;             // 防递归：回看块自身不再入缓冲

        /// <summary>true=写 WARN 时也附带现场回看（排查"重抓失败"一类 WARN 时手动打开）。</summary>
        public static bool ContextOnWarn = false;

        /// <summary>初始化（幂等）。GameBootstrap 启动时调用一次。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                var dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                _logPath = Path.Combine(dir, $"FPS_Training_debug_{stamp}.log");
                _logPathBase = _logPath;
                _partIndex = 0;
                _bytesWritten = 0;
                _writer = new StreamWriter(
                    new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                {
                    AutoFlush = false
                };
            }
            catch (Exception e)
            {
                _writer = null;
                Debug.LogError($"[FPS_Training][DBG] 调试日志文件创建失败，将仅输出 Console: {e.Message}");
            }

            Application.quitting += Shutdown;

            Section("FPS_Training 调试日志会话开始");
            WriteLineRaw($"[ENV] dateTime={DateTime.Now:yyyy-MM-dd HH:mm:ss} platform={Application.platform} "
                + $"unityVersion={Application.unityVersion} systemLanguage={Application.systemLanguage}");
            WriteLineRaw($"[ENV] version={AppVersion.Display} buildDate={AppVersion.BuildDate} "
                + "(版本事实源见 Data/AppVersion.cs；unknown=编辑器内运行，出包脚本注入真实 git 短哈希)");
            WriteLineRaw($"[ENV] screen={Screen.width}x{Screen.height} dpi={Screen.dpi:F0} "
                + $"fullScreen={Screen.fullScreen} fullScreenMode={Screen.fullScreenMode} "
                + $"targetFrameRate={Application.targetFrameRate} timeScale={Time.timeScale} "
                + $"runInBackground={Application.runInBackground}");
            WriteLineRaw($"[ENV] persistentDataPath={Application.persistentDataPath}");
            WriteLineRaw($"[ENV] logFile={_logPath ?? "(文件不可用)"}");
            WriteLineRaw($"[ENV] layer: Target={LayerMask.NameToLayer("Target")} Environment={LayerMask.NameToLayer("Environment")} "
                + $"(层未定义=-1 会导致命中/掩体识别异常)");
            WriteLineRaw("[ENV] 热键: F8=日志开关 | F9=TRACE 每帧/节流 | F10=人工标记线 | F11=现场快照 | F6=黑块诊断(准星射线截面)。 "
                + $"当前 Enabled={Enabled} EveryFrame={EveryFrame} TraceInterval={TraceInterval}帧 TraceIdleFrames={TraceIdleFrames} EchoToConsole={EchoToConsole}");
            WriteLineRaw("[ENV] 链路阅读法: 同一帧号下 Input(键鼠原始量/路径) -> Move(角度→基向量→位移→实际位置) -> Cast/Fire/Session 即一帧完整数据流");
            WriteLineRaw("[ENV] 级别: PHASE=流程阶段(开局/暂停/结算/切模式) | EVENT=关键事件 | WARN=非预期但可继续 | ERROR=逻辑错误 | TRACE=逐帧数据");
            WriteLineRaw("[ENV] 排查入口: ① 先看 PHASE 确认流程走到哪一步；② 出错附近按帧号回看同帧 Input/Move/Cast；"
                + "③ 结尾有统计汇总(ERROR/WARN 计数)，计数为 0 即本局无异常分支；④ 单文件超过 "
                + $"{MaxLogBytes / (1024 * 1024)}MB 自动轮转到 _partN.log");
            WriteLineRaw($"[ENV] [ERROR] 行后自动附带 [ERROR-CONTEXT] 现场块（出错前最近 {ErrorContextLines} 行）——"
                + "搜 [ERROR] 即可连上下文一起看，不必向上翻几千行 TRACE；WARN 想同款回看可设 GameDebugger.ContextOnWarn=true");
            Flush();
        }

        /// <summary>每帧轮询热键（由 GameBootstrap.Update 调用）。</summary>
        public static void PollHotkeys()
        {
            if (!_initialized) Init();

            if (UnityEngine.Input.GetKeyDown(KeyCode.F8))
            {
                Enabled = !Enabled;
                if (Enabled) Section("日志已开启 (F8)");
                else { WriteLineRaw($"[{Stamp()}] [SYSTEM] 日志已关闭 (F8)，关闭期间无后续输出"); Flush(); }
            }
            if (!Enabled) return;

            if (UnityEngine.Input.GetKeyDown(KeyCode.F6))
            {
                DumpAimCrossSection();
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F7))
            {
                OverlayVisible = !OverlayVisible;
                Event("SYSTEM", $"屏幕诊断条切换为【{(OverlayVisible ? "显示" : "隐藏")}】(F7)——内容=输入/光标/流程/准星实时状态；对局 HUD 界面自动隐藏，回菜单页生效");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F9))
            {
                EveryFrame = !EveryFrame;
                Event("SYSTEM", EveryFrame
                    ? "TRACE 切换为【每帧输出】（日志量约 60行/秒）"
                    : $"TRACE 切换为【节流输出】仅输入帧 + 每 {TraceInterval} 帧");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F10))
            {
                Section(">>> 人工标记点 (F10)：复现操作起始/结束请按此插入分隔线 <<<");
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.F11))
            {
                Section(">>> 现场快照 (F11)：以下为按下瞬间的完整状态切片 <<<");
                try { OnSnapshotRequest?.Invoke(); }
                catch (Exception e) { Error("SYSTEM", $"现场快照回调抛异常: {e}"); }
                Section(">>> 现场快照结束 <<<");
            }
        }

        public static void TickFlush()
        {
            if (!Enabled || _writer == null) return;
            TickBlackBoxAuto();
            _flushCounter++;
            if (_flushCounter >= 30) { Flush(); _flushCounter = 0; }
        }

        // ===== 黑块自动取证（2026-10-19：F6 单次截面 → 常驻自动监听）=====
        // 痛点：黑板嵌在靶胸口、随靶移动且瞬态，F6 需要人在出现瞬间按键，上次实机取证未抓到现行；
        // 且旧 DescribeMaterial 只打母材质色，实例色被染黑的黑板会伪装成白色。
        // 做法：每 0.25s 轻扫可见 Renderer，命中"疑似黑板"（材质纯黑不透明、小尺寸、
        // 投影在屏幕中心 40% 区域）时带 3s 冷却自动完整取证 + 截屏存证。
        // 已知合法黑件按阈值自然豁免：血条底槽 alpha=0.5、弹孔炭黑亮度 0.24、命中标记/刀光均彩色。

        public static void Section(string title)
        {
            if (!Enabled) return;
            WriteLineRaw(string.Empty);
            WriteLineRaw($"==================== [{Stamp()}] {title} ====================");
        }

        /// <summary>
        /// 流程阶段（开局 / 暂停 / 恢复 / 结算 / 切模式 / 退出…）：比 EVENT 更醒目。
        /// 排障第一步就是"确认流程走到哪一步"，故单独成级，前后带分隔标记便于扫读。
        /// </summary>
        public static void Phase(string tag, string msg)
        {
            if (!Enabled) return;
            WriteLineRaw($"---------- [{Stamp()}] [PHASE] [{tag}] {msg} ----------");
            if (EchoToConsole) Debug.Log($"{LogPrefix}[{tag}] [PHASE] {msg}");
        }

        // ===== 级别入口 =====
        public static void Event(string tag, string msg) { if (Enabled) Write("EVENT", tag, msg); }
        public static void Warn(string tag, string msg) { if (Enabled) Write("WARN ", tag, msg); }
        public static void Error(string tag, string msg) { if (Enabled) Write("ERROR", tag, msg); }

        /// <summary>
        /// 高频逐帧数据。
        /// </summary>
        /// <param name="hasInput">本帧是否有实际输入（鼠标增量/移动轴/开火/跳跃）。
        /// 节流模式下，输入帧必定输出——鼠标-移动关系排查只关心有操作的帧。</param>
        public static void Trace(string tag, string msg, bool hasInput = false)
        {
            if (!Enabled) return;
            if (EveryFrame || hasInput || (TraceIdleFrames && Time.frameCount % TraceInterval == 0))
                Write("TRACE", tag, msg);
        }

        public static void Flush()
        {
            try { _writer?.Flush(); } catch { /* 退出阶段文件可能已关闭 */ }
        }

        public static void Shutdown()
        {
            if (!_initialized) return;
            try
            {
                if (Enabled)
                {
                    Section("FPS_Training 调试日志会话结束");
                    // 收尾统计：训练后排查先看这两个数字 —— ERROR 为 0 说明本局没有走进任何错误分支。
                    WriteLineRaw($"[{Stamp()}] [SYSTEM] 统计汇总: ERROR={ErrorCount} WARN={WarnCount} EVENT={EventCount} TRACE={TraceCount}"
                        + $" 总行数={LineCount} | 日志: {_logPath ?? "(不可用)"}");
                    WriteLineRaw($"[{Stamp()}] [SYSTEM] 判读: ERROR>0 → 在日志里搜 [ERROR] 定位；"
                        + "WARN>0 → 多为平台降级/输入异常等非致命分支，按 [WARN ] 逐条核对是否影响手感");
                }
                Flush();
                _writer?.Dispose();
            }
            catch { /* 忽略退出异常 */ }
            _writer = null;
            _initialized = false;
        }

        // ===== 内部 =====
        private static void Write(string level, string tag, string msg)
        {
            switch (level)
            {
                case "ERROR": ErrorCount++; break;
                case "WARN ": WarnCount++; break;
                case "EVENT": EventCount++; break;
                case "TRACE": TraceCount++; break;
            }
            // 上下文快照必须在写入本行之前取，否则回看块里第一条就是这条 ERROR 自己
            string[] ctx = (level == "ERROR" || (level == "WARN " && ContextOnWarn)) ? SnapshotRecent() : null;
            WriteLineRaw($"[{Stamp()}] [{level}] [{tag}] {msg}");
            if (!EchoToConsole) return;
            switch (level)
            {
                case "ERROR": Debug.LogError($"{LogPrefix}[{tag}] {msg}"); break;
                case "WARN ": Debug.LogWarning($"{LogPrefix}[{tag}] {msg}"); break;
                default: Debug.Log($"{LogPrefix}[{tag}] {msg}"); break;
            }
            if (ctx != null && ctx.Length > 0) DumpContext(level, ctx);
        }

        /// <summary>取最近若干行的副本（供 ERROR/WARN 现场回看）。</summary>
        private static string[] SnapshotRecent()
        {
            int n = Mathf.Min(ErrorContextLines, _recent.Count);
            if (n <= 0) return null;
            var arr = new string[n];
            _recent.CopyTo(_recent.Count - n, arr, 0, n);
            return arr;
        }

        /// <summary>把出错前的现场行以 [X-CONTEXT] 块写入日志（回看块自身不入缓冲，避免自引用膨胀）。</summary>
        private static void DumpContext(string level, string[] ctx)
        {
            if (_inContext) return;
            _inContext = true;
            try
            {
                var mark = level == "ERROR" ? "ERROR-CONTEXT" : "WARN-CONTEXT";
                WriteLineRaw($"[{Stamp()}] [{mark}] ↓ 出错前最近 {ctx.Length} 行现场（自动附带；再往上是更早日志）");
                foreach (var l in ctx) WriteLineRaw("    | " + l);
                WriteLineRaw($"[{Stamp()}] [{mark}] ↑ 现场结束（{level.Trim()} 行见上一行）");
            }
            finally { _inContext = false; }
        }

        private static string Stamp()
            => $"t={Time.time,8:F3}s f={Time.frameCount,5}";

        private static void WriteLineRaw(string line)
        {
            LineCount++;
            if (!_inContext)
            {
                _recent.Add(line);
                if (_recent.Count > RecentCapacity) _recent.RemoveAt(0);
            }
            if (_writer == null) { Debug.Log(line); return; }
            try
            {
                _writer.WriteLine(line);
                _bytesWritten += (long)line.Length + 2;
                if (_bytesWritten >= MaxLogBytes) Rotate();
            }
            catch { /* 单行写入失败不影响游戏 */ }
        }

        /// <summary>单文件超过 <see cref="MaxLogBytes"/> 时轮转到 _partN.log。
        /// 长时间挂机（综合战术单局 5 分钟 × 多局 + TRACE 每帧）会持续写日志，单文件过大既难打开
        /// 也可能占满磁盘；旧文件全部保留，便于事后逐段回溯。</summary>
        private static void Rotate()
        {
            try { _writer.Flush(); _writer.Dispose(); }
            catch { /* 退出阶段文件可能已关闭 */ }
            _partIndex++;
            var next = _logPathBase.Substring(0, _logPathBase.Length - 4) + $"_part{_partIndex}.log";
            try
            {
                _writer = new StreamWriter(
                    new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                { AutoFlush = false };
                _logPath = next;
                _bytesWritten = 0;
            }
            catch (Exception e)
            {
                _writer = null;
                Debug.LogError($"[FPS_Training][DBG] 日志轮转失败，后续仅输出 Console: {e.Message}");
            }
            WriteLineRaw($"[{Stamp()}] [SYSTEM] 单文件超过 {MaxLogBytes / (1024 * 1024)}MB，已轮转到 {next}（旧文件保留，便于回溯）");
        }

        // ===== 格式化辅助（统一小数位，方便日志对比）=====
        public static string Fmt(Vector3 v) =>
            "(" + v.x.ToString("F3", CultureInfo.InvariantCulture) + ","
                + v.y.ToString("F3", CultureInfo.InvariantCulture) + ","
                + v.z.ToString("F3", CultureInfo.InvariantCulture) + ")";

        public static string Fmt(Vector2 v) =>
            "(" + v.x.ToString("F3", CultureInfo.InvariantCulture) + ","
                + v.y.ToString("F3", CultureInfo.InvariantCulture) + ")";

        public static string Fmt(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
        public static string Fmt2(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
        public static string Fmt4(float v) => v.ToString("F4", CultureInfo.InvariantCulture);
    }
}
