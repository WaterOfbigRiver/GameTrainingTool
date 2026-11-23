using FPS_Training.Core;
using FPS_Training.Data;
using FPS_Training.Debugging;
using FPS_Training.UI.Views;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 视图基类：实现 IView 通用逻辑 + UGUI 元素创建辅助方法
    /// 所有具体视图继承此类，在 Awake 中构建 UI
    /// 字体与配色统一取自 <see cref="UITheme"/>
    /// </summary>
    public abstract class ViewBase : MonoBehaviour, IView
    {
        protected RectTransform Root;
        protected UIRoot UIRoot;
        private bool _desiredVisible;
        // 记录本视图按哪种语言/字体版本构建；与当前版本不一致时，Show 时懒重建
        private int _builtLangVersion = -1;
        private int _builtFontVersion = -1;

        public virtual bool IsVisible => Root != null && Root.gameObject.activeSelf;

        protected virtual void Awake()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// 幂等初始化（Root 已建则直接返回）。
        /// Play Mode 下 AddComponent 立即触发 Awake 走这里；EditMode 命令行自检
        /// （-executeMethod，如 BatchTest / TestHarness）下 Awake 不会自动执行，
        /// 而 UIRegistrationController.Register 会在注册期同步调用 BindPlans/BindScenarios
        /// 等经由 CreatePanel 构建 UI 的方法——故 UI 辅助方法内部也懒触发本方法，
        /// 不再依赖"Awake 必先于 Bind 调用"的隐式时序。
        /// </summary>
        private void EnsureInitialized()
        {
            if (Root != null) return;
            UIRoot = UIRoot.Instance != null ? UIRoot.Instance : FindObjectOfType<UIRoot>();
            if (UIRoot == null)
            {
                var go = new GameObject("UIRoot");
                UIRoot = go.AddComponent<UIRoot>();
            }
            if (UIRoot.CanvasRect == null) UIRoot.EnsureCanvas();
            Root = UIRoot.CreateChild(GetType().Name);
            Root.anchorMin = Vector2.zero;
            Root.anchorMax = Vector2.one;
            Root.offsetMin = Vector2.zero;
            Root.offsetMax = Vector2.zero;
            BuildUI();
            _builtLangVersion = Localization.Version;
            _builtFontVersion = UITheme.Version;
            Root.gameObject.SetActive(_desiredVisible);
            GameDebugger.Event("View", $"{GetType().Name}.Awake/Build 完成 lang={Localization.Version} visible={(Root != null && Root.gameObject.activeSelf ? 1 : 0)}");
        }

        /// <summary>
        /// 子类在此构建具体 UI 元素
        /// </summary>
        protected abstract void BuildUI();

        public virtual void Show()
        {
            _desiredVisible = true;
            // 语言/字体版本不一致（曾在别处切换过）→ 重建以刷新文案与字体（G1 / 字体套）
            if (_builtLangVersion != Localization.Version || _builtFontVersion != UITheme.Version) Rebuild();
            if (Root != null) Root.gameObject.SetActive(true);
            GameDebugger.Event("View", $"{GetType().Name}.Show() visible={(Root != null && Root.gameObject.activeSelf ? 1 : 0)}");
        }

        /// <summary>
        /// 销毁 Root 下的全部子节点并重新 BuildUI，用于语言/字体切换后刷新。
        /// 外部事件订阅（OnBackRequested 等）挂在视图实例上、不随子节点销毁，故安全。
        /// 子类可 override 以在重建后重放一次性推入的动态状态（G1-B2/B3）。
        /// </summary>
        public virtual void Rebuild()
        {
            if (Root == null) return;
            for (int i = Root.childCount - 1; i >= 0; i--)
                Object.Destroy(Root.GetChild(i).gameObject);
            BuildUI();
            _builtLangVersion = Localization.Version;
            _builtFontVersion = UITheme.Version;
            // 【开发期埋点】切语言/字体重建是历史三次崩溃/空白的高发点（#17/#29/#30），留痕便于事后确认重建次序
            GameDebugger.Event("View", $"{GetType().Name}.Rebuild() 重建完成 lang={Localization.Version} font={UITheme.Version}");
        }

        public virtual void Hide()
        {
            _desiredVisible = false;
            if (Root != null) Root.gameObject.SetActive(false);
            GameDebugger.Event("View", $"{GetType().Name}.Hide() visible={(Root != null && Root.gameObject.activeSelf ? 1 : 0)}");
        }

        public virtual void BindData(object data) { }

        // ========== UGUI 创建辅助方法 ==========

        protected RectTransform CreatePanel(string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 size, Vector2 pivot, Color? bgColor = null)
        {
            EnsureInitialized();
            var rt = UIRoot.CreateChild(name);
            rt.SetParent(Root, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.sizeDelta = size;
            if (bgColor.HasValue)
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.color = bgColor.Value;
            }
            return rt;
        }

        protected Text CreateText(string name, string content, int fontSize, Color color,
            TextAnchor anchor, RectTransform parent, Vector2 size, Vector2 pos, Font font = null)
        {
            EnsureInitialized();
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var text = go.AddComponent<Text>();
            text.text = Localization.Tr(content);
            text.fontSize = fontSize;
            text.color = color == default(Color) ? UITheme.TextPrimary : color;
            text.alignment = anchor;
            text.font = font != null ? font : UITheme.BodyFont;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        protected Button CreateButton(string name, string label, int fontSize,
            RectTransform parent, Vector2 size, Vector2 pos, System.Action onClick)
        {
            EnsureInitialized();
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;

            var img = go.AddComponent<Image>();
            img.color = UITheme.ButtonBg;

            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = UITheme.ButtonBg;
            colors.highlightedColor = UITheme.ButtonHighlight;
            colors.pressedColor = UITheme.ButtonPressed;
            btn.colors = colors;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(rt, false);
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;
            var labelText = labelGo.AddComponent<Text>();
            labelText.text = Localization.Tr(label);
            labelText.fontSize = fontSize;
            labelText.color = UITheme.TextPrimary;
            labelText.alignment = TextAnchor.MiddleCenter;
            labelText.font = UITheme.Font;

            // 【开发期埋点】按钮点击测试日志：全项目按钮共用一个钩子（删审判只需动这里 + UiClickLog）。
            // 先登记（收尾的"未点击清单"据此算走查覆盖度），再在回调**之前**记一行：
            // 点了没反应时，有没有这一行能直接区分"点击没到按钮"（遮挡/射线/焦点）与"回调逻辑没生效"。
            UiClickLog.Register(GetType().Name, name, label);
            btn.onClick.AddListener(() =>
            {
                UiClickLog.Log(GetType().Name, name, label);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>
        /// 切换按钮的「选中 / 常态」视觉（选中态 = 强调底色 + 描边）。
        ///
        /// 为什么不能只改 Image.color：UGUI 的 Button 用 ColorTint 过渡，最终渲染色是
        /// Image 基色 × colors.normalColor 的乘积。CreateButton 里两者都写了 UITheme.ButtonBg，
        /// 于是常态色被平方成近黑（0.18² ≈ 0.032）；若选中态也只改其中一处，对比度依然上不去，
        /// 真机走查即表现为「选中了但和背景差不多、看不出选了哪个」。
        /// 故选中态把基色提为白、由 normalColor 单独给出强调色，并点亮可选描边。
        /// </summary>
        protected static void ApplyToggleVisual(Button btn, bool active, Color activeColor, Color idleColor)
        {
            if (btn == null) return;
            var img = btn.targetGraphic as Image;
            if (img == null) img = btn.GetComponent<Image>();
            if (img != null) img.color = active ? Color.white : idleColor;

            var colors = btn.colors;
            colors.normalColor = active ? activeColor : idleColor;
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = active ? Color.Lerp(activeColor, Color.white, 0.18f) : UITheme.ButtonHighlight;
            colors.pressedColor = active ? Color.Lerp(activeColor, Color.black, 0.25f) : UITheme.ButtonPressed;
            colors.disabledColor = colors.normalColor;
            btn.colors = colors;

            var outline = btn.GetComponent<Outline>();
            if (outline != null) outline.enabled = active;
        }

        /// <summary>给按钮加一圈默认关闭的描边（选中态由 ApplyToggleVisual 点亮）。</summary>
        protected static Outline AddToggleOutline(Button btn, Color color)
        {
            if (btn == null) return null;
            var outline = btn.gameObject.GetComponent<Outline>();
            if (outline == null) outline = btn.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(2f, -2f);
            outline.useGraphicAlpha = true;
            outline.enabled = false;
            return outline;
        }

        protected Slider CreateSlider(string name, RectTransform parent, Vector2 size, Vector2 pos,
            float min, float max, float value, System.Action<float> onChanged)
        {
            EnsureInitialized();
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;

            var slider = go.AddComponent<Slider>();

            var bg = new GameObject("Background", typeof(RectTransform));
            bg.transform.SetParent(rt, false);
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = UITheme.SliderBg;

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(rt, false);
            var faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0, 0.25f);
            faRt.anchorMax = new Vector2(1, 0.75f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            var fill = new GameObject("Fill", typeof(RectTransform));
            fill.transform.SetParent(faRt, false);
            var fillRt = fill.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            var fillImg = fill.AddComponent<Image>();
            fillImg.color = UITheme.SliderFill;
            slider.fillRect = fillRt;

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(rt, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            haRt.offsetMin = Vector2.zero;
            haRt.offsetMax = Vector2.zero;

            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(haRt, false);
            var handleRt = handle.GetComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(20, 0);
            var handleImg = handle.AddComponent<Image>();
            handleImg.color = UITheme.TextPrimary;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;

            slider.minValue = min;
            slider.maxValue = max;
            slider.value = value;
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }
    }

    /// <summary>
    /// 固定步长滚轮滚动：ScrollRect.scrollSensitivity 的实际滚动量依赖平台滚轮 delta
    /// （每格 ±0.1~1 各平台不一），同一数值体感差异巨大（本机表现为"滚好几次才动一点"）。
    /// 挂在 ScrollRect 的 viewport 上拦截滚轮事件，每格固定滚动 StepPx 像素，跨平台体感一致；
    /// 事件自内容冒泡到 viewport 即被本组件消费，不会再上溯到 ScrollRect 自带的 OnScroll，不会双重滚动。
    /// </summary>
    internal sealed class FixedStepWheelScroll : MonoBehaviour, IScrollHandler
    {
        public ScrollRect Target;
        public float StepPx = 90f;

        public void OnScroll(PointerEventData eventData)
        {
            if (Target == null || Target.content == null || Target.viewport == null) return;
            float overflow = Target.content.rect.height - Target.viewport.rect.height;
            if (overflow <= 0f || Mathf.Approximately(eventData.scrollDelta.y, 0f)) return;
            // 滚轮向上（delta.y>0）= 视口朝内容顶部移动 = normalizedPosition 增大；setter 自带 Clamp01
            Target.verticalNormalizedPosition += Mathf.Sign(eventData.scrollDelta.y) * StepPx / overflow;
        }
    }
}
