using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using FPS_Training.Data.Persistence;

namespace FPS_Training.Platform
{
    /// <summary>
    /// 平台异步读取适配器：把基于 UnityWebRequest 的实现注册进 <see cref="StreamingAssetsReader"/>。
    ///
    /// 必须放在默认程序集（Assembly-CSharp，即不被任何 .asmdef 覆盖的目录），因为：
    /// UnityWebRequest 所在模块（UnityEngine.UnityWebRequestModule）对自定义 asmdef 不可见
    /// （非自动引用，且 asmdef 的 references 名对内建模块被忽略）；
    /// 而默认程序集会自动引用全部引擎模块，故此处可直接使用 UnityWebRequest。
    /// 通过运行时委托注入，避免 Data 程序集 → 默认程序集的循环依赖。
    ///
    /// StreamingAssets 在 WebGL 是 HTTP URL、在 Android 是 APK 内 jar: 路径，均无法用
    /// System.IO.File 同步读取，必须用 UnityWebRequest 异步读取。
    /// </summary>
    public static class WebStreamingReader
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            StreamingAssetsReader.AsyncReader = ReadAsync;
        }

        private static IEnumerator ReadAsync(string fullPath, System.Action<bool, string, string> cb)
        {
            using (var req = UnityWebRequest.Get(fullPath))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    cb(true, req.downloadHandler.text, null);
                }
                else if (req.responseCode == 404)
                {
                    // 与同步口径一致：文件不存在折算为 error 含"文件不存在"，调用方据此回落内置表
                    cb(false, null, "文件不存在: " + fullPath);
                }
                else
                {
                    cb(false, null, "读取失败: " + req.error);
                }
            }
        }
    }
}
