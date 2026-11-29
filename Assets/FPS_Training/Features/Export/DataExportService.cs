using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FPS_Training.Data.Models;
using UnityEngine;

namespace FPS_Training.Features.Export
{
    /// <summary>
    /// 数据导出服务实现
    /// </summary>
    public class DataExportService : IDataExportService
    {
        private const string ExportDir = "Exports";

        public string ExportToCsv(IReadOnlyList<SessionRecord> records)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Id,ModeId,Score,Accuracy,AvgReactionMs,TotalShots,Hits,DurationSec,Timestamp");
            if (records != null)
            {
                foreach (var r in records)
                {
                    // P3（2026-10-21）：必须显式指定 InvariantCulture。
                    // 德/法/西/葡/意等区域的 NumberFormat 小数分隔符是逗号，插值 {x:F4} 会输出
                    // "0,1234"，与 CSV 的列分隔符撞车 → 整行整列错位、成绩表全乱
                    // （同项目 GameDebugger.cs:587 已按 Invariant 处理，此处此前遗漏）。
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3:F4},{4:F1},{5},{6},{7:F1},{8:O}",
                        r.Id, r.ModeId, r.Score, r.Accuracy, r.AvgReactionMs,
                        r.TotalShots, r.Hits, r.DurationSec, r.Timestamp));
                }
            }
            return sb.ToString();
        }

        public string ExportToJson(IReadOnlyList<SessionRecord> records)
        {
            if (records == null || records.Count == 0) return "[]";
            var wrapper = new SessionRecordListWrapper { records = new List<SessionRecord>(records) };
            return JsonUtility.ToJson(wrapper, true);
        }

        [Serializable]
        private class SessionRecordListWrapper
        {
            public List<SessionRecord> records;
        }

        public string LastSavedPath { get; private set; }
        public bool LastSavedViaBrowser { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int WebDownload_SaveAs(string fileName, string content);
        private static bool WebDownloadAvailable => true;
#else
        // 非 WebGL（含编辑器）：桥不存在，恒失败，调用方自然回落到写文件
        private static int WebDownload_SaveAs(string fileName, string content) => 0;
        private static bool WebDownloadAvailable => false;
#endif

        public bool SaveToFile(string content, string fileName)
        {
            LastSavedPath = null;
            LastSavedViaBrowser = false;

            // W3（2026-10-21）：WebGL 的 persistentDataPath 是 IndexedDB 虚拟文件系统，
            // 写进去玩家在宿主 OS 里取不到文件，而原实现照样返回 true → UI 弹"已导出"的假成功。
            // 这里改由 .jslib 用 Blob + <a download> 触发浏览器原生下载，把文件真正交给玩家。
            if (WebDownloadAvailable)
            {
                try
                {
                    if (WebDownload_SaveAs(fileName, content) != 0)
                    {
                        LastSavedViaBrowser = true;
                        LastSavedPath = fileName;
                        return true;
                    }
                    Debug.LogWarning("[Export] WebGL 浏览器下载未成功；不使用玩家无法取回的虚拟文件系统替代");
                    return false;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Export] WebGL 浏览器下载异常: {ex.Message}");
                    return false;
                }
            }

            try
            {
                var dir = Path.Combine(Application.persistentDataPath, ExportDir);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, fileName);
                File.WriteAllText(path, content);
                LastSavedPath = path;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
