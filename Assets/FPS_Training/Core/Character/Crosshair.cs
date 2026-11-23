using System;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.Core.Character
{
    /// <summary>
    /// 准星实现（UGUI 自绘，多元素：中心点 + 四条内臂 + 可选描边）。
    ///
    /// 由 CrosshairConfig 驱动，对齐主流练枪软件的准星定制维度：
    /// 中心点开关/大小、内臂长/粗/间隙、描边开关/厚度、主色/描边色、开火扩散系数。
    /// 元素层级：描边层先建（渲染在下），主体层后建（渲染在上），全部以准星中心为锚点定位。
    /// 开火扩散表现为"四臂向外张开"（间隙 += spread × SpreadScale），符合 FPS 惯例。
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class Crosshair : MonoBehaviour, ICrosshair
    {
        private RectTransform _rect;
        private CanvasGroup _group;
        private CrosshairConfig _cfg = new CrosshairConfig();
        private float _spread;
        private float _scopeScale = 1f;
        // 调试日志去重缓存：仅当关键值变化时才写 [Crosshair] 日志，避免发射逐帧刷屏
        private float _dbgScopeScale = -1f;
        private float _dbgDotSize = -1f;
        private float _dbgSpread = -1f;

        private Image _dot;
        private Image _dotOutline;
        private readonly Image[] _arms = new Image[4];
        private readonly Image[] _armOutlines = new Image[4];

        private static Sprite _white;

        /// <summary>当前准星实例（屏幕诊断条 / F11 快照直接读取，免逐层传引用）。</summary>
        public static Crosshair Current;

        /// <summary>当前透明度（0=隐藏 1=显示；诊断"准星消失"问题的直接指标）。</summary>
        public float Alpha => _group != null ? _group.alpha : 1f;

        private void Awake()
        {
            Current = this;
            _rect = GetComponent<RectTransform>();
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

            // 容器：锚点居中、不拉伸，子元素按中心锚点定位
            _rect.anchorMin = _rect.anchorMax = new Vector2(0.5f, 0.5f);
            _rect.pivot = new Vector2(0.5f, 0.5f);
            _rect.anchoredPosition = Vector2.zero;

            Build();
            Apply();
        }

        private static Sprite WhiteSprite()
        {
            if (_white == null)
                _white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
            return _white;
        }

        private Image MakeChild(string nm)
        {
            var go = new GameObject(nm);
            go.transform.SetParent(transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.sprite = WhiteSprite();
            img.raycastTarget = false;   // 准星不拦截鼠标点击
            return img;
        }

        /// <summary>构建元素：先描边（下层），后主体（上层）</summary>
        private void Build()
        {
            if (_dot != null) return;
            _dotOutline = MakeChild("DotOutline");
            for (int i = 0; i < 4; i++) _armOutlines[i] = MakeChild("ArmOutline" + i);
            _dot = MakeChild("Dot");
            for (int i = 0; i < 4; i++) _arms[i] = MakeChild("Arm" + i);
        }

        public void Show()
        {
            if (_group != null) _group.alpha = 1f;
            GameDebugger.Event("Crosshair", $"准星 Show (alpha=1) <- {ShortStack()}");
        }

        public void Hide()
        {
            if (_group != null) _group.alpha = 0f;
            GameDebugger.Event("Crosshair", $"准星 Hide (alpha=0) <- {ShortStack()}");
        }

        /// <summary>调用栈前 4 个业务帧（跳过本方法与栈工具帧）：直接点名"谁藏了/谁显示了准星"。</summary>
        private static string ShortStack()
        {
            try
            {
                var frames = Environment.StackTrace.Split('\n');
                var parts = new System.Collections.Generic.List<string>();
                for (int i = 0; i < frames.Length && parts.Count < 4; i++)
                {
                    var f = frames[i].Trim();
                    if (f.Length == 0 || f.Contains("ShortStack") || f.Contains("Environment.StackTrace")) continue;
                    if (f.Contains("FPS_Training.") || f.Contains("UnityEngine.")) parts.Add(f);
                }
                return parts.Count > 0 ? string.Join(" <- ", parts.ToArray()) : "(栈不可用)";
            }
            catch { return "(栈解析失败)"; }
        }

        public void SetSpread(float spread)
        {
            float v = Mathf.Max(0, spread);
            // 2026-10-14 节流：主循环每帧都调 SetSpread，而 Apply() 会重写中心点 / 描边 /
            // 四条内臂共 10 个 Image 的 sizeDelta 与 anchoredPosition，逐帧弄脏 Canvas 布局。
            // 值没变化（停火后扩散稳定、也非开镜切换）时直接跳过；
            // 开火时扩散确实在变，仍会逐帧更新，不影响"准星张开"的反馈。
            if (Mathf.Approximately(_spread, v)) return;
            _spread = v;
            Apply();
        }

        public void SetColor(Color color)
        {
            _cfg.ColorHex = CrosshairConfig.ToHex(color);
            Apply();
        }

        public void SetScopeScale(float scale)
        {
            // 不再整体放大准星：倍镜应让准星（圆+三角）更小以体现精度，仅记录倍率，
            // 由各元素在 Apply 中按 1/_scopeScale 缩小，避免开镜后圆点与十字被成比例放大。
            float s = Mathf.Max(0.1f, scale);
            // 修复：仅当倍率真正变化时才重算准星。原实现只改字段不调 Apply，
            // 导致开镜后"瞄准阶段"准星不缩放、要等开火触发 SetSpread 才更新——表现为"倍镜没生效"。
            if (Mathf.Approximately(_scopeScale, s)) return;
            _scopeScale = s;
            if (_rect != null) _rect.localScale = Vector3.one;
            Apply();
        }

        public void ApplyConfig(CrosshairConfig config)
        {
            _cfg = config != null ? config : new CrosshairConfig();
            Build();
            Apply();
        }

        private void Apply()
        {
            if (_dot == null) Build();

            var main = _cfg.Color;
            var outline = _cfg.OutlineColor;
            var hasOutline = _cfg.ShowOutline && _cfg.OutlineSize > 0f;
            // 倍镜下：十字臂/静态间隙保持腰射原尺寸（不过度缩小，避免"准星太小看不清"），
            // 仅中心黄色圆点随倍率缩小（圆=1/mag）；开火扩散张开也按 1/mag 收窄以体现精度。
            // 黄色圆点：腰射保持原尺寸；开镜后在 1/mag 基础上再额外缩一层(×0.25)，倍率越高越小。
            // 2026-10-14 修复：旧实现在 1/mag 之外又乘 0.25，且下限只有 0.15px ——
            // 6x 时中心黄圈直径仅 0.17px（描边同样被缩掉），开镜后中心点等于消失，
            // 只剩四条保持原尺寸的臂。现按 1/mag 缩放并给出"屏幕上确实看得见"的最小尺寸。
            var dotInv = (_scopeScale > 1.001f) ? (1f / _scopeScale) : 1f;
            const float armInv = 1f;         // 十字臂长/粗/静态间隙：保持原尺寸，不放大
            var gap = _cfg.ArmGap * armInv + (_spread * _cfg.SpreadScale) / _scopeScale;

            // 中心点（黄圈）
            var dotSize = Mathf.Max(1.5f, _cfg.DotSize * dotInv);
            var dotOutline = dotSize + 2f * _cfg.OutlineSize * dotInv;
            Set(_dot, _cfg.ShowDot, main, Vector2.one * dotSize, Vector2.zero);
            Set(_dotOutline, _cfg.ShowDot && hasOutline, outline, Vector2.one * dotOutline, Vector2.zero);

            // 四条内臂（三角）：0上 1下 2左 3右
            var len = Mathf.Max(0f, _cfg.ArmLength * armInv);
            var th = Mathf.Max(0.5f, _cfg.ArmThickness * armInv);
            var outl = 2f * _cfg.OutlineSize * armInv;
            var armOn = _cfg.ShowArms && len > 0f;
            for (int i = 0; i < 4; i++)
            {
                var vertical = i < 2;                       // 上/下为竖直臂
                var sign = (i == 0 || i == 3) ? 1f : -1f;   // 上=+ 下=− 左=− 右=+
                var off = gap + len * 0.5f;
                var pos = vertical ? new Vector2(0f, sign * off) : new Vector2(sign * off, 0f);

                Set(_arms[i], armOn, main,
                    vertical ? new Vector2(th, len) : new Vector2(len, th), pos);
                Set(_armOutlines[i], armOn && hasOutline, outline,
                    vertical
                        ? new Vector2(th + outl, len + outl)
                        : new Vector2(len + outl, th + outl),
                    pos);
            }

            // ===== 调试日志：倍镜/准星实际计算值（仅关键值变化时记，避免刷屏）=====
            // 黄圈(圆点)随倍率缩小、十字保持原尺寸、张开按 1/mag 收窄——验证"倍镜缩小准星"是否真生效。
            if (!Mathf.Approximately(_dbgScopeScale, _scopeScale) ||
                !Mathf.Approximately(_dbgDotSize, dotSize) ||
                !Mathf.Approximately(_dbgSpread, _spread))
            {
                GameDebugger.Event("Crosshair",
                    $"[准星] 倍率={_scopeScale:F2}x 黄圈(圆点)={dotSize:F2}px 十字臂={len:F2}px 张开gap={gap:F2} 扩散={_spread:F2}");
                _dbgScopeScale = _scopeScale;
                _dbgDotSize = dotSize;
                _dbgSpread = _spread;
            }
        }

        private static void Set(Image img, bool on, Color color, Vector2 size, Vector2 pos)
        {
            if (img == null) return;
            if (img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
            if (!on) return;
            img.color = color;
            img.rectTransform.sizeDelta = size;
            img.rectTransform.anchoredPosition = pos;
        }
    }
}
