using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace FPS_Training.Debugging
{
    /// <summary>
    /// 按钮点击测试日志（UI 交互埋点）——**开发期设施，验收结束后可整体删除**。
    ///
    /// 目的：回答三个只有走查时才问得出、跑完就消失的问题：
    ///   ① 这个按钮到底**有没有被按下**（UI 遮挡 / 射线被吞 / 焦点不在 Game View 都会表现为"点了没反应"）；
    ///   ② 按下瞬间**系统在什么状态**（当前页 / 是否暂停 / 是否有会话），据此判断反应是否符合设计期望；
    ///   ③ 这次走查**覆盖了哪些按钮、还有哪些没点到**（结束时输出未点击清单 = 走查覆盖度报告）。
    ///
    /// 为什么单独成文件：主日志（<c>FPS_Training_debug_*.log</c>）以"每帧链路"为主、单局几十 MB；
    /// 点击日志要的是"一行一次点击 + 收尾汇总"，颗粒度与读法都不同。
    /// 为便于把某次点击与主日志同帧链路对齐，每行除自带时间戳帧号外，还会镜像一行到主日志（tag=UICLICK，
    /// 由 <see cref="EchoToMainLog"/> 控制）。
    ///
    /// 覆盖面：统一在 <c>ViewBase.CreateButton</c> 里挂钩子（一处改动、全项目按钮生效）；
    /// 不走 CreateButton 的少量按钮（色板、下拉遮罩）用 <see cref="Wrap"/> 显式包一层。
    ///
    /// 文件：<c>Application.persistentDataPath/FPS_Training_uiclick_时间戳.log</c>，超 8MB 轮转到 _partN.log。
    /// </summary>
    public static class UiClickLog
    {
        // ===== 开关（删除本设施时用它们先做降级验证）=====
        /// <summary>总开关：false 时完全不记录（调用点保留，几乎零开销）。</summary>
        public static bool Enabled = true;

        /// <summary>是否把每次点击镜像到主日志 GameDebugger（tag=UICLICK），用于帧级对齐。</summary>
        public static bool EchoToMainLog = true;

        /// <summary>运行时上下文提供者（由 Boot 注册）：返回"当前页 / 暂停 / 会话 / 语言版本"等现场信息。</summary>
        public static Func<string> ContextProvider;

        /// <summary>当前日志文件绝对路径。</summary>
        public static string LogPath => _logPath;

        /// <summary>本次累计点击次数。</summary>
        public static int TotalClicks { get; private set; }

        /// <summary>已登记的按钮数（= 建过 UI 的按钮数）。</summary>
        public static int RegisteredButtonCount => _registered.Count;

        private const long MaxLogBytes = 8L * 1024 * 1024;
        private const int FlushEvery = 10;   // 每 10 行刷一次：走查中断也能拿到最近的点击

        private static StreamWriter _writer;
        private static string _logPath;
        private static string _logPathBase;
        private static long _bytesWritten;
        private static int _partIndex;
        private static int _sinceFlush;
        private static int _seq;
        private static bool _initialized;

        // key = "视图名.按钮名"
        private static readonly Dictionary<string, string> _registered = new Dictionary<string, string>();
        private static readonly Dictionary<string, int> _counts = new Dictionary<string, int>();
        private static readonly Dictionary<string, string> _expects = new Dictionary<string, string>();

        private static string Key(string viewName, string btnName)
            => $"{viewName ?? "?"}.{btnName ?? "?"}";

        /// <summary>初始化（幂等）：首次 Register/Log 自动调用；GameBootstrap 也可显式调用以便早期建档。</summary>
        public static void Init()
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                var dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                _logPath = Path.Combine(dir, $"FPS_Training_uiclick_{stamp}.log");
                _logPathBase = _logPath;
                _writer = new StreamWriter(
                    new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                { AutoFlush = false };
            }
            catch (Exception e)
            {
                _writer = null;
                Debug.LogWarning($"[FPS_Training][UICLICK] 点击日志文件创建失败，本次不记录点击: {e.Message}");
            }

            Application.quitting += Shutdown;

            WriteLineRaw("==================================================================");
            WriteLineRaw("FPS_Training 按钮点击测试日志（开发期埋点，验收通过后连同本设施一并删除）");
            WriteLineRaw($"dateTime={DateTime.Now:yyyy-MM-dd HH:mm:ss} unity={Application.unityVersion}");
            WriteLineRaw($"logFile={_logPath ?? "(不可用)"}");
            WriteLineRaw("行格式: [seq=N t=秒 f=帧] 视图.按钮名「界面文本」 expect=设计期望 | ctx=点击现场");
            WriteLineRaw("用法: ① 搜按钮名确认是否被按下；② 看 ctx 判断点击时系统状态是否正确；");
            WriteLineRaw("      ③ 结尾对照「未点击按钮清单」核对走查覆盖度；④ expect 可用 UiClickLog.SetExpect 补齐。");
            WriteLineRaw("==================================================================");
            Flush();
        }

        /// <summary>登记按钮（由 ViewBase.CreateButton 调用），用于收尾时统计"哪些按钮从未被点击"。</summary>
        public static void Register(string viewName, string btnName, string label)
        {
            Init();
            var key = Key(viewName, btnName);
            if (!_registered.ContainsKey(key)) _registered[key] = label ?? string.Empty;
        }

        /// <summary>为按钮补充"设计期望"文案（可选，供事后逐条核对反应是否符合预期）。</summary>
        public static void SetExpect(string viewName, string btnName, string expect)
        {
            if (string.IsNullOrEmpty(expect)) return;
            _expects[Key(viewName, btnName)] = expect;
        }

        /// <summary>记录一次点击。应在 onClick 业务逻辑**之前**调用（先留证再执行）。</summary>
        public static void Log(string viewName, string btnName, string label, string expect = null)
        {
            if (!Enabled) return;
            Init();

            var key = Key(viewName, btnName);
            TotalClicks++;
            _seq++;
            _counts.TryGetValue(key, out int n);
            _counts[key] = n + 1;

            if (!string.IsNullOrEmpty(expect)) _expects[key] = expect;
            if (!_expects.TryGetValue(key, out string exp)) exp = "-";
            if (!_registered.ContainsKey(key)) _registered[key] = label ?? string.Empty;

            string ctx;
            try { ctx = ContextProvider != null ? ContextProvider() : "ctx=(未注册上下文提供者)"; }
            catch (Exception e) { ctx = $"ctx=(上下文读取异常: {e.Message})"; }

            WriteLineRaw($"[seq={_seq} {Stamp()}] {viewName}.{btnName}「{label}」 expect={exp} | {ctx}");
            // 镜像主日志：与 Input/Move/Fire 链路按帧号对齐
            if (EchoToMainLog)
                GameDebugger.Event("UICLICK", $"{viewName}.{btnName}「{label}」 | {ctx}");
        }

        /// <summary>给回调包一层埋点（用于不走 CreateButton 的按钮：色板、下拉遮罩等）。</summary>
        public static Action Wrap(string viewName, string btnName, string label, Action inner)
        {
            Register(viewName, btnName, label);
            return () =>
            {
                Log(viewName, btnName, label);
                inner?.Invoke();
            };
        }

        /// <summary>收尾：输出走查覆盖度汇总。</summary>
        public static void Shutdown()
        {
            if (!_initialized) return;
            try
            {
                WriteLineRaw(string.Empty);
                WriteLineRaw("==================== 点击日志结束 · 走查覆盖度汇总 ====================");
                WriteLineRaw($"总点击={TotalClicks} 登记按钮={_registered.Count} 被点过={_counts.Count}");

                var missing = new List<string>();
                foreach (var kv in _registered)
                    if (!_counts.ContainsKey(kv.Key)) missing.Add($"{kv.Key}「{kv.Value}」");
                WriteLineRaw($"未点击按钮={missing.Count} 个" + (missing.Count > 0 ? "：" : string.Empty));
                for (int i = 0; i < missing.Count && i < 60; i++)
                    WriteLineRaw("  未点击 " + missing[i]);
                if (missing.Count > 60) WriteLineRaw($"  …（其余 {missing.Count - 60} 个略）");

                var top = new List<KeyValuePair<string, int>>(_counts);
                top.Sort((a, b) => b.Value.CompareTo(a.Value));
                WriteLineRaw("点击次数 Top15：");
                for (int i = 0; i < top.Count && i < 15; i++)
                    WriteLineRaw($"  {top[i].Value,4} 次  {top[i].Key}");

                WriteLineRaw("判读: ① 期望点了却搜不到该行 → 点击没到按钮（遮挡/射线/焦点）；"
                             + "② 有该行但界面没反应 → 业务回调逻辑问题，看主日志同帧 EVENT；"
                             + "③ 未点击清单里的按钮 = 本次走查没覆盖到。");
                WriteLineRaw($"日志: {_logPath ?? "(不可用)"}");
                Flush();
                _writer?.Dispose();
            }
            catch { /* 退出阶段不因日志失败影响退出 */ }
            _writer = null;
            _initialized = false;
        }

        /// <summary>供 Boot 在关键流程点调用：把当前已登记/未点击统计写进主日志（可选，便于拆分区间）。</summary>
        public static void Snapshot()
        {
            if (!Enabled) return;
            GameDebugger.Event("UICLICK",
                $"快照: 已点击 {TotalClicks} 次 / 登记 {_registered.Count} 个按钮 / 已覆盖 {_counts.Count} 个");
        }

        public static void Flush()
        {
            try { _writer?.Flush(); } catch { /* 忽略 */ }
        }

        // ===== 内部 =====
        private static string Stamp() => $"t={Time.time,8:F3}s f={Time.frameCount,5}";

        private static void WriteLineRaw(string line)
        {
            if (_writer == null) return;
            try
            {
                _writer.WriteLine(line);
                _bytesWritten += (long)line.Length + 2;
                if (++_sinceFlush >= FlushEvery) { Flush(); _sinceFlush = 0; }
                if (_bytesWritten >= MaxLogBytes) Rotate();
            }
            catch { /* 单行失败不影响游戏 */ }
        }

        private static void Rotate()
        {
            try { _writer.Flush(); _writer.Dispose(); }
            catch { /* 忽略 */ }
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
                Debug.LogWarning($"[FPS_Training][UICLICK] 点击日志轮转失败，后续不再记录: {e.Message}");
                return;
            }
            WriteLineRaw($"单文件超过 {MaxLogBytes / (1024 * 1024)}MB，已轮转到 {next}");
        }
    }
}
