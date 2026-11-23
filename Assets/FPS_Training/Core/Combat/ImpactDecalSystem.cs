using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 子弹命中点视觉反馈：玩家打到墙壁/障碍物/地面（非靶体）时，在落点贴一个深色小斑点，
    /// 持续 5 秒后自动消失；用户可直观看到子弹的落点。
    ///
    /// 2026-10-12 新增（计划 6.4-3）：
    ///   - 此前 OnShotFired 只画枪口→命中点的一道曳光，命中点本身无视觉残留；
    ///   - 玩家很难"复盘刚才那一发打到了哪"，特别是扫射时；
    ///   - 现在在每次非靶体命中（Cast 命中 Environment 层/意外层 → WasBlocked=true）的落点
    ///     生成一个 0.12m 直径的深色小球，朝向表面法线偏移 0.005m 防 z-fighting，
    ///     5 秒后自动回收进对象池。靶体命中（IsHit=true）不贴点——靶倒下/变红本身就是反馈。
    ///
    /// 设计要点：
    ///   - 用 Sphere 而非 Quad：任何角度都可见，不存在"侧着看变一条线"的退化情形；
    ///   - Sprites/Default 着色器（与 EnemyTracer 一致），IL2CPP 裁剪后回退到 Hidden/Internal-Colored；
    ///   - 对象池 + 单例 Update 回收：5 秒寿命期间即使不再开火也能正确消失（不像 EnemyTracer 静态类
    ///     依赖下次 Draw 调用才回收）。
    /// </summary>
    public class ImpactDecalSystem : MonoBehaviour, IImpactDecalSystem
    {
        // 默认 5 秒自动消失（用户要求"5 秒修复"——即寿命到期后淡出回收）
        public const float LifeSeconds = 5.0f;
        // 斑点直径 0.12m（≈半个拳头大小，远处仍可见、近处不遮视野）
        public const float Diameter = 0.12f;
        // 2026-10-16 近处弹痕透视过大（世界尺寸恒定 0.12m，屏幕观感 ∝ 1/距离，贴脚命中显得巨大）：
        // 命中距离小于该值时按 距离/该值 等比缩小直径，使屏幕观感恒定≈该距离处的大小；
        // 该距离及以外完全保持原尺寸（"远处的可以，只调近处"）。按截图远处印痕 ≈4m 取值。
        public const float NearConstantSizeDistance = 4f;
        // 缩小下限：仅在贴脸（<0.1m）命中时触发，防 scale 退化为 0 导致不可见/警告
        public const float MinDecalDiameter = 0.01f;
        // 沿法线偏移 0.005m 防 z-fighting（避免斑点与墙面闪烁）
        public const float NormalOffset = 0.005f;
        // 末段 1 秒 alpha 淡出（视觉上"渐隐"而非"突然消失"）
        public const float FadeOutSeconds = 1.0f;
        // 匕首划痕默认长度 0.5m（沿挥砍方向延伸）、宽度 0.04m（细长三角形，远看像刀锋切痕）
        public const float SlashLength = 0.5f;
        public const float SlashWidth = 0.04f;
        // 2026-10-12 划痕寿命：远短于弹孔/刺点（5s）——用户要求"划的速度快一点"，
        // 0.3s 内闪一下就消失（0.1s 画过去 + 0.2s 淡出），不在墙上拖出长尾巴。
        public const float SlashLifeSeconds = 0.3f;
        public const float SlashFadeOutSeconds = 0.2f;
        // 2026-10-12 划痕"画过去"动画时长：三角形 mesh 从 0 长（只有底边）→ 完整 length，
        // 视觉上"笔从起点画到终点"而非"贴一张纸片"。0.1s 画完（用户原话"划的速度快一点"
        // → 改为原来的 1/3）+ 0.2s 淡出 = 0.3s 寿命。
        public const float SlashDrawDuration = 0.1f;
        // 2026-10-12 空中刀痕（挥空反馈）：用户选 C 方案——挥空也要有视觉反馈。
        // 在视线末端画一道淡色细线，0.2s 内线性淡出（全程淡出，闪一下就没了）。
        // 区别于命中划痕：颜色更淡（白灰半透明）、更短（0.35m）、寿命更短（0.2s）。
        public const float AirSlashLifeSeconds = 0.2f;
        public const float AirSlashLength = 0.35f;

        // 默认深色（接近黑）——模拟"弹孔"。不是纯黑（会与场景暗部混淆），是 0.08 RGB 的炭黑
        private static readonly Color DecalColor = new Color(0.08f, 0.08f, 0.08f, 0.95f);
        // 划痕色：灰色（刀锋划过表面留下的浅刮痕），区别于弹孔深色。2026-10-12 调整：
        //   旧值白米色 (0.95,0.92,0.85) 在天空/浅墙背景下太跳，看起来像"贴了张白纸条"，不像刀痕。
        //   改中灰 (0.4,0.4,0.4) 后与"刀刮过的灰白金属/灰泥表面"颜色一致，更像"刃口刮出的金属痕"。
        private static readonly Color SlashColor = new Color(0.4f, 0.4f, 0.4f, 0.95f);
        // 刺点色：纯黑（匕首"刺"动作的视觉）。比弹孔（炭黑 0.08）更黑、更小（直径 0.05m），
        // 视觉上是"尖刀捅入表面留下的小黑点"，与弹孔、划痕形成三类痕迹的三种视觉差异。
        private static readonly Color StabColor = new Color(0f, 0f, 0f, 0.95f);
        // 空中刀痕色：淡白灰半透明——"刀锋掠过空气"的虚痕，比命中划痕（灰 0.4）明显更淡，
        // 让玩家一眼分清"砍中了"（实体灰痕）和"挥空了"（虚淡白痕）。
        private static readonly Color AirSlashColor = new Color(0.85f, 0.85f, 0.85f, 0.45f);
        // 刺点直径 0.05m（比弹孔 0.12m 更小），"扁"——小到从远处看就是一个"黑点"
        public const float StabDiameter = 0.05f;

        // 共享 mesh：3 顶点 1 面的"细长三角形"（底边在 z=0，顶点在 z=+1；之后用 localScale 控制长宽）。
        // 单例避免每次 CreateSlash 重新分配——划痕池里的所有 GameObject 共用同一份几何。
        private static Mesh _slashMesh;

        private readonly List<DecalEntry> _active = new List<DecalEntry>();
        private readonly Queue<GameObject> _pool = new Queue<GameObject>();
        private readonly Queue<GameObject> _slashPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _stabPool = new Queue<GameObject>();
        private readonly Queue<GameObject> _airSlashPool = new Queue<GameObject>();
        private Material _decalMat;
        private Material _slashMat;
        private Material _stabMat;
        private Material _airSlashMat;
        private bool _initialized;

        private void Awake() => EnsureInitialized();

        /// <summary>
        /// 幂等初始化（与 TracerSystem 一致的原因：EditMode 命令行自检下 Awake 不会自动执行）。
        /// </summary>
        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            // 共享一份材质（与 EnemyTracer 同模式）：IL2CPP 裁剪 Sprites/Default 后回退到 Internal-Colored
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
            if (shader != null)
            {
                _decalMat = new Material(shader) { color = DecalColor };
                _slashMat = new Material(shader) { color = SlashColor };
                _stabMat = new Material(shader) { color = StabColor };
                _airSlashMat = new Material(shader) { color = AirSlashColor };
            }
        }

        /// <summary>
        /// 在指定落点贴一个斑点，5 秒后自动消失。
        /// 跳过退化情形：法线为 0、距离异常（>200m 即视为落空）。
        /// </summary>
        public void Show(Vector3 hitPoint, Vector3 hitNormal, float hitDistance)
        {
            EnsureInitialized();
            // 落空点（500m 外无碰撞体）或法线无效（射线未击中任何表面）→ 不贴
            if (hitDistance > 200f) return;
            if (hitNormal.sqrMagnitude < 0.0001f) return;

            var go = _pool.Count > 0 ? _pool.Dequeue() : CreateDecal();
            // 近处按命中距离等比缩小（池化复用 scale 会残留上次值，必须每次显式还原）：
            // 4m 内 diameter = 0.12 × 距离/4，屏幕观感与 4m 处一致；4m 外 = 0.12m 原尺寸
            var size = Mathf.Max(MinDecalDiameter, Diameter * Mathf.Min(1f, hitDistance / NearConstantSizeDistance));
            go.transform.localScale = Vector3.one * size;
            // 沿法线偏移 0.005m：避免 z-fighting（斑点贴着墙面时与墙像素级竞争深度）
            go.transform.position = hitPoint + hitNormal.normalized * NormalOffset;
            go.transform.rotation = Quaternion.LookRotation(hitNormal);
            go.SetActive(true);
            // 显式还原 alpha（池里可能残留淡出过的旧值）
            SetDecalAlpha(go, 1f, BaseAlphaFor(DecalKind.Dot));
            _active.Add(new DecalEntry { Go = go, ExpireTime = UnityEngine.Time.time + LifeSeconds, Kind = DecalKind.Dot });
        }

        /// <summary>
        /// 在指定落点沿挥砍方向画一条细长三角形划痕（"刀锋切痕"），5 秒后自动消失。
        /// 跳过退化情形：法线为 0、挥砍方向为 0、挥砍方向与法线平行（无法投影到切平面）。
        /// 视觉上 hitPoint 是三角形"底边"（刀刃入切点），三角形顶点沿挥砍方向延伸 <paramref name="length"/> 米。
        /// 形状：等腰三角形（底边宽 width，顶点在 length 远端），法线朝表面外（hitNormal）。
        /// </summary>
        public void ShowSlash(Vector3 hitPoint, Vector3 hitNormal, Vector3 slashDir, float length = SlashLength, float width = SlashWidth)
        {
            EnsureInitialized();
            if (hitNormal.sqrMagnitude < 0.0001f)
            {
                return;
            }
            if (slashDir.sqrMagnitude < 0.0001f)
            {
                return;
            }
            var n = hitNormal.normalized;
            // 把挥砍方向投影到表面切平面（垂直法线）—— 否则一刀从法线方向劈下来
            // 划痕会"穿过"墙（z 方向和法线平行，没有切向分量画不出来）。
            var d = Vector3.ProjectOnPlane(slashDir.normalized, n);
            if (d.sqrMagnitude < 0.0001f)
            {
                return;
            }
            d.Normalize();

            var go = _slashPool.Count > 0 ? _slashPool.Dequeue() : CreateSlash();
            // 让 z+（forward）朝 d：三角形 mesh 的底边在 local z=0，顶点在 local z=+1
            // → world 上底边 = center = hitPoint，顶点 = center + d*length = hitPoint + d*length
            // → 三角形从 hitPoint（底边）向挥砍方向延伸 length 米（顶点），符合"刀刃入切后划出"直觉
            go.transform.rotation = Quaternion.LookRotation(d, n);
            // 2026-10-12 修正：让 hitPoint 落在三角形中心而非底边端点——
            //   底边 = hitPoint - d*length/2（左下，宽）
            //   顶点 = hitPoint + d*length/2（右上，窄）
            // 整条从 hitPoint 一侧延伸到另一侧（"从左下到右上经过 hitPoint"），
            // 符合用户原话"从宽到窄，从左下到右上"——底边起点=左下=宽，顶点终点=右上=窄。
            go.transform.position = hitPoint + n * NormalOffset - d * length * 0.5f;
            // 重新设置宽度/长度（默认池里的 mesh scale = (SlashWidth, 1, SlashLength)）
            // 2026-10-12 动画起点：scale.z = 0.0001f（极小值，Unity 不允许 0）→ Update 按
            // 进度插值到 length，视觉上"笔从起点画到终点"而非"贴一张纸片"
            var s = go.transform.localScale;
            s.x = width;
            s.z = 0.0001f;
            go.transform.localScale = s;
            go.SetActive(true);
            SetDecalAlpha(go, 1f, BaseAlphaFor(DecalKind.Slash));
            // 划痕寿命 SlashLifeSeconds=0.5s（远短于弹孔/刺点的 5s）——用户要求"划的速度快一点"
            // 动画字段：DrawStartTime=现在、SlashLength=最终长度、SlashWidth=最终宽度
            // → Update 按 (now - DrawStartTime)/SlashDrawDuration 算 progress 插值 scale.z
            _active.Add(new DecalEntry
            {
                Go = go,
                ExpireTime = UnityEngine.Time.time + SlashLifeSeconds,
                Kind = DecalKind.Slash,
                DrawStartTime = UnityEngine.Time.time,
                SlashLength = length,
                SlashWidth = width
            });
        }

        private GameObject CreateDecal()
        {
            // 用 Sphere 而非 Quad：任何视角都可见，避免"侧着看斑点变细线"的退化
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BulletImpactDecal";
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * Diameter;
            // 删碰撞体——斑点只是视觉，不需要物理交互
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            // 材质：Unlit/Color-like（不参与光照、永远深色，避免被场景光照成浅灰不可见）
            var rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                var mat = _decalMat != null ? _decalMat : rend.material;
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }
            go.SetActive(false);
            return go;
        }

        /// <summary>
        /// 在指定落点贴一个扁黑点（5 秒寿命 + 末段 1 秒淡出）。用于匕首"刺"动作视觉（段 3 重击）：
        /// 视觉上是一个小直径、纯黑的"小刺点"，与划痕（细长三角形）、弹孔（炭黑 0.12m）形成三类痕迹的差异。
        /// 跳过退化情形：法线为 0。
        /// </summary>
        public void ShowStab(Vector3 hitPoint, Vector3 hitNormal)
        {
            EnsureInitialized();
            if (hitNormal.sqrMagnitude < 0.0001f)
            {
                return;
            }

            var go = _stabPool.Count > 0 ? _stabPool.Dequeue() : CreateStab();
            // 沿法线偏移 0.005m：避免 z-fighting（刺点贴着墙面时与墙像素级竞争深度）
            go.transform.position = hitPoint + hitNormal.normalized * NormalOffset;
            go.transform.rotation = Quaternion.LookRotation(hitNormal);
            // 强制覆盖 scale：池里残留的可能是任意 StabDiameter 倍数（外部不会调，但保险）
            go.transform.localScale = Vector3.one * StabDiameter;
            go.SetActive(true);
            SetDecalAlpha(go, 1f, BaseAlphaFor(DecalKind.Stab));
            _active.Add(new DecalEntry { Go = go, ExpireTime = UnityEngine.Time.time + LifeSeconds, Kind = DecalKind.Stab });
        }

        /// <summary>
        /// 2026-10-12 挥空反馈（用户选 C 方案）：在视线末端画一道淡色细线（"空中刀痕"），
        /// <see cref="AirSlashLifeSeconds"/> 秒内线性淡出。挥空（准星 2.5m 内无物体）时也
        /// 让玩家"每一刀都有东西看"，消除"点了没反应"的手感问题。
        /// 与命中划痕的差异：颜色淡白灰半透明（命中=灰色实体痕）、长度 0.35m（命中=0.5m）、
        /// 寿命 0.2s（命中=0.3s）——一眼分清"砍中了"和"挥空了"。
        /// 空中无表面：以 <paramref name="viewDir"/>（视线方向）为伪法线，刀痕平面正对玩家永远可见。
        /// </summary>
        /// <param name="point">刀痕中心（通常 = 相机位置 + 视线 × 近战范围）。</param>
        /// <param name="viewDir">视线方向（伪法线，让刀痕面片正对玩家）。</param>
        /// <param name="slashDir">含 up 分量的挥砍方向（决定刀痕斜向）。</param>
        public void ShowAirSlash(Vector3 point, Vector3 viewDir, Vector3 slashDir)
        {
            EnsureInitialized();
            if (slashDir.sqrMagnitude < 0.0001f)
            {
                return;
            }
            var n = viewDir.sqrMagnitude > 0.0001f ? viewDir.normalized : Vector3.forward;
            // 投影到垂直视线的平面（伪切平面）：刀痕斜向仍按挥砍方向，但整面正对玩家
            var d = Vector3.ProjectOnPlane(slashDir.normalized, n);
            if (d.sqrMagnitude < 0.0001f)
            {
                return;
            }
            d.Normalize();

            var go = _airSlashPool.Count > 0 ? _airSlashPool.Dequeue() : CreateAirSlash();
            float length = AirSlashLength;
            // 与 ShowSlash 相同的中心式：point 在刀痕中心（底边=point-d*len/2 宽端、顶点=point+d*len/2 尖端）
            go.transform.rotation = Quaternion.LookRotation(d, n);
            go.transform.position = point - d * length * 0.5f;
            var s = go.transform.localScale;
            s.x = SlashWidth;
            s.z = length;
            go.transform.localScale = s;
            go.SetActive(true);
            SetDecalAlpha(go, 1f, BaseAlphaFor(DecalKind.AirSlash));
            // 空中刀痕无"画过去"动画：闪现即峰值，之后 Update 全程线性淡出
            _active.Add(new DecalEntry { Go = go, ExpireTime = UnityEngine.Time.time + AirSlashLifeSeconds, Kind = DecalKind.AirSlash });
        }

        private GameObject CreateAirSlash()
        {
            // 与 CreateSlash 共享同一份三角形 mesh（底边 z=0、顶点 z=+1），
            // 仅材质不同（淡白灰半透明 vs 命中划痕的灰色）
            var go = new GameObject("AirSlash");
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(SlashWidth, 1f, AirSlashLength);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = GetSlashMesh();
            var rend = go.AddComponent<MeshRenderer>();
            if (rend != null)
            {
                var mat = _airSlashMat != null ? _airSlashMat : rend.material;
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }
            go.SetActive(false);
            return go;
        }

        private GameObject CreateStab()
        {
            // 扁黑点用 Sphere 而非 Quad：任何角度都可见，避免"侧着看变细线"的退化。
            // 直径 StabDiameter=0.05m（比弹孔 0.12m 更小），纯黑（0,0,0）。
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "MeleeStab";
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * StabDiameter;
            // 删碰撞体——刺点只是视觉
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            // 材质：纯黑，区别于弹孔炭黑 + 划痕灰色
            var rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                var mat = _stabMat != null ? _stabMat : rend.material;
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }
            go.SetActive(false);
            return go;
        }

        private GameObject CreateSlash()
        {
            // 细长三角形（"刀锋切痕"）：3 顶点 1 面，底边宽 1（×localScale.x=SlashWidth）、
            // 顶点在 z=+1 远处（×localScale.z=SlashLength），法线朝 +y（表面外）。
            // 用 GameObject + MeshFilter + MeshRenderer 自定义：Quad 是矩形 4 顶点，达不到"前尖后宽"
            // （或"中间宽两头尖"）的刀痕视觉；Cube 是 6 面立方体，更不像。mesh 共享给所有划痕实例。
            var go = new GameObject("MeleeSlash");
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(SlashWidth, 1f, SlashLength);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = GetSlashMesh();
            var rend = go.AddComponent<MeshRenderer>();
            // 材质：与弹孔共用 shader 但用灰色（区别"打过的弹孔"和"刀砍的刮痕"）
            if (rend != null)
            {
                var mat = _slashMat != null ? _slashMat : rend.material;
                rend.material = mat;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }
            go.SetActive(false);
            return go;
        }

        /// <summary>共享的 3 顶点三角形 mesh：底边在 z=0（宽 1）、顶点在 z=+1；法线 +y。
        /// 长度/宽度由使用方的 localScale 控制，避免为每个划痕 new 一份 mesh。</summary>
        private static Mesh GetSlashMesh()
        {
            if (_slashMesh != null) return _slashMesh;
            var m = new Mesh { name = "SlashMesh" };
            m.vertices = new Vector3[]
            {
                new Vector3(-0.5f, 0f, 0f),    // 0 底边左
                new Vector3(+0.5f, 0f, 0f),    // 1 底边右
                new Vector3( 0f,   0f, 1f),    // 2 顶点（沿 +z 方向）
            };
            m.triangles = new int[] { 0, 1, 2 };   // 顺时针 → 法线朝 +y
            m.RecalculateNormals();
            m.RecalculateBounds();
            _slashMesh = m;
            return _slashMesh;
        }

        private void Update()
        {
            if (!_initialized) return;   // EditMode 未开过火：无需推进
            var now = UnityEngine.Time.time;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var e = _active[i];
                if (e.Go == null) { _active.RemoveAt(i); continue; }
                float remaining = e.ExpireTime - now;
                if (remaining <= 0f)
                {
                    e.Go.SetActive(false);
                    // 按 kind 分流入池：Dot→_pool（Sphere）、Slash→_slashPool（mesh 三角形）、
                    // Stab→_stabPool（Sphere 0.05m+纯黑），不同形状/材质不能混。
                    switch (e.Kind)
                    {
                        case DecalKind.Slash:    _slashPool.Enqueue(e.Go);    break;
                        case DecalKind.Stab:     _stabPool.Enqueue(e.Go);     break;
                        case DecalKind.AirSlash: _airSlashPool.Enqueue(e.Go); break;
                        default:                 _pool.Enqueue(e.Go);         break;
                    }
                    _active.RemoveAt(i);
                }
                else if (e.Kind == DecalKind.Slash)
                {
                    // 划痕分两段：
                    //   1) DrawStartTime ~ DrawStartTime+SlashDrawDuration（0.3s）——"画过去"动画：
                    //      localScale.z 从 0.0001f 插值到 SlashLength（三角形从底边一端长到完整），
                    //      视觉上"笔从起点画到终点"而非"贴一张纸片"
                    //   2) 之后到 ExpireTime 末段 SlashFadeOutSeconds=0.2s 淡出
                    float drawT = (now - e.DrawStartTime) / SlashDrawDuration;
                    if (drawT < 1f)
                    {
                        float progress = Mathf.Clamp01(drawT);
                        var s = e.Go.transform.localScale;
                        s.x = e.SlashWidth;
                        s.z = e.SlashLength * progress;
                        e.Go.transform.localScale = s;
                        SetDecalAlpha(e.Go, 1f, BaseAlphaFor(e.Kind));
                    }
                    else if (remaining < SlashFadeOutSeconds)
                    {
                        var s = e.Go.transform.localScale;
                        s.x = e.SlashWidth;
                        s.z = e.SlashLength;
                        e.Go.transform.localScale = s;
                        SetDecalAlpha(e.Go, remaining / SlashFadeOutSeconds, BaseAlphaFor(e.Kind));
                    }
                }
                else if (e.Kind == DecalKind.AirSlash)
                {
                    // 空中刀痕：无"画过去"动画，闪现即峰值，之后按剩余寿命全程线性淡出
                    // （alpha = remaining / AirSlashLifeSeconds，0.2s 内 1→0）
                    SetDecalAlpha(e.Go, remaining / AirSlashLifeSeconds, BaseAlphaFor(e.Kind));
                }
                else if (remaining < FadeOutSeconds)
                {
                    // 弹孔/刺点末段 1s 线性淡出（alpha: 1 → 0）
                    SetDecalAlpha(e.Go, remaining / FadeOutSeconds, BaseAlphaFor(e.Kind));
                }
            }
        }

        /// <summary>各类痕迹的"满不透明"基准 alpha（淡出时按剩余寿命乘以本值）。</summary>
        private static float BaseAlphaFor(DecalKind kind)
        {
            switch (kind)
            {
                case DecalKind.Slash: return SlashColor.a;
                case DecalKind.AirSlash: return AirSlashColor.a;
                case DecalKind.Stab: return StabColor.a;
                default: return DecalColor.a;
            }
        }

        // X4（2026-10-21）：PropertyBlock 复用实例与 _Color 的属性 id（避免每次字符串查表）
        private static MaterialPropertyBlock _decalBlock;
        private static readonly int _colorId = Shader.PropertyToID("_Color");

        private static void SetDecalAlpha(GameObject go, float alpha, float baseAlpha)
        {
            var rend = go.GetComponent<Renderer>();
            if (rend == null) return;
            // 注意：直接读 rend.material.color 会触发材质实例化（性能成本），
            // 但池里是同一材质引用，第二次以后会复用；斑点数量小（每发至多 1 个），
            // 实际开销可忽略。
            // 2026-10-14 修复：旧实现恒用 DecalColor.a(0.95) 作为基准，把空中刀痕
            // AirSlashColor 设计的 0.45 覆盖成近乎不透明 —— "挥空"和"砍中"看起来一样实，
            // 玩家分不清自己到底有没有砍到。现在按类型取基准 alpha。
            // X4（2026-10-21）：改用 MaterialPropertyBlock。读写 rend.material 会实例化一份
            // 材质克隆（每个斑点一份，且回收时从不 Destroy —— 长局持续泄漏）；
            // PropertyBlock 直接覆盖渲染参数：零克隆、零泄漏，也不污染共享材质。
            var c = rend.sharedMaterial != null ? rend.sharedMaterial.color : Color.white;
            c.a = baseAlpha * Mathf.Clamp01(alpha);
            if (_decalBlock == null) _decalBlock = new MaterialPropertyBlock();
            rend.GetPropertyBlock(_decalBlock);
            _decalBlock.SetColor(_colorId, c);
            rend.SetPropertyBlock(_decalBlock);
        }

        private enum DecalKind { Dot, Slash, Stab, AirSlash }
        private class DecalEntry
        {
            public GameObject Go;
            public float ExpireTime;
            public DecalKind Kind;   // 回收时分流：Dot→_pool / Slash→_slashPool / Stab→_stabPool
            // 划痕"画过去"动画用：DrawStartTime = 划痕创建时间（Time.time），
            // SlashLength/SlashWidth = 完整尺寸。Update 划痕分支按 (now - DrawStartTime)/SlashDrawDuration
            // 算 progress，把 localScale.z 从 0 插值到 SlashLength——"笔从起点画到终点"。
            public float DrawStartTime;
            public float SlashLength;
            public float SlashWidth;
        }
    }
}
