using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 生成方向预告 HUD（屏幕边缘楔形闪光）：
    /// 靶体生成瞬间，按"目标方位相对相机视线"的水平偏航角，在屏幕中心周围的圆环上
    /// 放一个指向该方位的白色楔形并 0.4s 线性淡出——帮玩家快速找到屏外/侧向的新靶
    /// （默认生成扇形 ±70° 超出 90° FOV 的 ±45° 视野，约 1/3 靶不在屏内，reflex 短窗口来不及盲找）。
    ///
    /// 实现要点：
    /// - 全屏透明 RectTransform 覆盖层，全部 Graphic raycastTarget=false，不拦截任何鼠标点击；
    /// - 槽位池 4 个循环使用：flick 补靶同帧多靶时各闪各的，互不覆盖；
    /// - 三角贴图程序化生成（白色，便于 tint），参照 TrainingHUDView.MakeVignetteTexture 的 SetPixels 写法；
    /// - 不进 DI 容器：由 GameBootstrap 创建（挂 UIRoot Canvas 下）、注入相机并订阅 ITargetSpawner.OnTargetSpawned。
    /// </summary>
    public class SpawnDirectionIndicator : MonoBehaviour
    {
        /// <summary>当前实例（启动器/设置页直接读写，免逐层传引用；参照 Crosshair.Current 模式）。</summary>
        public static SpawnDirectionIndicator Current;

        private Camera _cam;          // 玩家相机（GameBootstrap 注入；Flash 时为空则回退 Camera.main）
        private bool _enabled = true; // 开关（设置 ShowSpawnHint）：关闭时 Flash 直接忽略

        private RectTransform _root;  // 全屏覆盖层（锚点拉满父 Canvas）
        private Sprite _wedgeSprite;  // 程序化白色三角（顶点朝上，靠旋转指向任意方位）

        // 楔形淡出时长（秒）：足够形成"方位闪现"感知，又不干扰瞄准节奏
        private const float FadeSec = 0.4f;
        // 楔形中心到屏幕中心的距离 = min(宽,高) × 该系数（略小于半屏，任意方向都留在屏内）
        private const float RingRadiusRatio = 0.42f;
        // 槽位数：flick 单帧最多补 2~3 靶，4 槽循环足够
        private const int SlotCount = 4;

        private readonly Image[] _slots = new Image[SlotCount];
        private readonly CanvasGroup[] _slotGroups = new CanvasGroup[SlotCount];
        // 每槽淡出进度：<0 = 空闲；[0,1) = 淡出中
        private readonly float[] _fade = new float[SlotCount];

        private void Awake()
        {
            Current = this;
            Build();
            // 淡出进度以 -1 表示空闲（与 Update 的 "<0=空闲" 口径一致；float[] 默认 0 会被误判为"正在淡出"）
            for (int i = 0; i < SlotCount; i++) _fade[i] = -1f;
        }

        /// <summary>开关（设置 ShowSpawnHint）：关闭时整个覆盖层隐藏且 Flash 直接忽略。</summary>
        public void SetEnabled(bool on)
        {
            _enabled = on;
            gameObject.SetActive(on);
        }

        /// <summary>注入玩家相机；传 null 时 Flash 内部回退 Camera.main。</summary>
        public void SetCamera(Camera cam)
        {
            _cam = cam;
        }

        /// <summary>靶体生成瞬间调用：在对应方位放一个楔形并启动 0.4s 淡出。</summary>
        public void Flash(Vector3 targetWorldPos)
        {
            if (!_enabled) return;

            // 相机兜底：注入失败/相机被销毁时尝试 Camera.main（玩家相机带 MainCamera 标签）
            var camT = _cam != null ? _cam.transform : null;
            if (camT == null && Camera.main != null) camT = Camera.main.transform;
            if (camT == null || _root == null) return;

            // 水平偏航角（度）：正 = 靶在视线右侧，负 = 左侧，±180 = 正后方（与 TargetSpawner 诊断口径一致）
            var fwd = camT.forward; fwd.y = 0f;
            var to = targetWorldPos - camT.position; to.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f || to.sqrMagnitude < 1e-6f) return;
            float rel = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            while (rel > 180f) rel -= 360f;
            while (rel < -180f) rel += 360f;

            // 选槽：优先空闲；全忙则抢占淡出最深的槽（视觉上最接近消失，覆盖损失最小）
            int idx = -1;
            for (int i = 0; i < SlotCount; i++)
                if (_fade[i] < 0f) { idx = i; break; }
            if (idx < 0)
            {
                float deepest = -1f;
                for (int i = 0; i < SlotCount; i++)
                    if (_fade[i] > deepest) { deepest = _fade[i]; idx = i; }
            }

            // 槽未就绪（极端初始化竞态）：直接放弃本次闪烁，避免 NRE
            if (_slots[idx] == null || _slotGroups[idx] == null) return;

            // 布局：以屏幕中心为圆心、半径按 min(宽,高) 取（CanvasScaler 参考分辨率 1920x1080 下自动等比）
            float radius = Mathf.Min(_root.rect.width, _root.rect.height) * RingRadiusRatio;
            float wedge = Mathf.Max(24f, radius * 0.16f);   // 楔形边长随环半径缩放，小屏不至于看不见
            var rt = _slots[idx].rectTransform;
            rt.sizeDelta = new Vector2(wedge, wedge);
            // 屏幕坐标：上 = 前方(0°)，右 = +90°；Unity Z 轴旋转逆时针为正，故旋转取 -rel
            float rad = rel * Mathf.Deg2Rad;
            rt.anchoredPosition = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * radius;
            rt.localEulerAngles = new Vector3(0f, 0f, -rel);

            _fade[idx] = 0f;                 // 重启该槽淡出
            _slotGroups[idx].alpha = 1f;
            _slots[idx].gameObject.SetActive(true);
        }

        /// <summary>构建全屏覆盖层与 4 个楔形槽位。</summary>
        private void Build()
        {
            _root = (RectTransform)transform;
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            if (_wedgeSprite == null)
                _wedgeSprite = Sprite.Create(MakeWedgeTexture(),
                    new Rect(0, 0, WedgeTexSize, WedgeTexSize), new Vector2(0.5f, 0.5f));

            for (int i = 0; i < SlotCount; i++)
            {
                var go = new GameObject("Wedge" + i, typeof(RectTransform));
                go.transform.SetParent(_root, false);
                var rt = (RectTransform)go.transform;
                // 锚点/轴心都取中心：anchoredPosition 即相对屏幕中心的圆环坐标
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.gameObject.SetActive(false);
                var img = go.AddComponent<Image>();
                img.sprite = _wedgeSprite;
                // 橙色（与敌方曳光指示同族配色）：白色在浅色场景里辨识度不足，橙色更醒目
                img.color = new Color(1f, 0.55f, 0.1f);
                img.raycastTarget = false;   // 预告层永不拦截点击
                _slots[i] = img;
                // 每槽独立 CanvasGroup 淡出：同帧多靶（flick 补靶）互不干扰
                _slotGroups[i] = go.AddComponent<CanvasGroup>();
                _fade[i] = -1f;
            }
        }

        private void Update()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (_fade[i] < 0f) continue;
                var grp = _slotGroups[i];
                if (grp == null) { _fade[i] = -1f; continue; }   // 槽未就绪：跳过，避免 NRE
                _fade[i] += Time.deltaTime / FadeSec;
                if (_fade[i] >= 1f)
                {
                    _fade[i] = -1f;
                    if (_slots[i] != null) _slots[i].gameObject.SetActive(false);
                }
                else
                {
                    grp.alpha = 1f - _fade[i];   // 1→0 线性淡出
                }
            }
        }

        // ---- 三角贴图（程序化） ----

        private const int WedgeTexSize = 64;

        /// <summary>生成"顶点朝上"的白色三角贴图：顶点 (0.5,1)、底角 (0,0)/(1,0)。白色便于按需 tint。</summary>
        private static Texture2D MakeWedgeTexture()
        {
            var tex = new Texture2D(WedgeTexSize, WedgeTexSize, TextureFormat.RGBA32, false);
            var cols = new Color[WedgeTexSize * WedgeTexSize];
            for (int y = 0; y < WedgeTexSize; y++)
            {
                for (int x = 0; x < WedgeTexSize; x++)
                {
                    float u = (x + 0.5f) / WedgeTexSize;
                    float v = (y + 0.5f) / WedgeTexSize;
                    // 三角形内判定：左边缘 u ≥ v/2，右边缘 u ≤ 1 − v/2（v=1 时收敛到顶点）
                    bool inside = u >= v * 0.5f && u <= 1f - v * 0.5f;
                    cols[y * WedgeTexSize + x] = inside ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            return tex;
        }
    }
}
