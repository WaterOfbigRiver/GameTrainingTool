using UnityEngine;

namespace FPS_Training.Core.Audio
{
    /// <summary>
    /// 程序化音效实现：运行时用 AudioClip.Create 合成短音效，零外部资源依赖
    /// 射击 = 噪声脉冲，命中 = 高频滴声，结算 = 上行琶音
    /// 作为 MonoBehaviour 挂在场景对象上，持有 AudioSource 播放
    /// </summary>
    public class AudioService : MonoBehaviour, IAudioService
    {
        private AudioSource _source;
        private AudioClip _shootClip;
        private AudioClip _hitClip;
        private AudioClip _resultClip;
        private AudioClip _reloadClip;
        private AudioClip _meleeClip;
        private AudioClip _explosionClip;
        private AudioClip _pickupClip;
        private AudioClip _smokePopClip;
        private float _masterVolume = 1f;

        private const int SampleRate = 44100;

        private void Awake()
        {
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // 2D 音效，不随位置衰减
            _source.volume = _masterVolume;
            _shootClip = BuildShootClip();
            _hitClip = BuildHitClip();
            _resultClip = BuildResultClip();
            _reloadClip = BuildReloadClip();
            _meleeClip = BuildMeleeClip();
            _explosionClip = BuildExplosionClip();
            _pickupClip = BuildPickupClip();
            _smokePopClip = BuildSmokePopClip();
        }

        // 换弹：两声短促的"咔哒"（机械感），与射击/命中音色区分明显
        private AudioClip BuildReloadClip()
        {
            const float dur = 0.22f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            int clickLen = Mathf.FloorToInt(0.035f * SampleRate);
            int[] starts = { 0, Mathf.FloorToInt(0.11f * SampleRate) };
            foreach (var s in starts)
            {
                for (int i = 0; i < clickLen && s + i < n; i++)
                {
                    float t = i / (float)clickLen;
                    float env = Mathf.Exp(-t * 9f);
                    float noise = UnityEngine.Random.value * 2f - 1f;
                    data[s + i] += (noise * 0.6f + Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.5f) * env * 0.5f;
                }
            }
            return MakeClip("reload", data);
        }

        public void SetMasterVolume(float volume)
        {
            _masterVolume = Mathf.Clamp01(volume);
            if (_source != null) _source.volume = _masterVolume;
        }

        public float MasterVolume => _masterVolume;

        public void PlayShoot() => Play(_shootClip);
        public void PlayHit() => Play(_hitClip);
        public void PlayResult() => Play(_resultClip);
        public void PlayReload() => Play(_reloadClip);
        public void PlayMelee() => Play(_meleeClip);
        public void PlayExplosion() => Play(_explosionClip);
        public void PlayPickup() => Play(_pickupClip);
        public void PlaySmokePop() => Play(_smokePopClip);

        private void Play(AudioClip clip)
        {
            if (clip == null || _source == null) return;
            _source.PlayOneShot(clip, 1f);
        }

        // 射击：白噪声脉冲 + 快速指数衰减 + 少量低频成分
        private AudioClip BuildShootClip()
        {
            const float dur = 0.09f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Exp(-t * 18f);
                float noise = UnityEngine.Random.value * 2f - 1f;
                float low = Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.4f;
                data[i] = (noise * 0.7f + low) * env * 0.6f;
            }
            return MakeClip("shoot", data);
        }

        // 命中：高频正弦滴声 + 衰减
        private AudioClip BuildHitClip()
        {
            const float dur = 0.12f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Exp(-t * 12f);
                data[i] = Mathf.Sin(2f * Mathf.PI * 1200f * t) * env * 0.5f;
            }
            return MakeClip("hit", data);
        }

        // 结算：上行琶音 C5-E5-G5
        private AudioClip BuildResultClip()
        {
            const float note = 0.14f;
            int per = Mathf.FloorToInt(note * SampleRate);
            float[] freqs = { 523.25f, 659.25f, 783.99f };
            int n = per * freqs.Length;
            var data = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                for (int i = 0; i < per; i++)
                {
                    int idx = k * per + i;
                    float t = i / (float)per;
                    float env = Mathf.Sin(Mathf.PI * t); // 起止平滑包络
                    data[idx] = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * env * 0.4f;
                }
            }
            return MakeClip("result", data);
        }

        // 近战挥砍：高频噪声快速扫频的"唰"声（带通感），与射击/命中的脉冲、滴声明显区分
        private AudioClip BuildMeleeClip()
        {
            const float dur = 0.16f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Sin(Mathf.PI * t) * Mathf.Exp(-t * 3f); // 起止平滑、尾部衰减
                // 频率从 1800Hz 扫到 600Hz（下扫），更像刀锋破空
                float freq = 1800f - 1200f * t;
                float noise = (UnityEngine.Random.value * 2f - 1f) * 0.4f;
                data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) + noise) * env * 0.4f;
            }
            return MakeClip("melee", data);
        }

        // 爆炸：低频轰鸣 + 噪声，长衰减（0.55s），与枪声的 0.09s 短脉冲明显区分
        private AudioClip BuildExplosionClip()
        {
            const float dur = 0.55f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                // 低频从 90Hz 扫到 40Hz（冲击波扩散感），叠噪声
                float freq = 90f - 50f * t;
                float env = Mathf.Exp(-t * 5f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 12f));
                float noise = UnityEngine.Random.value * 2f - 1f;
                data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.7f + noise * 0.5f) * env * 0.7f;
            }
            return MakeClip("explosion", data);
        }

        // 拾取：短促上行两音（C6→G6），"叮咚"感，与命中音的单声滴声区分
        private AudioClip BuildPickupClip()
        {
            const float dur = 0.20f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            int half = n / 2;
            float[] freqs = { 1046.5f, 1568f };
            var data = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                for (int i = 0; i < half; i++)
                {
                    float t = i / (float)half;
                    float env = Mathf.Sin(Mathf.PI * t);
                    data[k * half + i] = Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * env * 0.35f;
                }
            }
            return MakeClip("pickup", data);
        }

        // 烟雾弹起雾：带通感的"嗤"声（噪声 + 缓慢衰减），与爆炸的轰鸣区分
        private AudioClip BuildSmokePopClip()
        {
            const float dur = 0.35f;
            int n = Mathf.FloorToInt(dur * SampleRate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Sin(Mathf.PI * t) * Mathf.Exp(-t * 2.5f);
                // 1500Hz 附近的噪声（气流的嘶声），加一点低频托底
                float noise = UnityEngine.Random.value * 2f - 1f;
                data[i] = (noise * 0.5f + Mathf.Sin(2f * Mathf.PI * 1500f * t) * 0.25f) * env * 0.5f;
            }
            return MakeClip("smokepop", data);
        }

        private static AudioClip MakeClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (_shootClip != null) Destroy(_shootClip);
            if (_hitClip != null) Destroy(_hitClip);
            if (_resultClip != null) Destroy(_resultClip);
            if (_reloadClip != null) Destroy(_reloadClip);
            if (_meleeClip != null) Destroy(_meleeClip);
            if (_explosionClip != null) Destroy(_explosionClip);
            if (_pickupClip != null) Destroy(_pickupClip);
            if (_smokePopClip != null) Destroy(_smokePopClip);
        }
    }
}
