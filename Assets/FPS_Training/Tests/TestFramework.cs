using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using FPS_Training.Debugging;
using UnityEngine;
// Stopwatch 需要 System.Diagnostics，而 Debug 要用 UnityEngine 的（避免 CS0104 歧义）
using Debug = UnityEngine.Debug;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 轻量单元测试框架（零外部依赖，离线可用）。
    /// 仅覆盖本项目所需的断言/特性，后续可无缝替换为 NUnit（安装 com.unity.test-framework 后，
    /// 将 using FPS_Training.Tests 改为 using NUnit.Framework 即可）。
    /// </summary>

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class TestFixtureAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class SetUpAttribute : Attribute { }

    public sealed class AssertFailedException : Exception
    {
        public AssertFailedException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void AreEqual<T>(T expected, T actual, string message = null)
        {
            if (!Equals(expected, actual))
                Fail($"期望 {expected} 但实际为 {actual}。{message ?? ""}");
        }

        public static void AreEqual(float expected, float actual, float tolerance, string message = null)
        {
            if (Mathf.Abs(expected - actual) > tolerance)
                Fail($"期望 {expected}±{tolerance} 但实际为 {actual}。{message ?? ""}");
        }

        /// <summary>反向断言（与 NUnit 同签名）。用于"不该选这个行为 / 不该等于这个值"这类负向门禁。</summary>
        public static void AreNotEqual<T>(T notExpected, T actual, string message = null)
        {
            if (Equals(notExpected, actual))
                Fail($"期望不等于 {notExpected}，但实际相等。{message ?? ""}");
        }

        public static void AreNotEqual(float notExpected, float actual, float tolerance, string message = null)
        {
            if (Mathf.Abs(notExpected - actual) <= tolerance)
                Fail($"期望不等于 {notExpected}±{tolerance}，但实际为 {actual}。{message ?? ""}");
        }

        public static void Greater(float a, float b, string message = null)
        {
            if (!(a > b)) Fail($"期望 {a} > {b}。{message ?? ""}");
        }

        public static void GreaterOrEqual(float a, float b, string message = null)
        {
            if (!(a >= b)) Fail($"期望 {a} >= {b}。{message ?? ""}");
        }

        /// <summary>与 NUnit 同签名的 Less/LessOrEqual。</summary>
        public static void Less(float a, float b, string message = null)
        {
            if (!(a < b)) Fail($"期望 {a} < {b}。{message ?? ""}");
        }

        public static void LessOrEqual(float a, float b, string message = null)
        {
            if (!(a <= b)) Fail($"期望 {a} <= {b}。{message ?? ""}");
        }

        public static void IsTrue(bool condition, string message = null)
        {
            if (!condition) Fail($"期望为 true。{message ?? ""}");
        }

        public static void IsFalse(bool condition, string message = null)
        {
            if (condition) Fail($"期望为 false。{message ?? ""}");
        }

        public static void Contains<T>(IEnumerable<T> collection, T item, string message = null)
        {
            if (!collection.Contains(item))
                Fail($"集合不包含 {item}。{message ?? ""}");
        }

        public static void DoesNotThrow(Action action)
        {
            try { action(); }
            catch (Exception e) { Fail($"不应抛异常，但抛了：{e}"); }
        }

        /// <summary>带说明的"不应抛异常"断言（与 NUnit 同签名，便于迁移）。</summary>
        public static void DoesNotThrow(Action action, string message)
        {
            try { action(); }
            catch (Exception e) { Fail($"{message} 不应抛异常，但抛了：{e}"); }
        }

        public static void Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
                Fail($"期望抛出 {typeof(T).Name}，但未抛出任何异常。");
            }
            catch (T) { /* 期望类型，通过 */ }
            catch (Exception e) { Fail($"期望抛出 {typeof(T).Name}，但抛出了 {e.GetType().Name}。"); }
        }

        /// <summary>显式判定失败（与 NUnit 的 Assert.Fail 同签名，便于后续迁移）。</summary>
        public static void Fail(string message) => throw new AssertFailedException(message);
    }

    /// <summary>
    /// 通过反射发现并执行当前程序集内的 [TestFixture]/[Test]。供 Unity -executeMethod 调用。
    ///
    /// 日志口径（2026-10-17 细化）：除 Console 外另落盘一份按用例读的测试日志
    /// （<c>persistentDataPath/FPS_Training_unittest_时间戳.log</c>），
    /// 每条带【序号 #k/N】与耗时，结尾给出失败清单 + 最慢 Top5。
    /// 目的：命令行批跑（无 Console 可回看）结束后仍能拿回完整现场，
    /// 且"哪条红了 / 哪条拖慢了门禁"不必在几百行日志里翻找。
    /// </summary>
    public static class TestHarness
    {
        public static void Run()
        {
            int passed = 0, failed = 0;
            var sw = new Stopwatch();
            var slow = new List<KeyValuePair<string, double>>();

            TestRunLog.Init("unittest");
            TestRunLog.Info($"运行环境 unity={Application.unityVersion} platform={Application.platform} "
                            + $"version={FPS_Training.Data.AppVersion.Display} 程序集={typeof(TestHarness).Assembly.GetName().Name}");
            Debug.Log("========== 单元测试开始 ==========");

            var asm = typeof(TestHarness).Assembly;
            // 排序：反射返回顺序不保证稳定，按类名/方法名排序后日志可逐轮 diff 对比
            // （此前顺序随运行时抖动，两次运行的失败条目难以一一对应）。
            var fixtures = asm.GetTypes()
                .Where(t => t.IsDefined(typeof(TestFixtureAttribute), false))
                .Where(t => t.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(t => t.Name, StringComparer.Ordinal)
                .ToArray();

            int seq = 0;
            int total = fixtures.Sum(t => CollectMethods(t, typeof(TestAttribute)).Length);
            TestRunLog.Info($"共发现 {fixtures.Length} 个 Fixture / {total} 条用例");

            foreach (var type in fixtures)
            {
                object instance = Activator.CreateInstance(type);
                var setUp = FindMethod(type, typeof(SetUpAttribute));
                var tests = CollectMethods(type, typeof(TestAttribute));
                int fxPassed = 0, fxFailed = 0;
                Debug.Log($"---------- Fixture {type.Name}（{tests.Length} 条）----------");
                TestRunLog.Step($"Fixture {type.Name}（{tests.Length} 条）");

                foreach (var test in tests)
                {
                    seq++;
                    string label = $"{type.Name}.{test.Name}";
                    sw.Restart();
                    try
                    {
                        setUp?.Invoke(instance, null);
                        test.Invoke(instance, null);
                        passed++; fxPassed++;
                        sw.Stop();
                        var ms = sw.Elapsed.TotalMilliseconds;
                        Debug.Log($"  [PASS] #{seq}/{total} {label}（{ms.ToString("F1", CultureInfo.InvariantCulture)} ms）");
                        TestRunLog.Case($"#{seq}/{total}", label, true, ms);
                        if (ms >= 1d) slow.Add(new KeyValuePair<string, double>(label, ms));
                    }
                    catch (AssertFailedException afe)
                    {
                        failed++; fxFailed++;
                        sw.Stop();
                        var ms = sw.Elapsed.TotalMilliseconds;
                        Debug.LogError($"[FAIL] #{seq}/{total} {label}: {afe.Message}");
                        TestRunLog.Case($"#{seq}/{total}", label, false, ms, afe.Message);
                        slow.Add(new KeyValuePair<string, double>(label, ms));
                    }
                    catch (TargetInvocationException tie)
                    {
                        failed++; fxFailed++;
                        sw.Stop();
                        var ms = sw.Elapsed.TotalMilliseconds;
                        // 完整异常（含堆栈）：命令行下只有这一处能定位来源
                        Debug.LogError($"[FAIL] #{seq}/{total} {label}: 异常 {tie.InnerException}");
                        TestRunLog.Error($"#{seq}/{total}", label, tie.InnerException, ms);
                        slow.Add(new KeyValuePair<string, double>(label, ms));
                    }
                }

                Debug.Log($"---------- Fixture {type.Name} 小计：通过 {fxPassed} / 失败 {fxFailed} ----------");
                TestRunLog.Info($"Fixture {type.Name} 小计：通过 {fxPassed} / 失败 {fxFailed}");
            }

            var summary = $"单元测试结果：通过 {passed} / 失败 {failed}（共 {total} 条）";
            Debug.Log($"==== {summary} ====");
            // 慢用例只在 Console 打：它们不是失败，但会拖慢门禁，值得单独暴露
            if (slow.Count > 0)
            {
                slow.Sort((a, b) => b.Value.CompareTo(a.Value));
                Debug.Log("[SLOW] 最慢用例 Top5: "
                          + string.Join(" | ", slow.Take(5).Select(kv =>
                              $"{kv.Key} {kv.Value.ToString("F1", CultureInfo.InvariantCulture)}ms")));
            }
            TestRunLog.Shutdown(summary);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failed == 0 ? 0 : 1);
#endif
        }

        private static MethodInfo FindMethod(Type type, Type attr)
        {
            // 2026-10-20 修复（T1）：旧实现按方法名 "SetUp" 硬找且忽略 attr，凡不是恰好叫 SetUp 的初始化方法
            // （如 Setup / Init）一律漏掉，导致用例在「未初始化」状态下跑（NRE / 状态错乱）。
            // 改为按 [SetUp] 特性查找，方法名随意、不向上爬基类（false）。
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (m.IsDefined(attr, false) && m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
                    return m;
            return null;
        }

        private static MethodInfo[] CollectMethods(Type type, Type attr)
        {
            var list = new List<MethodInfo>();
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                if (m.IsDefined(attr, false) && m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
                    list.Add(m);
            return list.ToArray();
        }
    }
}
