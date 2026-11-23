using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 敌人曳光绘制：攻击型靶开火时在「枪口→玩家」之间画一条曳光，让玩家感知"被火力压制"。
    /// 无外部资源依赖。
    /// 性能：LineRenderer 对象池复用 + 着色器/材质全局只创建一次（IL2CPP 裁剪后 Shader.Find
    /// 仍可能返回 null，故结果必须缓存且判空）；到期曳光在后续 Draw 调用时懒回收。
    ///
    /// 2026-10-12 扩展（计划 6.4-2）：加 <see cref="DrawTracer(from, to, color, duration, width)"/>
    /// 支持自定义存活时间和线宽，给"瞄准玩家"的弹道用更长更粗的版本（0.3s / 0.05m），
    /// 给"被掩体挡下/打偏"的指示用更短更细的版本（0.12s / 0.04m）；并按剩余寿命 alpha 淡出，
    /// 避免"突然消失"带来的弹道感断裂。
    /// </summary>
    public static class EnemyTracer
    {
        public const float LifeSeconds = 0.12f;   // 短指示默认
        public const float TracerLifeSeconds = 0.30f;  // 长弹道默认（"假人射向你"那种可见的弹道线）
        public const float TracerWidth = 0.05f;
        public const float IndicatorWidth = 0.04f;

        private static Material _sharedMaterial;
        private static Material SharedMaterial
        {
            get
            {
                if (_sharedMaterial == null)
                {
                    // Sprites/Default 被 UGUI 依赖必然打包；Internal-Colored 为内置兜底
                    var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
                    if (shader != null) _sharedMaterial = new Material(shader);
                }
                return _sharedMaterial;
            }
        }

        private struct TracerEntry
        {
            public LineRenderer Lr;
            public float EndTime;     // 绝对到期时间
            public float Duration;    // 总寿命（用于 alpha 比例）
            public Color Color;       // 原始颜色（alpha 由剩余比例算出）
            public float Width;       // 起/终宽度
        }

        private static readonly Stack<LineRenderer> Pool = new Stack<LineRenderer>();
        private static readonly List<TracerEntry> Active = new List<TracerEntry>();

        /// <summary>短指示版本（被掩体挡下 / 打偏）：0.12s、0.04m 细线。
        /// 保持旧签名以兼容既有 ServiceRegistration 接线。</summary>
        public static void Draw(Vector3 from, Vector3 to, Color color)
        {
            DrawTracer(from, to, color, LifeSeconds, IndicatorWidth);
        }

        /// <summary>弹道线（2026-10-12 新增）：攻击型靶击中玩家的可见弹道，可调寿命/线宽。
        /// 到期前按"剩余寿命/总寿命"线性淡出 alpha，让"飞过来的子弹"有渐隐感而不是突然断掉。</summary>
        public static void DrawTracer(Vector3 from, Vector3 to, Color color, float duration, float width)
        {
            if (from == to) return;
            if (duration <= 0f) duration = LifeSeconds;
            if (width <= 0f) width = IndicatorWidth;
            EnsureTicker();   // 每帧心跳：保证淡出按帧推进、最后一条曳光也能被回收
            float now = Time.time;
            RecycleExpired(now);

            var lr = Pool.Count > 0 ? Pool.Pop() : CreateLineRenderer();
            lr.gameObject.SetActive(true);
            // 用 SetPosition 逐点设置，避免 SetPositions(new[]{from,to}) 每次分配数组
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            Active.Add(new TracerEntry
            {
                Lr = lr,
                EndTime = now + duration,
                Duration = duration,
                Color = color,
                Width = width,
            });
        }

        private static void RecycleExpired(float now)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var e = Active[i];
                if (e.Lr == null) { Active.RemoveAt(i); continue; }
                float remaining = e.EndTime - now;
                if (remaining <= 0f)
                {
                    e.Lr.gameObject.SetActive(false);
                    Pool.Push(e.Lr);
                    Active.RemoveAt(i);
                }
                else
                {
                    // 剩余寿命 / 总寿命 → 线性 alpha 淡出；新打出的仍是 Color 原 alpha。
                    // 同时把 width 也略微收窄（弹道"远去变细"的视觉），仅在剩余比例 < 0.5 时开始收，
                    // 避免首帧过细被误判为"打歪"。
                    float ratio = Mathf.Clamp01(remaining / e.Duration);
                    var c = e.Color;
                    c.a *= ratio;
                    e.Lr.startColor = c;
                    e.Lr.endColor = c;
                    if (ratio < 0.5f)
                    {
                        float w = e.Width * Mathf.Lerp(0.4f, 1f, ratio / 0.5f);
                        e.Lr.startWidth = w;
                        e.Lr.endWidth = w;
                    }
                }
            }
        }

        /// <summary>
        /// 每帧心跳：本类是纯静态类，没有 MonoBehaviour，旧实现里 <c>RecycleExpired</c>
        /// 只在下一次 <c>DrawTracer</c> 时才被调用一次，带来两个玩家可见的问题：
        /// ① 淡出不是按帧推进，而是"下一次开火时一次性跳变"（弹道感断裂）；
        /// ② 最后一条曳光之后再也没人回收，红线以最后的 alpha 永久挂在场景里，
        ///    贯穿结算页与后续新局（要等下一次开火才消失）。
        /// 这里懒建一个隐藏 GameObject 挂载心跳，每帧推进淡出与回收。
        /// </summary>
        private sealed class TracerTicker : MonoBehaviour
        {
            private void Update() => RecycleExpired(Time.time);
        }

        private static TracerTicker _ticker;

        private static void EnsureTicker()
        {
            if (_ticker != null) return;
            var go = new GameObject("EnemyTracerTicker");
            go.hideFlags = HideFlags.HideAndDontSave;   // 不进层级面板、不随场景保存
            Object.DontDestroyOnLoad(go);
            _ticker = go.AddComponent<TracerTicker>();
        }

        private static LineRenderer CreateLineRenderer()
        {
            var go = new GameObject("EnemyTracer");
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.startWidth = IndicatorWidth;
            lr.endWidth = IndicatorWidth;
            var mat = SharedMaterial;
            if (mat != null) lr.material = mat;
            lr.sortingOrder = 999;
            return lr;
        }
    }
}
