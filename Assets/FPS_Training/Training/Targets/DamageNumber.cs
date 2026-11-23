using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 世界空间飘动的伤害数字：红色负值、向上飘升、随时间淡出。
    /// 因位于世界坐标，本身会随相机远近视距自动缩放（越远字体越小），正好满足"距离越远字越小"。
    /// 由 Target.OnHit 在命中落点生成，自身管理生命周期并朝相机广告牌。
    /// 性能：对象池复用——到期 SetActive(false) 归还池，不再每次命中 new GameObject/Destroy
    /// （高频全自动开火下旧实现产生持续 GC 压力）。
    /// </summary>
    public class DamageNumber : MonoBehaviour
    {
        private const float Duration = 0.9f;
        private const float RiseSpeed = 0.9f;   // 每秒上升的世界单位

        private static readonly Stack<DamageNumber> Pool = new Stack<DamageNumber>();
        private static Camera _sharedCam;   // 共享缓存，避免每个伤害数字都做 Camera.main 标签查找

        private float _life;
        private TextMesh _tm;
        private Camera _cam;

        /// <summary>从池中取（或新建）一个伤害数字并在指定位置显示。</summary>
        public static DamageNumber Spawn(Vector3 worldPos, float damage, Color color)
        {
            var dn = Pool.Count > 0 ? Pool.Pop() : CreateNew();
            dn.transform.position = worldPos + Vector3.up * 0.12f;
            dn.gameObject.SetActive(true);
            dn.Init(damage, color);
            return dn;
        }

        private static DamageNumber CreateNew()
        {
            var go = new GameObject("DamageNumber");
            var dn = go.AddComponent<DamageNumber>();
            dn._tm = go.AddComponent<TextMesh>();
            dn._tm.fontSize = 110;
            dn._tm.characterSize = 0.16f;
            dn._tm.anchor = TextAnchor.MiddleCenter;
            dn._tm.alignment = TextAlignment.Center;
            return dn;
        }

        public void Init(float damage, Color color)
        {
            _life = Duration;
            _tm.text = $"-{Mathf.RoundToInt(damage)}";
            _tm.color = color;
            if (_sharedCam == null || !_sharedCam.isActiveAndEnabled) _sharedCam = Camera.main;
            _cam = _sharedCam;
            // 初始即朝相机，避免首帧可能背对
            if (_cam != null) FaceCamera();
        }

        private void FaceCamera()
        {
            // 与头顶血条一致的广告牌做法：直接拷贝相机朝向。
            // Unity 3D Text 可读面是 -Z，拷贝相机旋转后文本的 -Z 正对相机，文字正向可读
            // （而非 LookRotation 让 +Z 朝相机造成的水平镜像）。
            if (_cam != null) transform.rotation = _cam.transform.rotation;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _life -= dt;
            if (_life <= 0f)
            {
                // 到期归还对象池（禁用期间 Update 不再运行），替代 Destroy
                gameObject.SetActive(false);
                Pool.Push(this);
                return;
            }
            transform.position += Vector3.up * RiseSpeed * dt;
            if (_tm != null)
            {
                var c = _tm.color;
                c.a = Mathf.Clamp01(_life / Duration);
                _tm.color = c;
            }
            if (_cam != null) FaceCamera();
        }
    }
}
