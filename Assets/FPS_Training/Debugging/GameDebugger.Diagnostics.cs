using System;
using System.Globalization;
using System.IO;
using FPS_Training.Data;
using UnityEngine;

namespace FPS_Training.Debugging
{
    /// <summary>
    /// GameDebugger 的「运行时诊断取证」部分（T4 大文件拆分，2026-10-21）。
    ///
    /// 从主文件搬出的两块内聚内容（纯搬家，行为不变）：
    ///  · 黑块诊断 F6：屏幕中心射线截面取证（DumpAimCrossSection）+ 材质/路径描述辅助；
    ///  · 黑块自动监听：TickBlackBoxAuto + 截屏存证 + 颜色判定辅助（含 BlackBoxAutoScan 开关字段）。
    ///
    /// 与主文件同属 static partial 类，字段与方法互相可见，调用方无需任何改动。
    /// </summary>
    public static partial class GameDebugger
    {
        /// <summary>
        /// 黑块诊断（F6）：以主相机屏幕中心射线为主轴做"截面取证"——
        /// ① RaycastAll 打印射线命中的全部碰撞体（带 Collider 的色块直接现形）；
        /// ② 遍历所有可见 Renderer，筛"包围盒到射线垂距 < 1m"的逐个打印
        ///    位置/尺寸/shader/材质颜色——纯视觉（无 Collider）的色块从此现形。
        /// 用于定位"视野里出现来历不明的色块"类问题（2026-10-18 倍镜中靶子胸口的纯黑方块）。
        /// 只读场景状态，不修改任何对象。
        /// </summary>
        private static void DumpAimCrossSection()
        {
            Section(">>> 黑块诊断 (F6)：屏幕中心射线截面 + 附近 Renderer 清单 <<<");
            try
            {
                var cam = Camera.main;
                if (cam == null) { Event("BlackBoxDiag", "无主相机，跳过"); return; }
                var ray = new Ray(cam.transform.position, cam.transform.forward);
                Event("BlackBoxDiag", $"camPos={ray.origin:F3} camFwd={ray.direction:F3} screen={Screen.width}x{Screen.height}");

                var hits = Physics.RaycastAll(ray, 300f, ~0, QueryTriggerInteraction.Collide);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                Event("BlackBoxDiag", $"RaycastAll 命中 {hits.Length} 个（按距离升序）：");
                foreach (var h in hits)
                {
                    var r = h.collider.GetComponentInParent<Renderer>();
                    string mat = DescribeMaterial(r);
                    Event("BlackBoxDiag", $"  hit d={h.distance:F2} {PathOf(h.collider.transform)} layer={LayerMask.LayerToName(h.collider.gameObject.layer)} "
                        + $"scale={h.collider.transform.lossyScale} mat={mat}");
                }

                int listed = 0;
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (r == null || !r.enabled || !r.isVisible) continue;
                    var b = r.bounds;
                    if (b.extents.sqrMagnitude < 1e-10f) continue;
                    // 包围盒中心到射线所在直线的垂距，放宽一个包围盒半径：足够近即视为"挡在准星前"
                    float perp = Vector3.Cross(ray.direction, b.center - ray.origin).magnitude;
                    if (perp > 1f + b.extents.magnitude) continue;
                    float along = Vector3.Dot(b.center - ray.origin, ray.direction);
                    string extra = string.Empty;
                    if (r is LineRenderer lr) extra = $" vcol=({lr.startColor.r:F2},{lr.startColor.g:F2},{lr.startColor.b:F2},{lr.startColor.a:F2}) w=({lr.startWidth:F3})";
                    Event("BlackBoxDiag", $"  rend along={along:F2}m perp={perp:F2}m {PathOf(r.transform)} "
                        + $"layer={LayerMask.LayerToName(r.gameObject.layer)} pos={b.center:F3} size={b.size:F3} "
                        + $"mat={DescribeMaterial(r)}{extra} shadows={r.shadowCastingMode} rcv={r.receiveShadows}");
                    listed++;
                    if (listed >= 40) { Event("BlackBoxDiag", "  ...(超过 40 个截断)"); break; }
                }
                Event("BlackBoxDiag", $"附近可见 Renderer 共 {listed} 个");

                // CanvasRenderer 不继承 Renderer，上面的循环抓不到——世界空间 UGUI 单独枚举
                int ugui = 0;
                foreach (var cr in UnityEngine.Object.FindObjectsByType<CanvasRenderer>(FindObjectsSortMode.None))
                {
                    if (cr == null || !cr.gameObject.activeInHierarchy) continue;
                    if (cr.cull || cr.GetAlpha() <= 0.01f) continue;
                    var rt = cr.GetComponent<RectTransform>();
                    var canvas = cr.GetComponentInParent<Canvas>();
                    Vector3 wp = rt != null ? rt.position : cr.transform.position;
                    float perp = Vector3.Cross(ray.direction, wp - ray.origin).magnitude;
                    if (perp > 2.5f) continue;
                    Vector3 sz = rt != null ? Vector3.Scale(rt.rect.size, rt.lossyScale) : Vector3.zero;
                    var c = cr.GetColor();
                    Event("BlackBoxDiag", $"  ugui perp={perp:F2}m {PathOf(cr.transform)} mode={(canvas != null ? canvas.renderMode.ToString() : "无Canvas")} "
                        + $"pos={wp:F3} size={sz:F3} color=({c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2})");
                    ugui++;
                    if (ugui >= 30) { Event("BlackBoxDiag", "  ...(超过 30 个截断)"); break; }
                }
                Event("BlackBoxDiag", $"射线附近世界空间 UGUI 共 {ugui} 个");
            }
            catch (Exception e)
            {
                Error("BlackBoxDiag", $"黑块诊断异常: {e}");
            }
            Section(">>> 黑块诊断结束 <<<");
            Flush();
        }

