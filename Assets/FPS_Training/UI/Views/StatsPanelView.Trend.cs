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
    /// <summary>StatsPanelView 的「趋势图绘制 / 悬停吸附 / 指标切换」子面板（从单体文件拆出的 partial，行为不变）。</summary>
    public partial class StatsPanelView
    {
        /// <summary>趋势点数上限（2026-10-18 性能）：每局 1 点 + 1 线均为 GO，封顶后对象数恒定（只画最近 200 局）。</summary>
        private const int MaxTrendPoints = 200;

        public void BindTrend(IReadOnlyList<SessionRecord> trendData)
        {
            _trendSource = trendData != null ? new List<SessionRecord>(trendData) : null;
            // 性能指纹：与 BindRecords 同理——趋势数据与列表同源同批，局数+最新时间戳+筛选
            // 都没变就跳过全量重绘（每点每线都是 GO，几百局=几千 GO，重复进出秒开）
            int cnt = _trendSource != null ? _trendSource.Count : 0;
            long stamp = cnt > 0 ? _trendSource[0].Timestamp.Ticks : 0L;
            if (cnt == _trendFpCount && stamp == _trendFpStamp && _activeFilter == _trendFpFilter) return;
            _trendFpCount = cnt; _trendFpStamp = stamp; _trendFpFilter = _activeFilter;
            RenderTrend();
        }

        /// <summary>按当前筛选渲染趋势图；GetAll 返回新→旧，绘制反转为 旧→新（左→右）符合"趋势"直觉。
        /// M3：按 _trendMetric 取值（得分/平滑度/角速度），平滑度/角速度视图过滤无数据（<0）的旧记录。</summary>
        private void RenderTrend()
        {
            ClearGraph();
            HideDotInfo();
            var trendData = FilterRecords(_trendSource);
            if (_trendMetric != 0) trendData = trendData.FindAll(r => MetricValue(r) >= 0f);   // 旧记录无 M3 指标，剔除
            bool enough = trendData != null && trendData.Count >= 2;
            if (_graphEmpty != null) _graphEmpty.gameObject.SetActive(!enough);
            if (!enough) return;

            // 性能上限（2026-10-18）：只画最近 200 局（GetAll 新→旧，取前 200）——每点每线都是 GO，
            // 几百局时点/线对象数恒定；趋势看的是近期走向，更早的记录看列表/筛选。
            if (trendData.Count > MaxTrendPoints) trendData = trendData.GetRange(0, MaxTrendPoints);

            float maxVal = 1;
            foreach (var r in trendData) { var v = MetricValue(r); if (v > maxVal) maxVal = v; }

            var areaSize = _graphArea != null ? _graphArea.rect.size : new Vector2(864, 700);
            float pad = 48;
            float w = areaSize.x - pad * 2;
            float h = areaSize.y - pad * 2;
            int n = trendData.Count;

            DrawAxes(n, maxVal, pad, w, h, TrendAxisName());

            // 几何缓存：Update 轮询鼠标吸附最近局用（不依赖 UGUI 命中框——点密集时 12px 框几乎悬不中）
            _dotX = new float[n];
            _dotY = new float[n];
            _dotRecs = new SessionRecord[n];

            for (int d = 0; d < n; d++)
            {
                var r = trendData[n - 1 - d];   // 反转：旧记录在左
                float x = pad + (w * d / (n - 1));
                float y = pad + (h * MetricValue(r) / maxVal);
                _dotX[d] = x; _dotY[d] = y; _dotRecs[d] = r;

                var dot = new GameObject($"Dot_{d}", typeof(RectTransform));
                dot.transform.SetParent(_graphArea, false);
                var rt = dot.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(8, 8);
                rt.anchoredPosition = new Vector2(x, y);
                dot.AddComponent<Image>().color = UITheme.Accent;
                _graphObjects.Add(dot);
            }

            for (int d = 0; d < n - 1; d++)
            {
                var r1 = trendData[n - 1 - d];
                var r2 = trendData[n - 2 - d];
                float x1 = pad + (w * d / (n - 1));
                float y1 = pad + (h * MetricValue(r1) / maxVal);
                float x2 = pad + (w * (d + 1) / (n - 1));
                float y2 = pad + (h * MetricValue(r2) / maxVal);
                AddGraphLine($"Line_{d}", x1, y1, x2, y2, new Color(0.3f, 0.8f, 1f, 0.6f), 2f);
            }
        }

        /// <summary>M3：当前指标取值（趋势图纵轴）。-1 = 该记录无此指标（旧记录），调用方过滤。</summary>
        private float MetricValue(SessionRecord r)
        {
            switch (_trendMetric)
            {
                case 1: return r.AimSmoothness01 >= 0f ? r.AimSmoothness01 * 100f : -1f;   // 平滑度百分制 0-100
                case 2: return r.AvgAimSpeedDegPerSec >= 0f ? r.AvgAimSpeedDegPerSec : -1f; // 平均角速度 deg/s
                default: return r.Score;
            }
        }

        private string TrendAxisName()
        {
            switch (_trendMetric)
            {
                case 1: return Localization.Tr("平滑度");
                case 2: return Localization.Tr("角速度");
                default: return Localization.Tr("得分");
            }
        }

        /// <summary>M3：切换趋势指标（按钮回调），重建曲线并更新标题/高亮。</summary>
        private void OnTrendMetricClicked(int metric)
        {
            if (_trendMetric == metric) return;
            _trendMetric = metric;
            UpdateTrendMetricButtons();
            UpdateTrendTitle();
            RenderTrend();
        }

        /// <summary>选中按钮高亮（Accent 底），未选中回默认 ButtonBg。</summary>
        private void UpdateTrendMetricButtons()
        {
            for (int i = 0; i < _metricBtns.Count; i++)
            {
                var img = _metricBtns[i] != null ? _metricBtns[i].image : null;
                if (img != null) img.color = i == _trendMetric ? UITheme.Accent : UITheme.ButtonBg;
            }
        }

        /// <summary>趋势标题随指标切换。</summary>
        private void UpdateTrendTitle()
        {
            if (_graphTitle == null) return;
            _graphTitle.text = _trendMetric == 1 ? Localization.Tr("瞄准平滑度趋势")
                                 : _trendMetric == 2 ? Localization.Tr("平均角速度趋势")
                                 : Localization.Tr("得分趋势（线性分数）");
        }

        /// <summary>
        /// 画趋势图坐标系：X = 局数（旧 → 新），Y = 得分（0 / 中值 / 最大刻度 + 中位网格线）。
        /// 之前只有点线没有轴，玩家无法得知横纵各代表什么（2026-10-15 用户反馈）。
        /// </summary>
        private void DrawAxes(int n, float maxVal, float pad, float w, float h, string axisName)
        {
            var axisCol = new Color(1f, 1f, 1f, 0.35f);
            var tickCol = new Color(1f, 1f, 1f, 0.22f);

            // 轴线：底部横轴 + 左侧纵轴
            AddGraphLine("AxisX", pad, pad, pad + w, pad, axisCol, 1.5f);
            AddGraphLine("AxisY", pad, pad, pad, pad + h, axisCol, 1.5f);

            // Y 轴：0 / 中值 / 最大 刻度 + 中位网格线；轴名"得分"置于纵轴顶上
            float midY = pad + h * 0.5f;
            AddGraphLine("GridMid", pad, midY, pad + w, midY, new Color(1f, 1f, 1f, 0.08f), 1f);
            AddGraphLine("TickYMid", pad - 4, midY, pad + 4, midY, tickCol, 1f);
            AddGraphLine("TickYMax", pad - 4, pad + h, pad + 4, pad + h, tickCol, 1f);
            AddGraphLabel("Y0", "0", pad - 26, pad, 44, 16, 13, TextAnchor.MiddleRight);
            AddGraphLabel("YMid", (maxVal * 0.5f).ToString("F0"), pad - 26, midY, 44, 16, 13, TextAnchor.MiddleRight);
            AddGraphLabel("YMax", maxVal.ToString("F0"), pad - 26, pad + h, 44, 16, 13, TextAnchor.MiddleRight);
            AddGraphLabel("YName", axisName, pad, pad + h + 10, 60, 16, 13, TextAnchor.MiddleCenter);

            // X 轴：首/中/末局号刻度；轴名"局数（旧 → 新）"置于横轴下方居中
            AddGraphLine("TickX1", pad, pad - 4, pad, pad + 4, tickCol, 1f);
            AddGraphLine("TickXN", pad + w, pad - 4, pad + w, pad + 4, tickCol, 1f);
            AddGraphLabel("X1", Localization.Tr("第{0}局", 1), pad, pad - 14, 80, 16, 13, TextAnchor.MiddleCenter);
            AddGraphLabel("XN", Localization.Tr("第{0}局", n), pad + w, pad - 14, 80, 16, 13, TextAnchor.MiddleCenter);
            if (n >= 5)
            {
                AddGraphLine("TickXMid", pad + w * 0.5f, pad - 4, pad + w * 0.5f, pad + 4, tickCol, 1f);
                AddGraphLabel("XMid", Localization.Tr("第{0}局", (n + 1) / 2), pad + w * 0.5f, pad - 14, 80, 16, 13, TextAnchor.MiddleCenter);
            }
            AddGraphLabel("XName", "局数（旧 → 新）", pad + w * 0.5f, pad - 30, 220, 16, 13, TextAnchor.MiddleCenter);
        }

        /// <summary>图内两点间画一条有宽度的线段（轴/网格/数据线共用），坐标以区域左下角为原点。</summary>
        private void AddGraphLine(string name, float x1, float y1, float x2, float y2, Color color, float width)
        {
            float cx = (x1 + x2) / 2, cy = (y1 + y2) / 2;
            float len = Vector2.Distance(new Vector2(x1, y1), new Vector2(x2, y2));
            float angle = Mathf.Atan2(y2 - y1, x2 - x1) * Mathf.Rad2Deg;
            var line = new GameObject(name, typeof(RectTransform));
            line.transform.SetParent(_graphArea, false);
            var rt = line.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(len, width);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.localRotation = Quaternion.Euler(0, 0, angle);
            line.AddComponent<Image>().color = color;
            _graphObjects.Add(line);
        }

        /// <summary>图内小标签（刻度/轴名），锚点统一为区域左下角，与点线坐标一致。</summary>
        private void AddGraphLabel(string name, string content, float x, float y, float w, float h, int fontSize, TextAnchor anchor)
        {
            var t = CreateText(name, content, fontSize, UITheme.TextSecondary, anchor,
                _graphArea, new Vector2(w, h), new Vector2(x, y));
            t.rectTransform.anchorMin = Vector2.zero;
            t.rectTransform.anchorMax = Vector2.zero;
            _graphObjects.Add(t.gameObject);
        }

        /// <summary>
        /// 每帧轮询鼠标：把屏幕坐标换算到趋势图局部坐标（左下原点），按 X 吸附最近一局。
        /// 不走 UGUI 射线/命中框——那需要精确悬在小点上，记录密集时几乎无法触发（2026-10-15 用户实测无效）。
        /// Overlay Canvas 的 ScreenPointToLocalPointInRectangle 相机参数传 null。
        /// </summary>
        private void Update()
        {
            if (_tipPanel == null || _crossV == null || _graphArea == null) return;
            if (!_graphArea.gameObject.activeInHierarchy || _dotRecs == null || _dotRecs.Length < 2)
            {
                HideDotInfo();
                return;
            }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _graphArea, Input.mousePosition, null, out var local))
            {
                HideDotInfo();
                return;
            }
            var areaSize = _graphArea.rect.size;
            local += areaSize * 0.5f;                       // 中心原点 → 左下原点，与 _dotX/_dotY 同坐标系
            bool inside = local.x > 0 && local.x < areaSize.x && local.y > 0 && local.y < areaSize.y;
            if (!inside) { HideDotInfo(); return; }

            int best = -1;
            float bestDx = float.MaxValue;
            for (int i = 0; i < _dotX.Length; i++)
            {
                float dx = Mathf.Abs(local.x - _dotX[i]);
                if (dx < bestDx) { bestDx = dx; best = i; }
            }
            // 吸附阈值：相邻点距的 60%（至少 30px），两局之间也能吸到最近一局
            float spacing = _dotX.Length > 1 ? (_dotX[_dotX.Length - 1] - _dotX[0]) / (_dotX.Length - 1) : areaSize.x;
            float maxHit = Mathf.Max(30f, spacing * 0.6f);
            if (best >= 0 && bestDx <= maxHit) ShowDotInfo(best);
            else HideDotInfo();
        }

        /// <summary>悬停数据点：显示纵/横十字定位线、高亮块与局信息浮层（左侧点浮层朝右弹，右侧点朝左弹）。</summary>
        private void ShowDotInfo(int d)
        {
            if (_tipPanel == null || _crossV == null || _dotRecs == null || d < 0 || d >= _dotRecs.Length) return;
            var rec = _dotRecs[d];
            float x = _dotX[d], y = _dotY[d];
            var areaSize = _graphArea.rect.size;
            float pad = 48, h = areaSize.y - pad * 2;

            _crossV.gameObject.SetActive(true);
            _crossV.sizeDelta = new Vector2(1, h);
            _crossV.anchoredPosition = new Vector2(x, pad + h * 0.5f);
            _crossH.gameObject.SetActive(true);
            _crossH.sizeDelta = new Vector2(areaSize.x - pad * 2, 1);
            _crossH.anchoredPosition = new Vector2(pad + (areaSize.x - pad * 2) * 0.5f, y);
            if (_hoverDot != null)
            {
                _hoverDot.gameObject.SetActive(true);
                _hoverDot.rectTransform.anchoredPosition = new Vector2(x, y);
            }

            string modeLabel = ModeLabels.TryGetValue(rec.ModeId, out var ml) ? Localization.Tr(ml) : rec.ModeId;
            if (_tipText != null)
            {
                _tipText.text = Localization.Tr("第{0}局 · {1} · 得分 {2:F0}\n命中率 {3:F0}% · 反应 {4:F0}ms\n{5}",
                    d + 1, modeLabel, rec.Score, rec.Accuracy * 100, rec.AvgReactionMs,
                    rec.Timestamp.ToString("yyyy-MM-dd HH:mm"));
            }
            if (!_dotShown)
            {
                _tipPanel.gameObject.SetActive(true);
                _tipPanel.SetAsLastSibling();            // 浮层置顶，盖住附近的数据点
                _dotShown = true;
            }
            float cx = x - areaSize.x * 0.5f, cy = y - areaSize.y * 0.5f;   // 浮层锚点为区域中心
            float tx = x < areaSize.x * 0.5f ? cx + 170 : cx - 170;
            float ty = Mathf.Clamp(cy, -areaSize.y * 0.5f + 45, areaSize.y * 0.5f - 45);
            _tipPanel.anchoredPosition = new Vector2(tx, ty);
        }

        /// <summary>离开数据点：隐藏十字线、高亮块与浮层。</summary>
        private void HideDotInfo()
        {
            if (!_dotShown) return;
            _dotShown = false;
            if (_crossV != null) _crossV.gameObject.SetActive(false);
            if (_crossH != null) _crossH.gameObject.SetActive(false);
            if (_hoverDot != null) _hoverDot.gameObject.SetActive(false);
            if (_tipPanel != null) _tipPanel.gameObject.SetActive(false);
        }

        /// <summary>悬停十字线用的细线（不接收射线，默认隐藏，显示时定位）。</summary>
        private RectTransform CreateOverlayLine()
        {
            var go = new GameObject("OverlayLine", typeof(RectTransform));
            go.transform.SetParent(_graphArea, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0.5f, 0.5f);
            var img = go.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.45f);
            img.raycastTarget = false;
            go.SetActive(false);
            return rt;
        }
    }
}
