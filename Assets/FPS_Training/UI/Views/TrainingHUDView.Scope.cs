using FPS_Training.Data;
using FPS_Training.Debugging;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// TrainingHUDView 的「倍镜」部分（T7 第二刀拆出的 partial，行为不变）：
    /// 镜内画面（全屏遮罩 RawImage + 四条镜柱 + 十字分划 + 刻度）、开镜时按画布宽高比
    /// 重建遮罩纹理并重排分划、底部倍率指示文本。
    ///
    /// 遮罩纹理的椭圆烘焙（横向距离 × 宽高比）是全屏拉伸后恰为正圆的关键
    /// （旧写法还误用了 Mathf.SmoothStep 的第三参语义，导致透明圆窗口从未生效）。
    /// 光圈固定为屏高的 85%、倍率只由 FOV 表达——与 Boot/ScopeController 同口径。
    /// 构建入口 BuildScopeOverlay() 仍由 BuildUI 最先调用（见主文件），顺序未变。
    /// </summary>
    public partial class TrainingHUDView
    {
        // ===== 倍镜（2026-10-10 新增；2026-10-15 B 方案：全屏 RawImage + 纹理烘焙椭圆抵消屏幕拉伸 → 屏幕正圆）=====
        private Text _scopeText;
        private RectTransform _scopeRoot;          // 全屏容器（遮罩 RawImage + 镜柱/分划）
        private RawImage _scopeVignette;           // 全屏镜筒遮罩：纹理内把圆画成椭圆（横向按宽高比放大），全屏拉伸后恰为正圆
        private Texture2D _scopeVignetteTex;
        private RectTransform[] _scopePosts;       // 四条镜柱：上/下/左/右
        private RectTransform[] _scopeLines;       // 细十字分划线：竖/横
        private RectTransform[] _scopeTicks;       // 刻度短线：横轴6 + 竖轴6
        private float _lastScopeMag;   // 上次开镜倍率（仅用于跳过无变化的重建）
        private float _lastAspect = -1f;   // 上次遮罩纹理烘焙用的画布宽高比（窗口比例变化需重建纹理）
        private float _lastViewH = -1f;    // 上次开镜时画布高（屏高变化需重新布局分划，否则分划与遮罩圆错位）

        public void SetScope(float magnification, bool aiming, bool vignette)
        {
            if (_scopeText == null) return;
            if (aiming && magnification > 0f)
            {
                _scopeText.gameObject.SetActive(true);
                _scopeText.text = magnification <= 1.0001f ? Localization.Tr("红点 1x") : Localization.Tr("倍镜 {0:F0}x", magnification);
                bool show = vignette && magnification > 1.0001f && _scopeRoot != null;
                if (_scopeRoot != null) _scopeRoot.gameObject.SetActive(show);
                if (show)
                {
                    var rect = ((RectTransform)Root).rect;
                    float aspect = rect.width / Mathf.Max(1f, rect.height);
                    // clearRadius 现固定 0.85（与倍率无关，倍率由 FOV 表达），故纹理只随宽高比重建；
                    // 分划用绝对像素布局，遮罩 RawImage 会随屏自动缩放——屏高变化时必须重排分划，否则与遮罩圆错位。
                    bool aspectChanged = !Mathf.Approximately(aspect, _lastAspect);
                    bool sizeChanged = !Mathf.Approximately(rect.height, _lastViewH);
                    if (aspectChanged)
                    {
                        // 2026-10-15 按参考图重定光圈语义：光圈固定为屏高的 85%（CS/PUBG 惯例——镜内窗口不随倍率缩放）。
                        // 旧公式 1/倍率 使 3x 仅 33% 屏高、6x 仅 17%，与参考狙击镜差距过大。
                        float clearRadius = 0.85f;
                        var newTex = MakeVignetteTexture(clearRadius, aspect);
                        if (_scopeVignette.texture is Texture2D old) Destroy(old);
                        _scopeVignette.texture = newTex;
                        _lastAspect = aspect;
                        // 2026-10-15 诊断：遮罩不渲染问题一次性现场（父链/激活态/矩形/纹理/Canvas/纹理像素读回）
                        var canvas = _scopeRoot.GetComponentInParent<Canvas>();
                        var cCenter = newTex.GetPixel(128, 128);
                        var cCorner = newTex.GetPixel(2, 2);
                        GameDebugger.Event("Scope",
                            $"[镜内诊断] Root.rect={rect} scopeRoot.rect={_scopeRoot.rect} activeInHierarchy={_scopeRoot.gameObject.activeInHierarchy} " +
                            $"parent={_scopeRoot.parent?.name} tex={(newTex != null ? newTex.width + "x" + newTex.height : "null")} " +
                            $"canvas={(canvas != null ? canvas.name : "无")} vigEnabled={_scopeVignette != null && _scopeVignette.enabled} " +
                            $"uvRect={_scopeVignette.uvRect} color={_scopeVignette.color} " +
                            $"像素[中心a={cCenter.a:F2} 角a={cCorner.a:F2}] cr={clearRadius:F2} asp={aspect:F2}");
                    }
                    if (aspectChanged || sizeChanged)
                    {
                        LayoutScopeReticle(0.85f * rect.height * 0.5f);
                        _lastViewH = rect.height;
                    }
                }
                _lastScopeMag = magnification;
            }
            else
            {
                _scopeText.gameObject.SetActive(false);
                if (_scopeRoot != null) _scopeRoot.gameObject.SetActive(false);
                _lastScopeMag = 0f;
            }
        }

        /// <summary>构建倍镜镜内画面：全屏容器 = 全屏遮罩 RawImage（纹理烘焙椭圆抵消拉伸）+ 镜柱 + 细刻度分划。
        /// 参考真实狙击镜（German #4 分划）：光圈为正圆、四条粗镜柱从镜片边缘伸向中心、中央细十字带刻度。</summary>
        private void BuildScopeOverlay()
        {
            var root = new GameObject("ScopeOverlay", typeof(RectTransform));
            root.transform.SetParent(Root, false);
            var rootRt = (RectTransform)root.transform;
            rootRt.anchorMin = Vector2.zero; rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero; rootRt.offsetMax = Vector2.zero;
            _scopeRoot = rootRt;

            _scopeVignetteTex = MakeVignetteTexture(1f, 16f / 9f);   // 占位：首次开镜按实际倍率/宽高比重建
            var vigGo = new GameObject("ScopeVignette", typeof(RectTransform));
            vigGo.transform.SetParent(rootRt, false);
            var vigRt = (RectTransform)vigGo.transform;
            vigRt.anchorMin = Vector2.zero; vigRt.anchorMax = Vector2.one;
            vigRt.offsetMin = Vector2.zero; vigRt.offsetMax = Vector2.zero;
            _scopeVignette = vigGo.AddComponent<RawImage>();
            _scopeVignette.texture = _scopeVignetteTex;
            _scopeVignette.raycastTarget = false;

            // 镜柱与分划只建一次，尺寸随光圈半径在 LayoutScopeReticle 里刷新（后加的兄弟节点盖在遮罩之上）
            _scopePosts = new RectTransform[4];
            for (int i = 0; i < 4; i++) _scopePosts[i] = CreateBlackRect("ScopePost" + i, rootRt);
            _scopeLines = new RectTransform[2];
            for (int i = 0; i < 2; i++) _scopeLines[i] = CreateBlackRect("ScopeLine" + i, rootRt);
            _scopeTicks = new RectTransform[12];
            for (int i = 0; i < 12; i++) _scopeTicks[i] = CreateBlackRect("ScopeTick" + i, rootRt);

            rootRt.gameObject.SetActive(false);
        }

        private RectTransform CreateBlackRect(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var img = go.AddComponent<Image>();
            img.color = Color.black;
            img.raycastTarget = false;
            return rt;
        }

        /// <summary>按光圈可见半径（画布单位）刷新镜柱与分划：全部随倍率等比缩放，保持真实倍镜比例。
        /// 镜柱从光圈边缘伸向中心、止于约 0.45R 处；细十字贯穿光圈；刻度位于 ±0.25R/±0.5R/±0.75R。</summary>
        private void LayoutScopeReticle(float windowR)
        {
            float lineT = Mathf.Max(2f, windowR * 0.012f);   // 细十字线宽
            float postT = windowR * 0.045f;                  // 镜柱厚度
            float postLen = windowR * 0.55f;                 // 镜柱长度（边缘伸入）
            float tickLen = windowR * 0.06f;                 // 刻度短线长
            float diam = windowR * 2f;
            float postOff = windowR - postLen * 0.5f;

            // 镜柱 0上 1下 2左 3右
            _scopePosts[0].sizeDelta = new Vector2(postT, postLen);
            _scopePosts[0].anchoredPosition = new Vector2(0f, postOff);
            _scopePosts[1].sizeDelta = new Vector2(postT, postLen);
            _scopePosts[1].anchoredPosition = new Vector2(0f, -postOff);
            _scopePosts[2].sizeDelta = new Vector2(postLen, postT);
            _scopePosts[2].anchoredPosition = new Vector2(-postOff, 0f);
            _scopePosts[3].sizeDelta = new Vector2(postLen, postT);
            _scopePosts[3].anchoredPosition = new Vector2(postOff, 0f);

            // 细十字 0竖 1横
            _scopeLines[0].sizeDelta = new Vector2(lineT, diam);
            _scopeLines[0].anchoredPosition = Vector2.zero;
            _scopeLines[1].sizeDelta = new Vector2(diam, lineT);
            _scopeLines[1].anchoredPosition = Vector2.zero;

            // 刻度：横轴 6 条（竖向短线）+ 竖轴 6 条（横向短线）
            float[] fr = { -0.75f, -0.5f, -0.25f, 0.25f, 0.5f, 0.75f };
            for (int i = 0; i < 6; i++)
            {
                float x = fr[i] * windowR;
                _scopeTicks[i].sizeDelta = new Vector2(lineT, tickLen);
                _scopeTicks[i].anchoredPosition = new Vector2(x, 0f);
                _scopeTicks[i + 6].sizeDelta = new Vector2(tickLen, lineT);
                _scopeTicks[i + 6].anchoredPosition = new Vector2(0f, x);
            }
        }

        /// <summary>生成镜筒遮罩纹理：d &lt; clearRadius 的椭圆内圈透明（可见），其外渐变到不透明黑（镜筒/视野盲区）。
        /// 横向距离按画布宽高比 aspect 放大——UV 椭圆经全屏拉伸后恰为屏幕正圆，clearRadius 以半屏高为单位；
        /// clearRadius 越小，镜头内可见窗口越小、四周盲区越大；倍率越高 clearRadius 越小。</summary>
        private static Texture2D MakeVignetteTexture(float clearRadius, float aspect)
        {
            const int s = 256;
            // 2026-10-15：过渡带宽 0.4 → 0.12。旧版过渡太软（3x 时从 0.33 渐变到 0.73 才全黑），
            // 实际可见范围比设定值大一半以上，玩家感知"光圈偏大"；收窄后镜片边缘接近真实倍镜的清晰圆。
            const float falloff = 0.12f;   // 透明窗口到全黑的过渡柔和度
            var tex = new Texture2D(s, s);
            var cols = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    // B 方案核心：横向距离乘 aspect，UV 椭圆 + 全屏拉伸 = 屏幕正圆
                    float dx = (x / (float)(s - 1) - 0.5f) * 2f * aspect;
                    float dy = (y / (float)(s - 1) - 0.5f) * 2f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // 内圈透明可见，外圈（含四角）渐变到不透明黑——模拟透过倍镜看、镜头外看不到。
                    // 2026-10-15 重大修复：旧写法 SmoothStep(clearRadius, clearRadius+falloff, d) 误用 API——
                    // C# Mathf.SmoothStep(from,to,t) 第三参是插值系数而非距离值（ShaderLab 的 smoothstep 才是），
                    // 导致整张纹理 alpha 恒在 [clearRadius, clearRadius+falloff]≈全黑幕布，透明圆从未生效。
                    // 正确 GLSL 语义：先把距离归一化为 0~1 的 t，再做 smootherstep。
                    float t = Mathf.Clamp01((d - clearRadius) / falloff);
                    float a = t * t * (3f - 2f * t);
                    cols[y * s + x] = new Color(0f, 0f, 0f, a);
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            return tex;
        }
    }
}
