using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 一团烟雾（起雾 → 膨胀 → 维持 → 淡出）。
    ///
    /// 纯视觉 + 纯数学：遮蔽判定走 SmokeMath 的线段-球相交（headless 可单测），
    /// 半径/透明度按生命周期插值，由 ThrowableSystem.Tick 按 dt 驱动（暂停时不推进）。
    ///
    /// 视觉用 3 个相位错开的球拼成"烟团"而不是单球：单球膨胀看起来像吹气球，
    /// 三个不同缩放/朝向的球叠加才有烟的团块感（沿用项目图元拼装的一贯做法）。
    /// </summary>
    public class SmokeVolume : MonoBehaviour
    {
        private const int PuffCount = 3;

        private float _age;
        private float _expand, _hold, _fade;
        private float _minR, _maxR, _opacity;
        private readonly Transform[] _puffs = new Transform[PuffCount];
        private Material _mat;
        private bool _built;

        public bool IsExpired { get; private set; }
        public bool IsRetired { get; private set; }

        /// <summary>当前有效遮蔽半径（起雾完成后才满，膨胀期按插值给）。</summary>
        public float BlockRadius { get; private set; }

        public Vector3 Center => transform.position;

        private void Awake()
        {
            gameObject.SetActive(false);
        }

        /// <summary>在当前位置起雾。</summary>
        public void Begin(in ThrowableDef def)
        {
            _age = 0f;
            _expand = def.SmokeExpandSec;
            _hold = def.SmokeHoldSec;
            _fade = def.SmokeFadeSec;
            _minR = def.SmokeMinRadius;
            _maxR = def.SmokeMaxRadius;
            _opacity = def.SmokeOpacity;
            IsExpired = false;
            IsRetired = false;
            BlockRadius = _minR;
            Build();
            Apply(0f, 0f);
            gameObject.SetActive(true);
        }

        private void Build()
        {
            if (_built) return;
            _mat = FxMaterial.Transparent(new Color(0.80f, 0.82f, 0.84f, 0f));
            for (var i = 0; i < PuffCount; i++)
            {
                var puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = "Puff_" + i;
                puff.transform.SetParent(transform, false);
                var c = puff.GetComponent<Collider>();
                if (c != null) Destroy(c);
                FxMaterial.Apply(puff.GetComponent<Renderer>(), _mat);
                _puffs[i] = puff.transform;
            }
            _built = true;
        }

        /// <summary>推进一帧。返回是否仍在生效（false = 可回收）。</summary>
        public void Step(float dt)
        {
            if (IsRetired) return;
            _age += dt;

            float radius, alpha;
            if (_age <= _expand)
            {
                var t = _expand > 0f ? _age / _expand : 1f;
                radius = Mathf.Lerp(_minR, _maxR, t);
                alpha = _opacity * t;
            }
            else if (_age <= _expand + _hold)
            {
                radius = _maxR;
                alpha = _opacity;
            }
            else
            {
                var t = _fade > 0f ? Mathf.Clamp01((_age - _expand - _hold) / _fade) : 1f;
                radius = _maxR;
                alpha = _opacity * (1f - t);
                if (t >= 1f) IsExpired = true;
            }
            Apply(radius, alpha);
        }

        private void Apply(float radius, float alpha)
        {
            BlockRadius = radius;
            if (_mat != null) _mat.color = new Color(0.80f, 0.82f, 0.84f, alpha);
            // 三个球各带一点偏移与朝向差，避免三球同心看起来像单球
            for (var i = 0; i < PuffCount; i++)
            {
                if (_puffs[i] == null) continue;
                var t = (i + 1f) / (PuffCount + 1f);
                var s = radius * (1.55f - 0.28f * t);
                _puffs[i].localScale = new Vector3(s, s * 0.82f, s);
                _puffs[i].localPosition = new Vector3(
                    Mathf.Cos(t * 6.283f) * radius * 0.42f,
                    radius * 0.18f * (i - 1f),
                    Mathf.Sin(t * 6.283f) * radius * 0.42f);
                _puffs[i].localRotation = Quaternion.Euler(0f, t * 137f, 0f);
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
