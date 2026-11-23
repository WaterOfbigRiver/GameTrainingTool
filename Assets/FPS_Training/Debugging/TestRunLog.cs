using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;
// 本文件同时用 System.Diagnostics.Stopwatch 与 UnityEngine.Debug，两者都有 Debug，
// 不别名会报 CS0104（"Debug" 在 UnityEngine.Debug 与 System.Diagnostics.Debug 之间不明确）。
using Debug = UnityEngine.Debug;

namespace FPS_Training.Debugging
{
    /// <summary>
    /// 测试运行日志（独立落盘）——**门禁/冒烟/实机跑测的"事后取证"设施**。
    ///
    /// 为什么需要它：<c>GameDebugger</c> 记的是"每帧运行时链路"（几十 MB、按帧读），
    /// 而排查"哪条用例红了 / 红在哪一步 / 谁拖慢了门禁"要的是**按用例读**的一条条结果。
    /// 此前 UnitTest / BatchTest / FrameworkSmokeTest 只往 Console（Editor.log / Player.log）打，
    /// 命令行批跑结束后现场只剩一份被后续运行覆盖的 Editor.log，失败细节常常拿不回来。
    ///
    /// 输出：<c>Application.persistentDataPath/FPS_Training_&lt;tag&gt;_时间戳.log</c>，
    /// 每次运行一个新文件（不覆盖历史现场），超 8MB 轮转到 _partN.log。
    ///
    /// 行格式：<c>[#序号 t=秒] [级别] 名称（xx.x ms）详情</c>
    /// 级别：PASS / FAIL / ERROR / WARN / INFO / STEP。
    /// 收尾固定输出「失败清单 + 最慢 Top5 + 判读提示」，拿到日志即可定位，无需回放全程。
    ///
    /// 用法（调用方只需三步）：
    ///   TestRunLog.Init("unittest");            // 1) 起名建档
    ///   TestRunLog.Case("#12", "用例名", ok, ms, detail);   // 2) 逐条记录
    ///   TestRunLog.Shutdown($"通过 {p} / 失败 {f}");        // 3) 收尾汇总（并打印文件路径）
    /// </summary>
    public static class TestRunLog
    {
        /// <summary>总开关：false 时只走 Console，不落盘（调用点保留，几乎零开销）。</summary>
        public static bool Enabled = true;

        /// <summary>当前日志文件绝对路径（收尾会打印，方便人工取文件）。</summary>
        public static string LogPath => _logPath;

        /// <summary>本次运行累计的 FAIL/ERROR 条数（= 收尾"红了几条"）。</summary>
        public static int FailCount { get; private set; }

        /// <summary>本次运行累计的 PASS 条数。</summary>
        public static int PassCount { get; private set; }

        private const long MaxLogBytes = 8L * 1024 * 1024;
        private const int FlushEvery = 20;

        private static StreamWriter _writer;
        private static string _logPath;
        private static string _logPathBase;
        private static long _bytesWritten;
        private static int _partIndex;
        private static int _sinceFlush;
        private static bool _initialized;
        private static bool _closed;
        private static bool _quitHooked;
        private static string _tag = "test";
        private static readonly Stopwatch _sw = new Stopwatch();
        private static readonly List<string> _failures = new List<string>();
        private static readonly List<KeyValuePair<string, double>> _timings = new List<KeyValuePair<string, double>>();

