using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI
{
    /// <summary>
    /// 轻量雷达图（自绘 <see cref="Graphic"/>）：正 N 边形（3~6 维），值域 0~max（默认 100）。
    /// 三层绘制：① 满值底多边形（网格）② 中心→顶点轴线 ③ 数据填充多边形。
    ///
    /// 坐标以 RectTransform 中心为原点（**pivot 必须为 0.5/0.5**），半径 = min(width, height) / 2。
    /// 自绘而非用贴图：不依赖外部资源、不进包体、尺寸随布局自适应。
    /// </summary>
    [AddComponentMenu("UI/RadarChart", 11)]
    // Graphic 派生类必须挂 CanvasRenderer：Unity 内置 Image/Text 都靠这条属性自动带上它。
    // 少了它，GraphicRaycaster 每次射线检测（鼠标划过）都会抛
    // MissingComponentException: There is no 'CanvasRenderer' attached to the "Radar" game object。
    [RequireComponent(typeof(CanvasRenderer))]
    public class RadarChart : Graphic
    {
        [SerializeField] private Color _gridColor = new Color(1f, 1f, 1f, 0.06f);
        [SerializeField] private Color _axisColor = new Color(1f, 1f, 1f, 0.22f);
        [SerializeField] private Color _fillColor = new Color(0.35f, 0.75f, 1f, 0.60f);
        [SerializeField] private Color _outlineColor = new Color(0.55f, 0.90f, 1f, 0.95f);
        [SerializeField] private float _axisWidth = 1.5f;

        private float[] _values = { 0f, 0f, 0f };
        private float _max = 100f;
        private readonly List<GameObject> _labelObjs = new List<GameObject>();

        /// <summary>设置各维度数值（0~max）。维度数 &lt; 3 时按 3 个 0 处理（画不出多边形）。</summary>
        public void SetValues(IList<float> values, float max = 100f)
        {
            _max = Mathf.Max(1f, max);
            if (values == null || values.Count < 3)
            {
                _values = new[] { 0f, 0f, 0f };
            }
            else
            {
                _values = new float[values.Count];
                for (int i = 0; i < values.Count; i++)
                    _values[i] = Mathf.Clamp(values[i], 0f, _max);
            }
            SetVerticesDirty();
        }

        /// <summary>在顶点外侧标注维度名（多角图自解释）。labels 顺序须与 <see cref="SetValues"/> 的维度顺序一致。维度增多时标签自动环绕。</summary>
        public void SetLabels(IList<string> labels)
        {
            foreach (var go in _labelObjs) if (go != null) Destroy(go);
            _labelObjs.Clear();
            if (labels == null || labels.Count < 3) return;
            var r = GetPixelAdjustedRect();
            float radius = Mathf.Min(r.width, r.height) * 0.5f;
            int n = labels.Count;
            for (int i = 0; i < n; i++)
            {
                float ang = Mathf.PI * 0.5f - i * (Mathf.PI * 2f / n);
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var go = new GameObject("RadarLabel_" + i, typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(96, 26);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = dir * (radius * 1.22f);
                var t = go.AddComponent<Text>();
                t.text = labels[i];
                t.fontSize = 14;
                t.alignment = TextAnchor.MiddleCenter;
                t.color = UITheme.TextSecondary;
                t.font = UITheme.Font;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                _labelObjs.Add(go);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float radius = Mathf.Min(r.width, r.height) * 0.5f;
            if (radius <= 1f) return;

            int n = _values.Length;
            if (n < 3) return;

            // 顶点：从正上方起顺时针均分（第一维朝上，符合"雷达图"直觉）
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float ang = Mathf.PI * 0.5f - i * (Mathf.PI * 2f / n);
                pts[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
            }

            // ① 满值底多边形 + 25%/50% 同心刻度环（让比例可读：数据形状到哪一圈就是几分之几）
            var full = new float[n];
            var ringHalf = new float[n];
            var ringQuarter = new float[n];
            for (int i = 0; i < n; i++) { full[i] = 1f; ringHalf[i] = 0.5f; ringQuarter[i] = 0.25f; }
            FillPolygon(vh, pts, full, _gridColor);
            FillPolygon(vh, pts, ringHalf, _gridColor);
            FillPolygon(vh, pts, ringQuarter, _gridColor);

            // ② 轴线
            for (int i = 0; i < n; i++)
                AddLine(vh, Vector2.zero, pts[i], _axisWidth, _axisColor);

            // ③ 数据多边形：填充 + 亮色轮廓 + 顶点标记——低分时形状贴近中心，
            //    没有轮廓/顶点标记会淹没在网格里，看起来"六个维度都一样"（2026-10-14 用户反馈）。
            var ratios = new float[n];
            for (int i = 0; i < n; i++) ratios[i] = Mathf.Clamp01(_values[i] / _max);
            FillPolygon(vh, pts, ratios, _fillColor);
            for (int i = 0; i < n; i++)
            {
                var cur = pts[i] * ratios[i];
                var nxt = pts[(i + 1) % n] * ratios[(i + 1) % n];
                AddLine(vh, cur, nxt, 2f, _outlineColor);
                AddDot(vh, cur, 5f, _outlineColor);
            }
        }

        /// <summary>数据顶点标记（小方块）：值接近 0 时也能看到顶点位置。</summary>
        private static void AddDot(VertexHelper vh, Vector2 p, float size, Color color)
        {
            float h = size * 0.5f;
            int a = AddVert(vh, p + new Vector2(-h, -h), color);
            int b = AddVert(vh, p + new Vector2(h, -h), color);
            int c = AddVert(vh, p + new Vector2(h, h), color);
            int d = AddVert(vh, p + new Vector2(-h, h), color);
            vh.AddTriangle(a, b, c);
            vh.AddTriangle(a, c, d);
        }

        /// <summary>按各轴比例画填充多边形（三角扇：中心 + 相邻两顶点）。</summary>
        private static void FillPolygon(VertexHelper vh, Vector2[] pts, float[] ratios, Color color)
        {
            int n = pts.Length;
            int center = AddVert(vh, Vector2.zero, color);
            int first = vh.currentVertCount;
            for (int i = 0; i < n; i++)
                AddVert(vh, pts[i] * Mathf.Clamp01(ratios[i]), color);
            for (int i = 0; i < n; i++)
                vh.AddTriangle(center, first + i, first + ((i + 1) % n));
        }

        /// <summary>画一条有宽度的线（构造沿法线扩展的四边形，避免依赖 VertexHelper 不存在的直线 API）。</summary>
        private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            var dir = (b - a);
            if (dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            var nrm = new Vector2(-dir.y, dir.x) * (width * 0.5f);
            int i0 = AddVert(vh, a + nrm, color);
            int i1 = AddVert(vh, b + nrm, color);
            int i2 = AddVert(vh, b - nrm, color);
            int i3 = AddVert(vh, a - nrm, color);
            vh.AddTriangle(i0, i1, i2);
            vh.AddTriangle(i0, i2, i3);
        }

        private static int AddVert(VertexHelper vh, Vector2 p, Color color)
        {
            vh.AddVert(new Vector3(p.x, p.y, 0f), (Color32)color, new Vector2(0.5f, 0.5f));
            return vh.currentVertCount - 1;
        }
    }
}