        private static string DescribeMaterial(Renderer r)
        {
            if (r == null) return "(null)";
            var shared = r.sharedMaterial;
            if (shared == null) return "(无材质)";
            // 2026-10-19 修复取证盲区：原实现只读 sharedMaterial.color（母材质色）——
            // 靶体受击/染色改的是克隆实例（_mat.color），黑板即使实例色纯黑也会显示白 rgba(1,1,1)。
            // 现同时打印实例色（material 属性；已实例化的 Renderer 返回既有实例，不产生新克隆）与母材质色。
            var sharedC = Color.white;
            try { sharedC = shared.color; } catch { /* 无 color 属性的 shader */ }
            string instDesc;
            try
            {
                var inst = r.material;
                if (inst == null || inst == shared) { instDesc = $"inst=(同母材质 {FmtColor(sharedC)})"; }
                else
                {
                    var ic = Color.white;
                    try { ic = inst.color; } catch { }
                    instDesc = $"inst={inst.shader.name} rgba=({FmtColor(ic)})";
                }
            }
            catch { instDesc = "inst=(读取失败)"; }
            return $"{shared.shader.name} shared=({FmtColor(sharedC)}) {instDesc}";
        }

        private static string FmtColor(Color c) => $"{c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2}";

        private static string PathOf(Transform t)
        {
            var sb = new System.Text.StringBuilder();
            while (t != null) { sb.Insert(0, t.name); sb.Insert(0, '/'); t = t.parent; }
            return sb.ToString();
        }

        /// <summary>每帧收尾（定期 flush，保证崩溃/退出前最多丢 30 行）。</summary>
        private static float _nextBlackBoxScan;
        private static float _lastBlackBoxDump = -999f;
        private static int _targetLayer = -1;

        /// <summary>黑块自动监听开关（排障期常开；F6 手动取证不受此开关影响）。</summary>
        // X4（2026-10-21）：默认关闭。开启时每 0.25s 做一次全场景 FindObjectsByType 扫描，
        // 在训练中是纯粹的每帧抖动来源；需要排查"屏幕黑块"时由 F7/调试面板手动开启。
        public static bool BlackBoxAutoScan = false;

