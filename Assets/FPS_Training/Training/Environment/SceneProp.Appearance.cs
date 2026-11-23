using UnityEngine;

namespace FPS_Training.Training.Environment
{
    /// <summary>
    /// 环境物外观与碰撞体配置（树冠/地坑/山包附加外观、按类型着色/形状调整、碰撞体生成）。
    /// 由 SceneProp 主文件 Configure 在非复合形态下调用，复合形态由 BuildComposite 另走几何拼装。
    /// </summary>
    public partial class SceneProp
    {
        /// <summary>为部分类型附加子物体外观（仅视觉，不影响碰撞/子弹遮挡）。</summary>
        private void BuildVisuals(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.Tree:
                    {
                        // 树冠：绿色球，挂在树干顶部。
                        // 2026-10-12 修复"悬浮绿椭球"：树干是非均匀缩放（如 0.8,3,0.8）的 Cube，
                        // 子件的 localScale/localPosition 会被父 lossyScale 再乘——旧写法 (2.4,2.4,2.4)
                        // 被拉成 1.9×7.2×1.9 的椭球、冠心被抬到 ~9m 高（真机看到的就是一堆悬浮绿椭球）。
                        // 改为按目标世界尺寸反除父缩放，让冠心落在树干顶端上方。
                        var foliage = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        foliage.name = "Foliage";
                        foliage.transform.SetParent(transform, false);
                        var s = transform.lossyScale;
                        // 2026-10-12 修复"树冠与树干脱节（中间是空的）"：Cube 图元本体是 ±0.5，
                        // 树干的"世界顶面"是 s.y * 0.5（旧版错把 trunkTop 写成 s.y → 2.6m 冠球升到 3.52m，
                        // 冠底 2.22m 高于树顶 1.5m，中间隔了 0.72m 空气，俯视明显是"树顶+漂浮绿球"两段）。
                        float trunkTop = Mathf.Max(0.5f, s.y * 0.5f);
                        const float crown = 2.6f;   // 目标世界直径（米）
                        float sy = Mathf.Max(0.0001f, s.y);
                        // 冠心放在"树顶上方 0.4*冠径"位置 → 冠底插入树干 0.1*冠径，保证视觉上完全衔接
                        foliage.transform.localPosition = new Vector3(0f, (trunkTop + crown * 0.4f) / sy, 0f);
                        foliage.transform.localScale = new Vector3(
                            crown / Mathf.Max(0.0001f, s.x), crown / sy, crown / Mathf.Max(0.0001f, s.z));
                        foliage.GetComponent<Renderer>().material.color = new Color(0.2f, 0.5f, 0.22f);
                        // 2026-10-12：树冠保留碰撞体并入 Environment 层 —— 旧版 Destroy(Collider) 让子弹
                        // 直接穿过树冠（用户报"打到树冠没记号"）。保留 SphereCollider + Environment 层后，
                        // 射线在冠面被挡（WasBlocked=true）→ 弹孔斑点贴在树冠上；同时攻击型靶的视线遮挡
                        // 与车辆的 MoveWithCollision 也把树冠当实体，符合直觉。
                        int envL = LayerMask.NameToLayer("Environment");
                        if (envL >= 0) foliage.layer = envL;
                        break;
                    }
                case PropKind.Pit:
                    {
                        // 地坑：深色圆盘凹陷（视觉危险区，无碰撞）。
                        // 同"悬浮绿椭球"病根：localScale 必须反除父缩放，否则圆盘被放大成 16m 宽。
                        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        disc.name = "PitFloor";
                        disc.transform.SetParent(transform, false);
                        var s = transform.lossyScale;
                        float sy = Mathf.Max(0.0001f, s.y);
                        // 圆柱基高 2、基径 1：localScale.x=1 → 世界直径 = 坑宽；世界厚 ≈ 2*0.3*s.y
                        disc.transform.localScale = new Vector3(1f, 0.3f / sy, 1f);
                        disc.transform.localPosition = new Vector3(0f, -0.15f, 0f);
                        disc.GetComponent<Renderer>().material.color = new Color(0.02f, 0.02f, 0.03f);
                        Destroy(disc.GetComponent<Collider>());
                        break;
                    }
                case PropKind.Mound:
                    {
                        // 山包：土丘顶上一小簇草，强化"这是个能踩上去的包"的读图
                        var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        cap.name = "MoundCap";
                        cap.transform.SetParent(transform, false);
                        cap.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                        cap.transform.localScale = new Vector3(0.55f, 0.3f, 0.55f);
                        cap.GetComponent<Renderer>().material.color = new Color(0.30f, 0.45f, 0.22f);
                        Destroy(cap.GetComponent<Collider>());
                        break;
                    }
            }
        }

