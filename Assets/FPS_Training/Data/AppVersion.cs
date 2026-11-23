namespace FPS_Training.Data
{
    /// <summary>
    /// 版本号体系（T1，2026-10-16）：全项目唯一版本事实源。
    ///
    /// - SemVer：语义化版本，发布时随 CHANGELOG 手动推进；
    /// - BuildDate / GitHash：占位常量，出包脚本（build_linux.sh / build_windows.sh / build_web.sh）
    ///   在调用 Unity 前临时改写为真实构建日期与 git 短哈希，构建结束无论成败都会还原源文件；
    ///   编辑器内运行显示 unknown 属预期。
    /// 判据：日志头部与关于页显示 vX.Y.Z+&lt;hash&gt;，任一玩家日志可反查提交。
    /// </summary>
    public static class AppVersion
    {
        /// <summary>语义化版本（手填，与 CHANGELOG.md 同步更新）。</summary>
        public const string SemVer = "0.4.5";   // 战术道具、场景布局、模型视觉与文档收尾

        /// <summary>构建日期（ISO 格式，出包脚本注入当天日期）。</summary>
        public const string BuildDate = "2026-11-23";

        /// <summary>git 短哈希占位：出包脚本注入真实值；unknown = 编辑器内直接运行（未经出包脚本）。</summary>
        public const string GitHash = "unknown";

        /// <summary>统一显示串：v0.2.0+fa88ec5 或 v0.2.0+unknown。</summary>
        public static string Display => $"v{SemVer}+{GitHash}";
    }
}
