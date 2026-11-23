using System.Collections.Generic;
using FPS_Training.Data.Models;

namespace FPS_Training.Features.Export
{
    /// <summary>
    /// 数据导出服务接口
    /// </summary>
    public interface IDataExportService
    {
        string ExportToCsv(IReadOnlyList<SessionRecord> records);
        string ExportToJson(IReadOnlyList<SessionRecord> records);
        bool SaveToFile(string content, string fileName);
        /// <summary>
        /// 最近一次导出成功后的落点：桌面端为完整文件路径，WebGL 为已触发浏览器下载的文件名。
        /// （W3：原实现只把文件名回给 UI，玩家不知道文件到底在哪。）
        /// </summary>
        string LastSavedPath { get; }
        /// <summary>最近一次导出是否经由浏览器原生下载（WebGL）：true 时文件不在本地磁盘。</summary>
        bool LastSavedViaBrowser { get; }
    }
}