        /// <summary>按类型调整整体形状：斜坡旋转成坡道（&lt; CharacterController slopeLimit，可行走）。</summary>
        private void ApplyShape(PropKind kind)
        {
            if (kind == PropKind.Slope)
            {
                const float angle = 18f;
                // 叠加摆放朝向：斜坡可能在侧方/后方，直接覆盖旋转会让它横过来
                transform.rotation = _spawnRot * Quaternion.Euler(0f, 0f, angle);
                // 让坡道低边贴近地面：旋转后中心抬高半高，使最低点≈0
                transform.position = new Vector3(transform.position.x, transform.localScale.y * 0.5f, transform.position.z);
            }
        }

        private void EnsureCollider(PropKind kind)
        {
            var col = GetComponent<Collider>();
            if (IsComposite(kind))
            {
                // 复合形态：碰撞由子件承担。图元自带的 BoxCollider 必须失效——
                // 否则父节点这个 1m³ 实心块正好堵住窗洞/夹缝/楼梯坡道/弹坑中央，
                // "窗墙"会变成一堵实心墙，穿窗/透缝射击根本不可能。
                // 2026-10-12 修复：本类带 [RequireComponent(typeof(Collider))]，Unity 拒绝 Destroy
                // 被依赖组件（运行时同样报 "Can't remove BoxCollider because SceneProp depends on it"），
                // 旧 Destroy(col) 实际没删成、父 BoxCollider 仍在 → 实心块照样堵窗。
                // 改为禁用（enabled=false）：disabled collider 不参与射线/物理，效果等同删除且合法。
                if (col != null) col.enabled = false;
                return;
            }
            if (col != null) return;
            switch (kind)
            {
                case PropKind.Horse: gameObject.AddComponent<CapsuleCollider>(); break;
                case PropKind.Rock: gameObject.AddComponent<SphereCollider>(); break;
                case PropKind.Tree:
                    {
                        // 防御性配置（图元 Cube 自带 BoxCollider 时不会走到这里）：
                        // 胶囊默认 (r=0.5,h=2) 会被非均匀缩放拉成 6m 高的"空气墙"（子弹莫名被挡），
                        // 按"世界高 = height × scale.y ≈ 树干高"配置。
                        var cap = gameObject.AddComponent<CapsuleCollider>();
                        cap.radius = 0.5f;
                        cap.height = 1f;
                        break;
                    }
                case PropKind.Mound: gameObject.AddComponent<SphereCollider>(); break;   // 山包：球体，可踩上去
                case PropKind.Pit: break;   // 地坑是视觉危险区，不挂碰撞体（不挡子弹/不挡路）
                case PropKind.Stairs:        // 复合形态：碰撞由子件承担
                case PropKind.Window:
                case PropKind.Crevice:
                case PropKind.Crater: break;
                default: gameObject.AddComponent<BoxCollider>(); break; // Cover/Obstacle/House/Vehicle/Crate/Slope
            }
        }

        private void ApplyLook(PropKind kind)
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            switch (kind)
            {
                case PropKind.Cover: r.material.color = new Color(0.45f, 0.45f, 0.5f); break;
                case PropKind.Obstacle: r.material.color = new Color(0.55f, 0.5f, 0.4f); break;
                case PropKind.House: r.material.color = new Color(0.6f, 0.55f, 0.5f); break;
                case PropKind.Vehicle: r.material.color = new Color(0.3f, 0.4f, 0.6f); break;
                case PropKind.Horse: r.material.color = new Color(0.4f, 0.3f, 0.2f); break;
                case PropKind.Tree: r.material.color = new Color(0.4f, 0.28f, 0.16f); break;   // 树干棕
                case PropKind.Rock: r.material.color = new Color(0.5f, 0.5f, 0.52f); break;       // 石灰岩
                case PropKind.Slope: r.material.color = new Color(0.55f, 0.55f, 0.6f); break;     // 水泥坡
                case PropKind.Pit: r.material.color = new Color(0.08f, 0.08f, 0.1f); break;        // 坑底暗
                case PropKind.Crate: r.material.color = new Color(0.6f, 0.42f, 0.2f); break;       // 木箱
                case PropKind.Mound: r.material.color = new Color(0.42f, 0.38f, 0.26f); break;      // 土丘
            }
        }
    }
}
