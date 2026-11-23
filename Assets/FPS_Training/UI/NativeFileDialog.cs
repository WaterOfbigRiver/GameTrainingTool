using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace FPS_Training.UI
{
    /// <summary>跨平台原生文件对话框（零第三方依赖，2026-10-15）：
    /// Editor → EditorUtility 面板；Linux → zenity（回退 kdialog）；Windows → PowerShell + WinForms；macOS → osascript。
    /// Open/Save 返回所选绝对路径；用户取消返回 null；当前平台无可用工具时 IsSupported=false（调用方回退固定路径）。
    /// 对话框弹出期间主线程阻塞等待用户操作（模态语义），设置页后景无输入需求，无影响。</summary>
    public static class NativeFileDialog
    {
        private static bool _linuxToolChecked;
        private static string _linuxTool;   // "zenity" | "kdialog" | null（结果缓存，避免每次点击起进程探测）

        /// <summary>当前平台是否有可用的原生对话框工具</summary>
        public static bool IsSupported
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                switch (Application.platform)
                {
                    case RuntimePlatform.LinuxPlayer:
                    case RuntimePlatform.LinuxServer:
                        return ResolveLinuxTool() != null;
                    case RuntimePlatform.WindowsPlayer:
                    case RuntimePlatform.WindowsServer:
                    case RuntimePlatform.OSXPlayer:
                    case RuntimePlatform.OSXServer:
                        return true;
                    default:
                        return false;
                }
#endif
            }
        }

        /// <summary>打开文件对话框。ext 形如 "json"；filterName 为筛选器显示名。取消返回 null。</summary>
        public static string OpenFile(string title, string filterName, string ext)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanel(title, "", ext);
#else
            switch (Application.platform)
            {
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxServer:
                    return LinuxDialog(title, filterName, ext, save: false, defaultPath: null);
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.WindowsServer:
                    return WindowsDialog(title, filterName, ext, save: false, defaultPath: null);
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXServer:
                    return MacDialog(title, filterName, ext, save: false, defaultPath: null);
                default:
                    return null;
            }