        /// <summary>建档（幂等）。tag 决定文件名：unittest / batchtest / smoke。</summary>
        public static void Init(string tag)
        {
            if (_initialized || _closed) return;
            _initialized = true;
            _tag = string.IsNullOrEmpty(tag) ? "test" : tag;
            _sw.Restart();
            _failures.Clear();
            _timings.Clear();
            FailCount = 0;
            PassCount = 0;

            try
            {
                var dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                _logPath = Path.Combine(dir, $"FPS_Training_{_tag}_{stamp}.log");
                _logPathBase = _logPath;
                _writer = new StreamWriter(
                    new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                { AutoFlush = false };
            }
            catch (Exception e)
            {
                _writer = null;
                Debug.LogWarning($"[FPS_Training][TESTRUN] 测试日志文件创建失败，本次仅输出 Console: {e.Message}");
            }

            WriteLineRaw("==================================================================");
            WriteLineRaw($"FPS_Training 测试运行日志 [{_tag}]");
            WriteLineRaw($"dateTime={DateTime.Now:yyyy-MM-dd HH:mm:ss} platform={Application.platform} "
                         + $"unity={Application.unityVersion} version={Data.AppVersion.Display}");
            WriteLineRaw($"logFile={_logPath ?? "(不可用)"}");
            WriteLineRaw("行格式: [#序号 t=秒] [级别] 名称（耗时 ms）详情");
            WriteLineRaw("级别: PASS=通过 | FAIL=断言失败 | ERROR=抛异常 | WARN=非预期但可继续 | INFO=说明 | STEP=阶段");
            WriteLineRaw("读法: ① 直接翻到结尾「失败清单」；② 按 #序号 回到正文看该条详情；"
                         + "③ 「最慢 Top5」用于定位拖慢门禁的用例（>200ms 通常意味着 IO/反射过重）。");
            WriteLineRaw("==================================================================");
            Flush();

            // 进程退出兜底：被调用方忘记 Shutdown（或被上层复用同一个日志文件）时，
            // 仍能拿到收尾汇总与未刷出的缓冲行（FlushEvery=20 已保证最多丢 20 行，这里补最后一道）。
            if (!_quitHooked)
            {
                _quitHooked = true;
                Application.quitting += () => { if (!_closed) Shutdown("(进程退出，自动收尾)"); };
            }
        }

        /// <summary>阶段分隔（把日志切成"装配 / 冒烟 / 开火"等区间）。</summary>
        public static void Step(string title)
        {
            WriteLineRaw(string.Empty);
            WriteLineRaw($"---------- [STEP t={Elapsed:F3}s] {title} ----------");
            Flush();
        }

        /// <summary>自由行（INFO 级）。</summary>
        public static void Info(string msg) => Write("INFO", "-", msg, -1d);

        /// <summary>非预期但可继续（不进失败清单，但收尾会提示条数）。</summary>
        public static void Warn(string name, string detail = null) => Write("WARN ", name, detail ?? string.Empty, -1d);

        /// <summary>
        /// 记录一条用例结果。ok=true 记 PASS，false 记 FAIL 并进入失败清单。
        /// ms&lt;0 表示无耗时（说明性条目）。
        /// </summary>
        public static void Case(string seq, string name, bool ok, double ms = -1d, string detail = null)
        {
            Write(ok ? "PASS " : "FAIL ", $"{seq} {name}", detail ?? string.Empty, ms);
            if (!ok) _failures.Add($"{seq} {name}{(string.IsNullOrEmpty(detail) ? string.Empty : " — " + detail)}");
            if (ms >= 0d) _timings.Add(new KeyValuePair<string, double>($"{seq} {name}", ms));
        }

        /// <summary>记录一条抛异常的用例（ERROR 级，进失败清单）。</summary>
        public static void Error(string seq, string name, Exception e, double ms = -1d)
        {
            var msg = e == null ? "(无异常对象)" : $"{e.GetType().Name}: {e.Message}";
            Write("ERROR", $"{seq} {name}", msg, ms);
            _failures.Add($"{seq} {name} — {msg}");
            if (ms >= 0d) _timings.Add(new KeyValuePair<string, double>($"{seq} {name}", ms));
        }

        /// <summary>
        /// 阶段小结（**不关文件**）：给嵌套调用方用。
        /// 例：BatchTest 先建档 → 内部跑 FrameworkSmokeTest → 烟雾侧只能做阶段小结，
        /// 若它也 Shutdown 就会把上层还在用的日志文件关掉（后续条目全部丢失）。
        /// </summary>
        public static void Phase(string summary)
        {
            if (!_initialized || _closed) return;
            WriteLineRaw($"---- [阶段小结 t={Elapsed:F3}s] {summary} | PASS={PassCount} FAIL/ERROR={FailCount} ----");
            Flush();
            Debug.Log($"[FPS_Training][TESTRUN][{_tag}] 阶段小结: {summary}");
        }

        /// <summary>
        /// 收尾：输出失败清单 + 最慢 Top5 + 判读提示，并关闭文件。
        /// summary 由调用方给出一句话结论（例："通过 106 / 失败 0"）。
        /// </summary>
        public static void Shutdown(string summary)
        {
            if (!_initialized || _closed) return;
            _closed = true;
            _sw.Stop();
            try
            {
                WriteLineRaw(string.Empty);
                WriteLineRaw("==================== 测试日志结束 · 汇总 ====================");
                WriteLineRaw($"结论: {summary} | PASS={PassCount} FAIL/ERROR={FailCount} 用时={Elapsed:F2}s");

                WriteLineRaw($"失败清单（{_failures.Count} 条）：");
                if (_failures.Count == 0) WriteLineRaw("  （无）");
                for (int i = 0; i < _failures.Count; i++)
                    WriteLineRaw($"  [{i + 1}] {_failures[i]}");

                var slow = new List<KeyValuePair<string, double>>(_timings);
                slow.Sort((a, b) => b.Value.CompareTo(a.Value));
                WriteLineRaw("最慢 Top5（ms）：");
                for (int i = 0; i < slow.Count && i < 5; i++)
                    WriteLineRaw($"  {slow[i].Value,8:F1} ms  {slow[i].Key}");
                if (slow.Count == 0) WriteLineRaw("  （未记录耗时）");

                WriteLineRaw("判读: ① 失败清单为空即本轮全绿；② 有 ERROR 看详情里的异常类型与消息（含堆栈在 Console）；"
                             + "③ FAIL 多为断言不满足，回到正文按 #序号 看该条上下文；"
                             + "④ 红线集中在同一服务/视图时，先查该模块的接线而非逐条用例。");
                WriteLineRaw($"日志: {_logPath ?? "(不可用)"}");
                Flush();
                _writer?.Dispose();
            }
            catch { /* 收尾失败不影响退出 */ }
            _writer = null;

            // 路径打印到 Console：命令行批跑时先看这一行，再拿文件。
            Debug.Log($"[FPS_Training][TESTRUN][{_tag}] {summary} | 日志: {_logPath ?? "(不可用)"}");
        }

        /// <summary>本次运行已用时（秒），用于日志内时间轴。</summary>
        private static double Elapsed => _sw.Elapsed.TotalSeconds;

        public static void Flush()
        {
            try { _writer?.Flush(); } catch { /* 忽略 */ }
        }

        private static void Write(string level, string name, string detail, double ms)
        {
            if (level == "PASS ") PassCount++;
            else if (level == "FAIL " || level == "ERROR") FailCount++;
            var t = ms >= 0d ? $"（{ms.ToString("F1", CultureInfo.InvariantCulture)} ms）" : string.Empty;
            var line = $"[t={Elapsed,7:F3}s] [{level}] {name}{t}"
                       + (string.IsNullOrEmpty(detail) ? string.Empty : " | " + detail);
            WriteLineRaw(line);
        }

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
            catch { /* 单行失败不影响测试 */ }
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
                Debug.LogWarning($"[FPS_Training][TESTRUN] 测试日志轮转失败，后续不再落盘: {e.Message}");
                return;
            }
            WriteLineRaw($"单文件超过 {MaxLogBytes / (1024 * 1024)}MB，已轮转到 {next}");
        }
    }
}
