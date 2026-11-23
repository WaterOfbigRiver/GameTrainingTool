using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace FPS_Training.Editor
{
    /// <summary>
    /// 命令行构建入口（2026-10-16 新增）。
    ///
    /// 用途：本项目使用的 Unity（2022.3.x）CLI 只提供 -buildLinux64Player / -buildWindows64Player
    /// 两个平台专属参数，**没有 WebGL 的等价参数**（也没有 -buildPath），因此 Web 包必须走 BuildPipeline。
    /// 为让各平台行为一致（同一套场景收集 + 同一套失败判定），这里提供统一入口供脚本调用。
    ///
    /// 用法（可选 -outPath 覆盖默认输出路径）：
    ///   "$UNITY" -batchmode -quit -projectPath &lt;proj&gt; \
    ///     -executeMethod FPS_Training.Editor.CommandLineBuild.BuildWebGL -outPath Build/WebGL -logFile &lt;log&gt;
    ///
    /// 失败时以 Exit(1) 结束（-batchmode 自身即便构建失败也 exit 0，CI 必须靠这个退出码判定）。
    /// </summary>
    public static class CommandLineBuild
    {
        public static void BuildLinux()
            => Build(BuildTarget.StandaloneLinux64, BuildTargetGroup.Standalone, "Build/Linux/FPS_Training Tool");

        public static void BuildWindows()
            => Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, "Build/Windows/FPS_Training.exe");

        public static void BuildWebGL()
            => Build(BuildTarget.WebGL, BuildTargetGroup.WebGL, "Build/WebGL");

        /// <summary>macOS 通用包（Intel + Apple Silicon，StandaloneOSX）。Linux 主机直出，产物未签名。</summary>
        public static void BuildMacOS()
            => Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, "Build/macOS/FPS_Training.app");

        private static void Build(BuildTarget target, BuildTargetGroup group, string defaultOut)
        {
            var outPath = GetArg("-outPath");
            if (string.IsNullOrEmpty(outPath)) outPath = defaultOut;

            var scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled)
                .Select(s => s.path)
                .ToArray();
            if (scenes.Length == 0)
            {
                UnityEngine.Debug.LogError("[CommandLineBuild] EditorBuildSettings 里没有启用任何场景，终止构建。");
                EditorApplication.Exit(1);
                return;
            }

            UnityEngine.Debug.Log($"[CommandLineBuild] target={target} out={outPath} scenes={string.Join(", ", scenes)}");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outPath,
                target = target,
                targetGroup = group,
                options = BuildOptions.None,
            });

            var result = report != null ? report.summary.result : BuildResult.Failed;
            if (result != BuildResult.Succeeded)
            {
                UnityEngine.Debug.LogError($"[CommandLineBuild] 构建失败：{result}（target={target}）");
                if (report != null)
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages)
                            if (msg.type == UnityEngine.LogType.Error || msg.type == UnityEngine.LogType.Exception)
                                UnityEngine.Debug.LogError($"[CommandLineBuild] {msg.content}");
                EditorApplication.Exit(1);
                return;
            }

            UnityEngine.Debug.Log($"[CommandLineBuild] 构建成功：{outPath}（{report.summary.totalSize / 1048576.0:F1} MB，耗时 {report.summary.totalTime.TotalSeconds:F1}s）");
        }

        /// <summary>取命令行参数值（-key value）；缺失返回 null。</summary>
        private static string GetArg(string key)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }
    }
}
