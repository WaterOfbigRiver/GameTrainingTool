using System;
using System.Collections;
using UnityEngine;

namespace FPS_Training.Data.Persistence
{
    /// <summary>
    /// StreamingAssets 统一读取器（2026-10-20 四端编译适配，见待修复清单 P2）。
    ///
    /// 背景：StreamingAssets 在 WebGL 是 HTTP URL、在 Android 是 APK 内 jar: 路径，均无法用
    /// System.IO.File 同步读取；本类按平台分流——
    ///   · 编辑器 / Standalone / iOS → File.ReadAllText（同步，桌面行为完全不变）
    ///   · WebGL / Android         → UnityWebRequest（必须异步）
    /// 所有外置配置（maps / scenarios / plans / gameprofiles）统一经本类读取，
    /// 从而四端都能真正加载外置配置，不再静默回落内置表。
    /// </summary>
    public static class StreamingAssetsReader
    {
        /// <summary>需异步读取的平台（WebGL / Android）。其余平台走同步 File。</summary>
        public static bool IsAsyncPlatform =>
            Application.platform == RuntimePlatform.WebGLPlayer ||
            Application.platform == RuntimePlatform.Android;

        /// <summary>
        /// 异步读取实现（WebGL/Android 必需）。由 Assembly-CSharp 层的平台适配器在运行时注册，
        /// 原因：UnityWebRequest 所在模块对自定义 asmdef 不可见（非自动引用、references 名被忽略），
        /// 而默认 Assembly-CSharp 会自动引用该模块，故把实现放在默认程序集并通过本委托注入，
        /// 既避免 Data→默认程序集的循环依赖，也绕开模块引用限制。
        /// 签名：(path, callback) => 协程；callback(isOk, text, error)。异步平台必须有注册实现，否则回落错误。
        /// </summary>
        public static Func<string, Action<bool, string, string>, IEnumerator> AsyncReader;

        /// <summary>
        /// 同步读取（仅非异步平台可用）。异步平台返回 false + error（提示改用 <see cref="TryReadAsync"/>）。
        /// 与旧 <c>File.Exists + File.ReadAllText</c> 口径一致：文件不存在折算为 false（不抛异常）。
        /// </summary>
        public static bool TryReadSync(string fullPath, out string text, out string error)
        {
            text = null;
            error = null;
            if (IsAsyncPlatform)
            {
                error = "当前平台（WebGL/Android）无法同步读取 StreamingAssets，请改用 TryReadAsync";
                return false;
            }
            try
            {
                if (!System.IO.File.Exists(fullPath)) { error = "文件不存在: " + fullPath; return false; }
                text = System.IO.File.ReadAllText(fullPath);
                return true;
            }
            catch (Exception ex)
            {
                error = "读取失败: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 异步读取（全平台通用）。完成时回调 <c>cb(isOk, text, error)</c>。
        /// 文件不存在（404 / 找不到）→ isOk=false 且 error 含"文件不存在"字样，与同步口径一致，
        /// 调用方据此回落内置表（绝不黑屏）。
        /// </summary>
        /// <summary>
        /// 异步读取（全平台通用）。完成时回调 <c>cb(isOk, text, error)</c>。
        /// 非异步平台走同步 File；异步平台（WebGL/Android）交给运行时注册的 <see cref="AsyncReader"/>。
        /// 文件不存在（404 / 找不到）→ isOk=false 且 error 含"文件不存在"字样，与同步口径一致，
        /// 调用方据此回落内置表（绝不黑屏）。
        /// </summary>
        public static IEnumerator TryReadAsync(string fullPath, Action<bool, string, string> cb)
        {
            if (!IsAsyncPlatform)
            {
                string text = null;
                string error = null;
                bool ok = false;
                try
                {
                    if (!System.IO.File.Exists(fullPath)) { error = "文件不存在: " + fullPath; }
                    else { text = System.IO.File.ReadAllText(fullPath); ok = true; }
                }
                catch (Exception ex) { error = "读取失败: " + ex.Message; }
                yield return null;
                cb(ok, text, error);
                yield break;
            }

            if (AsyncReader != null)
            {
                yield return AsyncReader(fullPath, cb);
            }
            else
            {
                cb(false, null, "当前平台（WebGL/Android）未注册异步读取器，无法读取 StreamingAssets");
            }
        }
    }
}
