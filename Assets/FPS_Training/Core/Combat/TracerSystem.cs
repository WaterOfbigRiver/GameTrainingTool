using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 曳光 / 子弹视觉系统：每次开火从枪口(origin)到命中点(to)画一道短暂光束，
    /// 弥补 ShootingService 纯射线无可见弹道的短板。LineRenderer 池化复用，避免运行时分配。
    /// 由 GameBootstrap 订阅 WeaponService.OnShotFired 后调用 Show(from, to) 接线。
    /// </summary>
    public class TracerSystem : MonoBehaviour
    {
        // 曳光存活 0.12s（约 7 帧@60fps）：曾取 0.05s，仅 3 帧，肉眼几乎不可见，
        // 表现为"开火看不到子弹"。加粗至 0.05m 同理（0.035m 在远距离仅 1 像素宽）。
        [SerializeField] private float _duration = 0.12f;   // 曳光存活时间（秒）
        [SerializeField] private float _width = 0.05f;      // 光束粗细（米）
        [SerializeField] private Color _color = new Color(1f, 0.9f, 0.45f);
        [SerializeField] private float _maxLength = 200f;   // 落空时曳光最长距离（避免超长光束）
        [SerializeField] private float _muzzleFlashTime = 0.03f;

        private readonly List<Tracer> _active = new List<Tracer>();
        private readonly Queue<LineRenderer> _pool = new Queue<LineRenderer>();
        private Material _lineMat;
        private Light _muzzleLight;
        private GameObject _muzzleFlashGo;   // 可见枪口闪光（小球，挂在枪口，避免仅有点光源时在不同表面看起来形状不一）
        private float _muzzleLife;
        private bool _initialized;

        private void Awake() => EnsureInitialized();

        /// <summary>
        /// 幂等初始化（已初始化则直接返回）。
        /// Play Mode 下 AddComponent 立即触发 Awake；EditMode 命令行自检（-executeMethod，
        /// 如 BatchTest / TestHarness）下 **Awake 不会自动执行**，而开火链路会在同一次调用里走到
        /// Show() —— 旧实现因此拿到 null 的 _muzzleLight 抛 NRE，表现为"开火/换弹 6 项用例全红"。
        /// 故 Show/Update 也懒触发本方法，不再依赖"Awake 必先于第一次开火"。
        /// </summary>
        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            // Sprites/Default 支持顶点色 + 透明，LineRenderer 的 start/endColor 即顶点色，可淡出。
            // Sprites/Default 支持顶点色 + 透明，LineRenderer 的 start/endColor 即顶点色，可淡出。
            // 若该着色器在构建后未被打包则回退到始终随包的内置 Hidden/Internal-Colored；取不到时
            // 置 null，CreateLine 会改用 LineRenderer 默认材质（仍按 start/endColor 渲染，不崩溃）。
            var lineShader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
            _lineMat = lineShader != null ? new Material(lineShader) : null;
            if (_lineMat != null) _lineMat.SetColor("_Color", Color.white);

            var ml = new GameObject("MuzzleFlash").AddComponent<Light>();
            ml.transform.SetParent(transform, false);
            ml.type = LightType.Point;
            ml.range = 6f;
            ml.intensity = 3f;
            ml.color = new Color(1f, 0.85f, 0.5f);
            ml.shadows = LightShadows.None;
            ml.enabled = false;
            _muzzleLight = ml;

            // 可见枪口闪光：加性小球挂枪口，避免"只有点光源、在不同表面看起来像三角/圆球"的歧义
            var flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "MuzzleFlashMesh";
            flash.transform.SetParent(transform, false);
            var fmr = flash.GetComponent<Renderer>();
            if (fmr != null)
            {
                var flashShader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
                fmr.material = flashShader != null
                    ? new Material(flashShader) { color = new Color(1f, 0.85f, 0.4f, 0.85f) }
                    : fmr.material;
                fmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fmr.receiveShadows = false;
            }
            var fc = flash.GetComponent<Collider>();
            if (fc != null) UnityEngine.Object.Destroy(fc);
            flash.transform.localScale = Vector3.one * 0.025f; // 枪口火光球（原0.12，过大→缩到0.025）
            flash.SetActive(false);
            _muzzleFlashGo = flash;
        }

        /// <summary>显示一道从 from 到 to 的曳光，并触发枪口闪光。</summary>
        public void Show(Vector3 from, Vector3 to)
        {
            EnsureInitialized();

            // 落空时命中点在极远处，限长避免拉出贯穿全图的超长光束。
            var d = Vector3.Distance(from, to);
            if (d > _maxLength) to = from + (to - from).normalized * _maxLength;

            var lr = _pool.Count > 0 ? _pool.Dequeue() : CreateLine();
            lr.gameObject.SetActive(true);
            lr.SetPositions(new[] { from, to });
            lr.startColor = lr.endColor = _color;
            _active.Add(new Tracer { Lr = lr, Life = _duration });

            if (_muzzleLight != null)
            {
                _muzzleLight.transform.position = from;
                _muzzleLight.enabled = true;
            }
            _muzzleLife = _muzzleFlashTime;
            if (_muzzleFlashGo != null) { _muzzleFlashGo.transform.position = from; _muzzleFlashGo.SetActive(true); }
        }

        private LineRenderer CreateLine()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.material = _lineMat;
            lr.useWorldSpace = true;
            lr.startWidth = lr.endWidth = _width;
            lr.positionCount = 2;
            lr.sortingOrder = 10;
            return lr;
        }

        private void Update()
        {
            if (!_initialized) return;   // EditMode 下未开过火：无需推进，也避免 _muzzleLight 为空
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var t = _active[i];
                t.Life -= UnityEngine.Time.deltaTime;
                if (t.Life <= 0f)
                {
                    t.Lr.gameObject.SetActive(false);
                    _pool.Enqueue(t.Lr);
                    _active.RemoveAt(i);
                }
                else
                {
                    var c = _color;
                    c.a = Mathf.Clamp01(t.Life / _duration);
                    t.Lr.startColor = t.Lr.endColor = c; // 随时间淡出
                }
            }

            if (_muzzleLife > 0f)
            {
                _muzzleLife -= UnityEngine.Time.deltaTime;
                if (_muzzleLife <= 0f) { if (_muzzleLight != null) _muzzleLight.enabled = false; if (_muzzleFlashGo != null) _muzzleFlashGo.SetActive(false); }
            }
        }

        private class Tracer
        {
            public LineRenderer Lr;
            public float Life;
        }
    }
}
