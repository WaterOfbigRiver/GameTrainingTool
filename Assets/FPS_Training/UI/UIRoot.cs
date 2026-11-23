using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FPS_Training.UI
{
    /// <summary>
    /// UI 根节点：创建单一 Canvas 与 EventSystem，供所有视图复用
    /// 全局只允许一个 UIRoot 实例
    /// </summary>
    public class UIRoot : MonoBehaviour
    {
        private static UIRoot _instance;
        public static UIRoot Instance => _instance;

        public Canvas Canvas { get; private set; }
        public RectTransform CanvasRect { get; private set; }
        public EventSystem EventSystem { get; private set; }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureCanvas();
            EnsureEventSystem();
        }

        public void EnsureCanvas()
        {
            Canvas = GetComponent<Canvas>();
            if (Canvas == null) Canvas = gameObject.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 0;

            var scaler = gameObject.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // Z5（2026-10-21）：不再固定 0.5（会在竖屏/超宽屏下把内容拉伸、边缘溢出）。
            // 匹配轴改为按当前分辨率动态选择，见 UpdateScalerMatch。
            scaler.matchWidthOrHeight = 1f;   // 初值；EnsureCanvas 末尾按当前分辨率重算
            UpdateScalerMatch();

            var raycaster = gameObject.GetComponent<GraphicRaycaster>();
            if (raycaster == null) gameObject.AddComponent<GraphicRaycaster>();

            CanvasRect = Canvas.GetComponent<RectTransform>();
        }

        private void EnsureEventSystem()
        {
            var existing = FindObjectOfType<EventSystem>();
            if (existing != null)
            {
                EventSystem = existing;
                return;
            }
            var esGo = new GameObject("EventSystem");
            esGo.transform.SetParent(transform);
            EventSystem = esGo.AddComponent<EventSystem>();
            esGo.AddComponent<StandaloneInputModule>();
        }

        private Vector2 _lastScreenSize = Vector2.zero;

        /// <summary>
        /// Z5（2026-10-21）：按屏幕宽高比选 matchWidthOrHeight，避免固定 0.5 在极端宽高比下拉伸/溢出。
        /// 参考分辨率 1920×1080（宽高比≈1.778）：
        ///   · 屏幕比参考更宽（含多数横屏）→ 匹配高度(1)，两侧留白，纵向不裁切；
        ///   · 屏幕比参考更窄/竖屏         → 匹配宽度(0)，上下留白，横向不裁切。
        /// 单轴匹配保证 x/y 缩放一致（无拉伸），多余空间落到未被匹配的另一轴。
        /// </summary>
        private void UpdateScalerMatch()
        {
            var scaler = gameObject.GetComponent<CanvasScaler>();
            if (scaler == null || scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return;
            float refAspect = scaler.referenceResolution.x / scaler.referenceResolution.y;
            float screenAspect = Screen.width / (float)Screen.height;
            scaler.matchWidthOrHeight = screenAspect >= refAspect ? 1f : 0f;
        }

        private void Update()
        {
            if (Screen.width != _lastScreenSize.x || Screen.height != _lastScreenSize.y)
            {
                _lastScreenSize = new Vector2(Screen.width, Screen.height);
                UpdateScalerMatch();
            }
        }

        /// <summary>
        /// 在 Canvas 下创建一个子节点并返回其 RectTransform
        /// </summary>
        public RectTransform CreateChild(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(CanvasRect, false);
            return go.GetComponent<RectTransform>();
        }
    }
}
