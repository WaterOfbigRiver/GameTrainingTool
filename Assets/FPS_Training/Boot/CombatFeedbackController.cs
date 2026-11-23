using System.Collections.Generic;
using FPS_Training.Core.Combat;
using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 开火视觉反馈控制器：命中标记 / 近战刀光的对象池复用 + 每帧回收。
    /// 从 GameBootstrap 拆出，避免高频开火时每发 new GameObject + Destroy 的 GC 抖动，
    /// 也把这块自包含逻辑从 god-object 中独立出来。
    /// </summary>
    public sealed class CombatFeedbackController
    {
        // 命中标记 / 近战刀光对象池：避免高频开火/挥砍时每发 new GameObject + Destroy 的 GC 抖动
        private readonly Queue<GameObject> _hitMarkerPool = new Queue<GameObject>();
        private readonly List<MarkerEntry> _activeMarkers = new List<MarkerEntry>();
        private readonly Queue<GameObject> _slashPool = new Queue<GameObject>();
        private readonly List<MarkerEntry> _activeSlashes = new List<MarkerEntry>();
        private Material _slashMaterial;   // 刀光共享材质（启动时构建一次，避免每挥砍 Shader.Find + new Material）

        private struct MarkerEntry { public GameObject Go; public float Expire; }

        /// <summary>
        /// 射击落点可见反馈：命中目标显示绿色标记，被掩体挡下显示黄色，落空显示灰色。
        /// </summary>
        public void SpawnHitMarker(HitResult hit, Transform cam)
        {
            if (cam == null) return;
            // 落空标记用 HitPoint（Cast 未命中时返回 origin+dir*500，非零，即视线方向远处）；
            // 仅当 HitPoint 为零向量兜底时才沿视线方向取 10m。
            // 注意：Unity 相机视线方向 = cam.forward（2026-10-09 已移除 CameraRig 180° 翻转），
            // 之前落空分支写成沿 cam.forward 反方向，标记生成在玩家身后 → 屏幕上不可见。
            Vector3 pos = hit.HitPoint != Vector3.zero ? hit.HitPoint : cam.position + cam.forward * 10f;
            Color color;
            float size;
            float dur;
            if (hit.IsHit)
            {
                color = hit.HitZone switch
                {
                    BodyPart.Head => new Color(1f, 0.85f, 0.2f),    // 金：爆头
                    BodyPart.Chest => new Color(0.2f, 1f, 0.3f),     // 绿：胸
                    BodyPart.Abdomen => new Color(1f, 0.6f, 0.2f),   // 橙：腹
                    BodyPart.Arm => new Color(0.3f, 0.9f, 1f),       // 青：臂
                    BodyPart.Leg => new Color(0.5f, 0.6f, 1f),       // 蓝：腿
                    _ => new Color(0.2f, 1f, 0.3f)
                };
                size = 0.15f; dur = 0.2f;
            }
            else if (hit.WasBlocked)
            {
                color = new Color(1f, 0.8f, 0.2f); // 被掩体挡下
                size = 0.12f; dur = 0.15f;
            }
            else
            {
                color = new Color(0.6f, 0.6f, 0.6f);
                size = 0.08f; dur = 0.15f;
            }

            GameObject mark = _hitMarkerPool.Count > 0 ? _hitMarkerPool.Dequeue() : CreateHitMarker();
            mark.SetActive(true);
            mark.transform.position = pos;
            mark.transform.localScale = Vector3.one * size;
            var mr = mark.GetComponent<Renderer>();
            if (mr != null && mr.material != null) mr.material.color = color;
            _activeMarkers.Add(new MarkerEntry { Go = mark, Expire = UnityEngine.Time.time + dur });
        }

        private GameObject CreateHitMarker()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var col = go.GetComponent<Collider>();
            if (col != null) col.enabled = false;   // 命中标记不参与碰撞检测，避免干扰射线
            return go;
        }

        /// <summary>
        /// 近战挥砍特效：在相机正前方生成一片快速淡出的"刀光"薄片（青色竖劈带状），
        /// 仅作视觉反馈，无碰撞、0.13s 后自毁。
        /// </summary>
        public void SpawnMeleeSlash(Transform cam)
        {
            SpawnMeleeSlash(cam, cam != null ? cam.forward : Vector3.forward);
        }

        /// <summary>
        /// 方向性刀光：在相机前方生成一片快速淡出的"刀光"薄片，并沿 worldDir（挥砍方向）在屏幕平面内旋转，
        /// 使刀光扫动方向与鼠标滑动方向一致；worldDir=forward 时退化为默认竖劈。
        /// 用于"按住左键 + 八方向滑动"的贴身肉搏。
        /// </summary>
        public void SpawnMeleeSlash(Transform cam, Vector3 worldDir)
        {
            if (cam == null) return;
            // 刀光材质只构建一次（共享），避免每挥砍 Shader.Find + new Material 的运行时开销
            if (_slashMaterial == null)
            {
                var slashShader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
                _slashMaterial = slashShader != null
                    ? new Material(slashShader) { color = new Color(0.55f, 0.95f, 1f, 0.7f) }
                    : null;
            }
            GameObject go = _slashPool.Count > 0 ? _slashPool.Dequeue() : CreateMeleeSlash();
            go.SetActive(true);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && _slashMaterial != null) mr.material = _slashMaterial;
            go.transform.position = cam.position + cam.forward * 1.3f;
            // 薄片默认"竖劈"朝向相机；用挥砍方向在屏幕平面内的夹角做就地旋转，使刀光扫向滑动方向
            float ang = 0f;
            if (worldDir.sqrMagnitude > 1e-6f)
            {
                float dx = Vector3.Dot(worldDir, cam.right);
                float dy = Vector3.Dot(worldDir, cam.up);
                ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            }
            go.transform.rotation = cam.rotation * Quaternion.Euler(0f, 0f, -ang);
            go.transform.localScale = new Vector3(0.45f, 1.4f, 1f);
            _activeSlashes.Add(new MarkerEntry { Go = go, Expire = UnityEngine.Time.time + 0.13f });
        }

        private GameObject CreateMeleeSlash()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "MeleeSlash";
            var c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);   // 避免挡住近战射线/碰撞
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>
        /// 回收过期的命中标记 / 刀光回对象池（每帧调用，避免运行时 Destroy 的 GC 抖动）
        /// </summary>
        public void Recycle()
        {
            for (int i = _activeMarkers.Count - 1; i >= 0; i--)
            {
                if (UnityEngine.Time.time >= _activeMarkers[i].Expire)
                {
                    var go = _activeMarkers[i].Go;
                    go.SetActive(false);
                    _activeMarkers.RemoveAt(i);
                    _hitMarkerPool.Enqueue(go);
                }
            }
            for (int i = _activeSlashes.Count - 1; i >= 0; i--)
            {
                if (UnityEngine.Time.time >= _activeSlashes[i].Expire)
                {
                    var go = _activeSlashes[i].Go;
                    go.SetActive(false);
                    _activeSlashes.RemoveAt(i);
                    _slashPool.Enqueue(go);
                }
            }
        }
    }
}
