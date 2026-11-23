using UnityEngine;

namespace FPS_Training.Training.Environment
{
    /// <summary>
    /// 复合形态几何拼装（楼梯/窗墙/夹缝/弹坑）。
    /// 由 SceneProp 主文件 Configure 在复合形态下调用。
    /// </summary>
    public partial class SceneProp
    {
        /// <summary>
        /// 复合形态拼装入口：把父节点 localScale 当 (宽, 高, 深) 后归一到 1，
        /// 之后所有子件都用真实米数摆放（原点 = 地面）。
        /// </summary>
        private void BuildComposite(PropKind kind)
        {
            var size = transform.localScale;
            transform.localScale = Vector3.one;
            switch (kind)
            {
                case PropKind.Stairs: BuildStairs(size); break;
                case PropKind.Window: BuildWindowWall(size); break;
                case PropKind.Crevice: BuildCrevice(size); break;
                case PropKind.Crater: BuildCrater(size); break;
            }
        }

        /// <summary>造一块带 BoxCollider、属 Environment 层（能挡子弹/可站立）的子件方块。</summary>
        private GameObject ChildBox(string name, Vector3 localCenter, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localCenter;
            go.transform.localScale = size;
            var env = LayerMask.NameToLayer("Environment");
            if (env >= 0) go.layer = env;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.material.color = color;
            return go;
        }

        /// <summary>楼梯：局部 +Z 为上行方向；每级 0.25m（低于 CharacterController 的 stepOffset 0.3，可直接走上去）。</summary>
        private void BuildStairs(Vector3 size)
        {
            float wanted = 0.25f;
            int steps = Mathf.Max(3, Mathf.RoundToInt(size.y / wanted));
            float stepH = size.y / steps;
            float stepD = size.z / steps;
            var col = new Color(0.58f, 0.58f, 0.62f);
            for (int i = 0; i < steps; i++)
            {
                ChildBox($"Step{i}", new Vector3(0f, stepH * (i + 0.5f), stepD * (i + 0.5f)),
                    new Vector3(size.x, stepH, stepD), col);
            }
        }

        /// <summary>窗墙：上下窗楣/窗台 + 左右墙垛围出真实窗洞（子弹可穿窗洞，窗台可借力）。</summary>
        private void BuildWindowWall(Vector3 size)
        {
            float w = size.x, h = size.y, d = size.z;
            float sill = Mathf.Clamp(h * 0.35f, 0.5f, 1.0f);      // 窗台高
            float openH = Mathf.Clamp(h * 0.40f, 0.6f, 1.1f);     // 窗洞高
            if (sill + openH > h - 0.2f) openH = Mathf.Max(0.4f, h - sill - 0.2f);
            float lintel = Mathf.Max(0.15f, h - sill - openH);    // 窗楣
            float openW = w * 0.6f;
            float postW = Mathf.Max(0.2f, (w - openW) * 0.5f);
            var col = new Color(0.52f, 0.52f, 0.56f);
            ChildBox("Sill", new Vector3(0f, sill * 0.5f, 0f), new Vector3(w, sill, d), col);
            ChildBox("Lintel", new Vector3(0f, h - lintel * 0.5f, 0f), new Vector3(w, lintel, d), col);
            float postY = sill + openH * 0.5f;
            ChildBox("PostL", new Vector3(-(openW * 0.5f + postW * 0.5f), postY, 0f), new Vector3(postW, openH, d), col);
            ChildBox("PostR", new Vector3(+(openW * 0.5f + postW * 0.5f), postY, 0f), new Vector3(postW, openH, d), col);
        }

        /// <summary>夹缝：两道平行墙留出可侧身穿行、也可透缝射击的窄缝。</summary>
        private void BuildCrevice(Vector3 size)
        {
            float gap = Mathf.Clamp(size.x * 0.35f, 1.0f, 1.6f);
            float t = Mathf.Max(0.35f, (size.x - gap) * 0.5f);
            var col = new Color(0.46f, 0.47f, 0.50f);
            ChildBox("CreviceL", new Vector3(-(gap * 0.5f + t * 0.5f), size.y * 0.5f, 0f), new Vector3(t, size.y, size.z), col);
            ChildBox("CreviceR", new Vector3(+(gap * 0.5f + t * 0.5f), size.y * 0.5f, 0f), new Vector3(t, size.y, size.z), col);
        }

        /// <summary>弹坑/洼地：四面围堰（南面留一道 1.6m 缺口供进出）+ 深色坑底（视觉凹陷）。</summary>
        private void BuildCrater(Vector3 size)
        {
            float w = size.x, d = size.z, bermH = Mathf.Clamp(size.y, 0.4f, 1.2f);
            const float t = 0.8f;
            var col = new Color(0.42f, 0.36f, 0.28f);
            ChildBox("BermN", new Vector3(0f, bermH * 0.5f, d * 0.5f - t * 0.5f), new Vector3(w, bermH, t), col);
            ChildBox("BermW", new Vector3(-w * 0.5f + t * 0.5f, bermH * 0.5f, 0f), new Vector3(t, bermH, d), col);
            ChildBox("BermE", new Vector3(+w * 0.5f - t * 0.5f, bermH * 0.5f, 0f), new Vector3(t, bermH, d), col);
            // 南面留缺口
            float segW = (w - 1.6f) * 0.5f;
            if (segW > 0.3f)
            {
                ChildBox("BermS_L", new Vector3(-(0.8f + segW * 0.5f), bermH * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(segW, bermH, t), col);
                ChildBox("BermS_R", new Vector3(+(0.8f + segW * 0.5f), bermH * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(segW, bermH, t), col);
            }
            else
            {
                ChildBox("BermS", new Vector3(0f, bermH * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(w, bermH, t), col);
            }

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "CraterFloor";
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            floor.transform.localScale = new Vector3(w * 0.95f, 0.02f, d * 0.95f);
            var fr = floor.GetComponent<Renderer>();
            if (fr != null) fr.material.color = new Color(0.06f, 0.06f, 0.08f);
            Destroy(floor.GetComponent<Collider>());
        }
    }
}