#endif
        }

        /// <summary>另存为对话框。defaultPath 为建议的完整路径（含文件名），决定初始目录与文件名。取消返回 null。</summary>
        public static string SaveFile(string title, string defaultPath, string filterName, string ext)
        {
#if UNITY_EDITOR
            var dir = Path.GetDirectoryName(defaultPath);
            var name = Path.GetFileName(defaultPath);
            return UnityEditor.EditorUtility.SaveFilePanel(title, dir ?? "", name, ext);
#else
            switch (Application.platform)
            {
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxServer:
                    return LinuxDialog(title, filterName, ext, save: true, defaultPath: defaultPath);
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.WindowsServer:
                    return WindowsDialog(title, filterName, ext, save: true, defaultPath: defaultPath);
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXServer:
                    return MacDialog(title, filterName, ext, save: true, defaultPath: defaultPath);
                default:
                    return null;
            }
#endif
        }

        // ===== Linux：zenity（GTK，随主流发行版自带）/ kdialog（KDE） =====

        private static string LinuxDialog(string title, string filterName, string ext, bool save, string defaultPath)
        {
            var tool = ResolveLinuxTool();
            if (tool == "zenity")
            {
                var psi = NewPsi("zenity");
                psi.ArgumentList.Add("--file-selection");
                if (save)
                {
                    psi.ArgumentList.Add("--save");
                    psi.ArgumentList.Add("--confirm-overwrite");   // 覆盖已有文件时弹确认
                }
                psi.ArgumentList.Add("--title");
                psi.ArgumentList.Add(title);
                if (!string.IsNullOrEmpty(defaultPath))
                {
                    // --filename 同时决定初始目录与预填文件名
                    psi.ArgumentList.Add("--filename");
                    psi.ArgumentList.Add(Path.GetFullPath(defaultPath));
                }
                if (!save)
                {
                    psi.ArgumentList.Add("--file-filter");
                    psi.ArgumentList.Add(filterName + " | *." + ext);
                    psi.ArgumentList.Add("--file-filter");
                    psi.ArgumentList.Add("All files | *");
                }
                return RunDialog(psi);
            }
            if (tool == "kdialog")
            {
                var psi = NewPsi("kdialog");
                psi.ArgumentList.Add(save ? "--getsavefilename" : "--getopenfilename");
                psi.ArgumentList.Add(!string.IsNullOrEmpty(defaultPath)
                    ? Path.GetFullPath(defaultPath)
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                psi.ArgumentList.Add("*." + ext + "|" + filterName);
                return RunDialog(psi);
            }
            return null;   // 无可用工具 → 调用方回退固定路径
        }

        private static string ResolveLinuxTool()
        {
            if (_linuxToolChecked) return _linuxTool;
            _linuxToolChecked = true;
            _linuxTool = CommandExists("zenity") ? "zenity" : (CommandExists("kdialog") ? "kdialog" : null);
            return _linuxTool;
        }

        private static bool CommandExists(string cmd)
        {
            try
            {
                var psi = NewPsi("which");
                psi.ArgumentList.Add(cmd);
                using (var p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    return p.ExitCode == 0;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ===== Windows：PowerShell + WinForms（-EncodedCommand 规避中文/引号转义问题） =====

        private static string WindowsDialog(string title, string filterName, string ext, bool save, string defaultPath)
        {
            var filter = (filterName + " (*." + ext + ")|*." + ext + "|All files (*.*)|*.*").Replace("'", "''");
            var titleEsc = title.Replace("'", "''");
            string script;
            if (save)
            {
                var name = string.IsNullOrEmpty(defaultPath) ? "" : Path.GetFileName(defaultPath).Replace("'", "''");
                script = "Add-Type -AssemblyName System.Windows.Forms;" +
                         "$d=New-Object System.Windows.Forms.SaveFileDialog;" +
                         "$d.Filter='" + filter + "';" +
                         "$d.FileName='" + name + "';" +
                         "$d.OverwritePrompt=$true;" +
                         "$d.Title='" + titleEsc + "';" +
                         "if($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK){Write-Output $d.FileName}";
            }
            else
            {
                script = "Add-Type -AssemblyName System.Windows.Forms;" +
                         "$d=New-Object System.Windows.Forms.OpenFileDialog;" +
                         "$d.Filter='" + filter + "';" +
                         "$d.Title='" + titleEsc + "';" +
                         "if($d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK){Write-Output $d.FileName}";
            }
            var psi = NewPsi("powershell");
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-STA");
            psi.ArgumentList.Add("-EncodedCommand");
            psi.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
            return RunDialog(psi);
        }

        // ===== macOS：osascript =====

        private static string MacDialog(string title, string filterName, string ext, bool save, string defaultPath)
        {
            // osascript 按扩展名过滤依赖 UTI 映射（不稳定），导入退化为全文件可选，由调用方按内容校验
            var titleEsc = title.Replace("\\", "\\\\").Replace("\"", "\\\"");
            string script;
            if (save)
            {
                var name = string.IsNullOrEmpty(defaultPath)
                    ? "file." + ext
                    : Path.GetFileName(defaultPath).Replace("\\", "\\\\").Replace("\"", "\\\"");
                script = "set f to choose file name with prompt \"" + titleEsc + "\" default name \"" + name + "\"\n" +
                         "return POSIX path of f";
            }
            else
            {
                script = "set f to choose file with prompt \"" + titleEsc + "\"\n" +
                         "return POSIX path of f";
            }
            var psi = NewPsi("osascript");
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add(script);
            return RunDialog(psi);
        }

        // ===== 通用 =====

        private static ProcessStartInfo NewPsi(string fileName) => new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        /// <summary>启动对话框进程并取回选择结果：stdout 非空即路径，空输出（取消）返回 null。
        /// 先 ReadToEnd 再 WaitForExit 避免管道缓冲死锁。</summary>
        private static string RunDialog(ProcessStartInfo psi)
        {
            try
            {
                using (var p = Process.Start(psi))
                {
                    if (p == null) return null;
                    var output = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();   // 读掉 stderr 防管道满阻塞
                    p.WaitForExit();
                    output = (output ?? string.Empty).Trim();
                    return string.IsNullOrEmpty(output) ? null : output;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