        private static void TickBlackBoxAuto()
        {
            if (!BlackBoxAutoScan) return;
            float now = Time.unscaledTime;
            if (now < _nextBlackBoxScan) return;
            _nextBlackBoxScan = now + 0.25f;
            var cam = Camera.main;
            if (cam == null) return;
            if (_targetLayer < 0) _targetLayer = LayerMask.NameToLayer("Target");
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || !r.isVisible) continue;
                var b = r.bounds;
                if (b.size.x < 0.04f || b.size.x > 4f || b.size.y > 4f) continue;
                var vp = cam.WorldToViewportPoint(b.center);
                if (vp.z <= 0.5f || vp.z > 200f) continue;
                if (vp.x < 0.3f || vp.x > 0.7f || vp.y < 0.3f || vp.y > 0.7f) continue;
                // 两段颜色筛：① sharedMaterial 母色（抓"母材质即黑"的未知物体）；
                // ② Target 层加筛克隆实例色（靶部件全在克隆材质上改色，母色恒白）。
                bool dark = IsSolidBlack(SharedColor(r));
                if (!dark && _targetLayer >= 0 && r.gameObject.layer == _targetLayer)
                    dark = IsSolidBlack(InstColor(r));
                if (!dark) continue;
                if (now - _lastBlackBoxDump < 3f) return;
                _lastBlackBoxDump = now;
                Event("BlackBoxAuto", $"发现疑似纯黑块: {PathOf(r.transform)} size={b.size:F3} mat={DescribeMaterial(r)} vp=({vp.x:F2},{vp.y:F2},{vp.z:F1})");
                var shot = Path.Combine(Application.persistentDataPath,
                    $"blackbox_{DateTime.Now:yyyyMMdd_HHmmss}.raw");
                Event("BlackBoxAuto", "自动截屏存证: " + shot);
                CaptureScreenshotToFile(cam, shot);
                DumpAimCrossSection();
                return;
            }
        }

        /// <summary>
        /// 截屏存证：不走 ScreenCapture.CaptureScreenshot（该项目未启用 Screen Capture 内置模块，
        /// 引用会报 CS1069），改用 targetTexture + ReadPixels 自渲染一帧后写 PNG。
        /// 仅在黑块取证时以 3s 冷却调用，性能开销可忽略。
        /// </summary>
        private static void CaptureScreenshotToFile(Camera cam, string file)
        {
            try
            {
                int w = Screen.width > 0 ? Screen.width : 1280;
                int h = Screen.height > 0 ? Screen.height : 720;
                var rt = RenderTexture.GetTemporary(w, h, 24);
                var prevTarget = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = prevTarget;
                RenderTexture.ReleaseTemporary(rt);
                // 本项目裁掉了 ImageConversionModule（EncodeToPNG 不可用）——写原始 RGB24：
                // 前 8 字节 = (int 宽, int 高) 小端，之后 w*h*3 字节逐行 RGB，可用 PIL/FFmpeg 离线转 PNG
                var pixels = tex.GetRawTextureData();
                var payload = new byte[8 + pixels.Length];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(0, 4), w);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4, 4), h);
                pixels.CopyTo(payload, 8);
                File.WriteAllBytes(file, payload);
                UnityEngine.Object.Destroy(tex);
            }
            catch (Exception e)
            {
                Error("BlackBoxAuto", $"截屏失败（取证继续）: {e.Message}");
            }
        }

        private static bool IsSolidBlack(Color c) => c.r + c.g + c.b <= 0.2f && c.a >= 0.8f;

        private static Color SharedColor(Renderer r)
        {
            var m = r.sharedMaterial;
            if (m == null) return Color.white;
            try { return m.color; } catch { return Color.white; }
        }

        private static Color InstColor(Renderer r)
        {
            try
            {
                var m = r.material;   // 靶部件本就持有克隆材质，此访问不产生新分配
                if (m == null) return Color.white;
                return m.color;
            }
            catch { return Color.white; }
        }
    }
}
