using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 爆炸闪光：0.35s 内从小球膨胀到杀伤半径并淡出。
    /// 目的是让"哪里炸了"一眼可见——手雷的杀伤是范围型的，
    /// 没有视觉落点玩家无法建立"扔到哪才有用"的空间感。
    /// 由 ThrowableSystem.Tick 按 dt 驱动（暂停时定格）。
    /// </summary>
    public class BlastFx : MonoBehaviour
    {
        private const float Life = 0.35f;

        private float _age;
        private float _radius;
        private Transform _sphere;
        private Material _mat;
        private bool _built;

        public bool IsDone => _age >= Life;
        public bool IsRetired { get; private set; }

        private void Awake()
        {
            gameObject.SetActive(false);
        }

        public void Play(Vector3 center, float radius)
        {
            _age = 0f;
            _radius = Mathf.Max(0.2f, radius);
            Build();
            Apply(0f);
            transform.position = center;
            gameObject.SetActive(true);
            IsRetired = false;
        }

        private void Build()
        {
            if (_built) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Blast";
            go.transform.SetParent(transform, false);
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            _sphere = go.transform;
            _mat = FxMaterial.Transparent(new Color(1f, 0.62f, 0.22f, 0.9f));
            FxMaterial.Apply(go.GetComponent<Renderer>(), _mat);
            _built = true;
        }

        public void Step(float dt)
        {
            if (IsRetired) return;
            _age += dt;
            Apply(Mathf.Clamp01(_age / Life));
        }

        private void Apply(float t)
        {
            // 先猛后缓：前 35% 时间涨到 80% 大小，剩下的缓慢铺满 + 淡出
            var grow = t < 0.35f ? (t / 0.35f) * 0.8f : 0.8f + 0.2f * ((t - 0.35f) / 0.65f);
            var s = Mathf.Max(0.05f, _radius * 2f * grow);
            if (_sphere != null) _sphere.localScale = new Vector3(s, s, s);
            if (_mat != null)
            {
                var a = 0.9f * (1f - t * t);   // 二次淡出，避免线性淡出的"塑料感"
                _mat.color = new Color(1f, Mathf.Lerp(0.62f, 0.35f, t), Mathf.Lerp(0.22f, 0.12f, t), a);
            }
        }

        public void Retire()
        {
            IsRetired = true;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
