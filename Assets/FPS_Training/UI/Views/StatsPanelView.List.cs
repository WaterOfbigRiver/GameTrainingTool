using System;
using System.Collections.Generic;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.Assessment;
using FPS_Training.Features.Export;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>StatsPanelView 的「成绩列表 / 模式筛选 / 清空 / 导出」子面板（从单体文件拆出的 partial，行为不变）。</summary>
    public partial class StatsPanelView
    {
        /// <summary>本地切换模式筛选并重渲染列表/趋势；OnModeFilterChanged 仍按契约对外广播（当前无订阅者）。</summary>
        private void SetFilter(string modeId)
        {
            if (_activeFilter == modeId) return;
            _activeFilter = modeId;
            UpdateFilterVisuals();
            RenderRows();
            RenderTrend();
            OnModeFilterChanged?.Invoke(modeId);
        }

        private void UpdateFilterVisuals()
        {
            var sel = new Color(0.20f, 0.45f, 0.70f, 1f);
            for (int i = 0; i < _filterButtons.Count && i < FilterModeIds.Length; i++)
            {
                bool active = string.IsNullOrEmpty(_activeFilter)
                    ? i == 0
                    : FilterModeIds[i] == _activeFilter;
                ApplyToggleVisual(_filterButtons[i], active, sel, UITheme.ButtonBg);
            }
        }

        private void OnClearClicked()
        {
            if (!_clearArmed) { _clearArmed = true; UpdateClearLabel(); return; }
            _clearArmed = false; UpdateClearLabel();
            OnClearRequested?.Invoke();
        }

        private void UpdateClearLabel()
        {
            if (_clearLabel == null) return;
            _clearLabel.text = _clearArmed ? Localization.Tr("确认清空？再点一次") : Localization.Tr("清空历史记录");
            _clearLabel.color = _clearArmed ? UITheme.Danger : UITheme.TextPrimary;
        }

        private void ExportData(string format)
        {
            if (_exporter == null || _allRecords == null || _allRecords.Count == 0)
            {
                ShowToast(Localization.Tr("暂无数据可导出"));
                return;
            }
            string content = format == "csv"
                ? _exporter.ExportToCsv(_allRecords)
                : _exporter.ExportToJson(_allRecords);
            var fileName = $"FPS_Training_export_{DateTime.Now:yyyyMMdd_HHmmss}.{(format == "csv" ? "csv" : "json")}";
            var ok = _exporter.SaveToFile(content, fileName);
            // W3（2026-10-21）：显示真实落点而非光秃秃的文件名——桌面端给完整路径
            // （玩家才知道去哪找），WebGL 经浏览器下载后给文件名（文件进浏览器下载目录）。
            ShowToast(ok ? Localization.Tr("已导出: {0}", _exporter.LastSavedPath ?? fileName)
                         : Localization.Tr("导出失败"));
        }

        private void ShowToast(string msg)
        {
            if (_toastText != null) _toastText.text = msg;
        }

        public void BindExporter(IDataExportService exporter) => _exporter = exporter;

        public void BindRecords(IReadOnlyList<SessionRecord> records)
        {
            _allRecords = records != null ? new List<SessionRecord>(records) : null;
            _clearArmed = false;
            UpdateClearLabel();
            // 性能指纹：局数+最新局时间戳+筛选都没变 → 复用上次渲染（重复进成绩中心秒开，见字段区注释）
            int cnt = _allRecords != null ? _allRecords.Count : 0;
            long stamp = cnt > 0 ? _allRecords[0].Timestamp.Ticks : 0L;   // GetAll 新→旧，[0]=最新
            if (cnt == _rowsFpCount && stamp == _rowsFpStamp && _activeFilter == _rowsFpFilter) return;
            _rowsFpCount = cnt; _rowsFpStamp = stamp; _rowsFpFilter = _activeFilter;
            RenderRows();
        }

        /// <summary>列表渲染上限（2026-10-18 性能）：每行 6 个 GO，几百局即数千 GO 全在点击帧创建。
        /// 只铺最近 150 行 + 末尾提示行，对象数恒定；更早的记录用上方筛选查看。</summary>
        private const int MaxVisibleRows = 150;

        /// <summary>按当前筛选渲染成绩列表（行内单元格横向偏移与表头一致）。</summary>
        private void RenderRows()
        {
            ClearList();
            var rows = FilterRecords(_allRecords);
            if (_allRecords == null || _allRecords.Count == 0)
            {
                if (_emptyText != null) { _emptyText.text = Localization.Tr("暂无训练记录"); _emptyText.gameObject.SetActive(true); }
                if (_listContent != null) _listContent.sizeDelta = new Vector2(0, 100);
                return;
            }
            if (rows.Count == 0)
            {
                if (_emptyText != null) { _emptyText.text = Localization.Tr("该模式下暂无记录"); _emptyText.gameObject.SetActive(true); }
                if (_listContent != null) _listContent.sizeDelta = new Vector2(0, 100);
                return;
            }
            if (_emptyText != null) _emptyText.gameObject.SetActive(false);

            float rowH = 50;
            _listContent.sizeDelta = new Vector2(0, rows.Count * rowH);

            int renderCount = Mathf.Min(rows.Count, MaxVisibleRows);
            for (int i = 0; i < renderCount; i++)
            {
                var r = rows[i];
                var row = new GameObject($"Row_{i}", typeof(RectTransform));
                row.transform.SetParent(_listContent, false);
                var rt = row.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0, 1);
                rt.anchorMax = new Vector2(1, 1);
                rt.pivot = new Vector2(0.5f, 1);
                rt.sizeDelta = new Vector2(0, rowH);
                rt.anchoredPosition = new Vector2(0, -i * rowH);

                var bg = row.AddComponent<Image>();
                bg.color = i % 2 == 0 ? new Color(0.15f, 0.15f, 0.2f, 0.6f) : new Color(0.1f, 0.1f, 0.15f, 0.6f);

                string modeLabel = ModeLabels.TryGetValue(r.ModeId, out var lbl) ? Localization.Tr(lbl) : r.ModeId;
                CreateText("Mode", modeLabel, 18, UITheme.Accent,
                    TextAnchor.MiddleLeft, rt, new Vector2(140, 36), new Vector2(-330, 0));
                CreateText("Score", r.Score.ToString(), 20, UITheme.TextPrimary,
                    TextAnchor.MiddleLeft, rt, new Vector2(100, 36), new Vector2(-160, 0));
                CreateText("Acc", $"{r.Accuracy * 100:F0}%", 18, UITheme.Success,
                    TextAnchor.MiddleLeft, rt, new Vector2(90, 36), new Vector2(-30, 0));
                CreateText("React", $"{r.AvgReactionMs:F0}ms", 16, UITheme.TextSecondary,
                    TextAnchor.MiddleLeft, rt, new Vector2(110, 36), new Vector2(110, 0));
                CreateText("Time", r.Timestamp.ToString("MM-dd HH:mm"), 14, UITheme.TextSecondary,
                    TextAnchor.MiddleRight, rt, new Vector2(160, 30), new Vector2(330, 0));

                _rowObjects.Add(row);
            }

            // 截断提示行：铺在已渲染行的末尾（content 高度仍按全部行算，滚到底可见），说明上限并引导筛选
            if (rows.Count > renderCount)
            {
                var tipRow = new GameObject("MoreTipRow", typeof(RectTransform));
                tipRow.transform.SetParent(_listContent, false);
                var trt = tipRow.GetComponent<RectTransform>();
                trt.anchorMin = new Vector2(0, 1);
                trt.anchorMax = new Vector2(1, 1);
                trt.pivot = new Vector2(0.5f, 1);
                trt.sizeDelta = new Vector2(0, rowH);
                trt.anchoredPosition = new Vector2(0, -renderCount * rowH);
                CreateText("Tip", Localization.Tr("已显示最近 {0} 局（共 {1} 局），可用上方筛选缩小范围", renderCount, rows.Count),
                    16, UITheme.TextSecondary, TextAnchor.MiddleCenter, trt, new Vector2(845, 36), Vector2.zero);
                _rowObjects.Add(tipRow);
            }

            // 诊断：列表空白时从日志直接读出行数/内容高/视口宽高，定位是数据、布局还是裁剪问题
            var vp = _listContent.parent as RectTransform;
            GameDebugger.Event("UI", $"成绩列表渲染: 全量={_allRecords.Count} 筛后={rows.Count} 渲染={renderCount} 行对象={_rowObjects.Count} "
                + $"content高={_listContent.sizeDelta.y:F0} 视口={(vp != null ? $"{vp.rect.width:F0}x{vp.rect.height:F0}" : "?")}");
            // 重新渲染后回到列表顶部：长列表（数百局）滚动位置残留会让视口停在深处
            if (_listScroll != null) _listScroll.verticalNormalizedPosition = 1f;
        }
    }
}
