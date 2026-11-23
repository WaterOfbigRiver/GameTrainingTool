using UnityEngine;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 运行期场景基建：地面（带网格贴图）+ 灯光。
    /// 从 GameBootstrap 拆出，使启动器专注于依赖装配（组合根）职责。
    /// </summary>
    public class EnvironmentBuilder
    {
        private readonly Transform _parent;

        public EnvironmentBuilder(Transform parent)
        {
            _parent = parent;
        }

        /// <summary>一次性搭建地面与灯光。</summary>
        public void Build()
        {
            CreateGround();
            CreateLighting();
        }

        /// <summary>
        /// 创建地面 + 网格参照（让 3D 空间有落地感，移动/跳跃才"看得见"；并提供掩体碰撞基准）。
        /// 地面顶面落在 y=0，与 EnvironmentField 摆放掩体的基准一致；放到 Ground 层（不在射击
        /// mask = Target|Environment 内），因此不会挡子弹，也不会被误判为靶/掩体。
        /// </summary>
        private void CreateGround()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Ground";
            go.transform.SetParent(_parent);
            // 加厚到 40（中心 -20）：顶面仍在 y=0，网格贴图与平铺不受影响（x/z 未变）。
            // 原厚度 1 是隐患：角色胶囊一旦因姿态切换短暂扎入地面，Unity 解穿透会选"最近的出口"，
            // 而 1 单位厚的地面其下表面往往更近 —— 角色被向下弹出后永久坠落（"跑到地平线以下"）。
            // 加厚后向下出口不可能更近，任何穿透都只会向上解出。
            go.transform.position = new Vector3(0f, -20f, 0f); // 立方体高 40，中心 -20 → 顶面 y=0
            go.transform.localScale = new Vector3(2000f, 40f, 2000f);

            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer < 0) groundLayer = 0; // 层未定义则退回默认层
            go.layer = groundLayer;

            var rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                var tex = MakeGridTexture();
                rend.material.mainTexture = tex;
                // 2000 单位 / 5 单位一格 = 400 次平铺，形成每 5 单位一条网格线
                rend.material.mainTextureScale = new Vector2(2000f / 5f, 2000f / 5f);
            }
            // 自带 BoxCollider 即可作为角色落地面（比 MeshCollider 更稳，CC 接地可靠）
        }

        /// <summary>运行时补一盏方向光 + 环境光，使 Standard 材质有立体感（原场景无任何灯光，
        /// 物体发灰发平、缺乏深度，加剧"看不清/像浮空"的观感）。</summary>
        private void CreateLighting()
        {
            var lightGo = new GameObject("SunLight");
            lightGo.transform.SetParent(_parent);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
            // 开软阴影：仅近场（100m 内）投影，远处不投影 → 既给玩家脚下深度感，又不引发远距阴影抖动。
            light.shadows = LightShadows.Soft;
            light.shadowBias = 0.03f;
            light.shadowNormalBias = 0.4f;
            light.shadowStrength = 1f;
            QualitySettings.shadowDistance = 100f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.55f);
        }

        /// <summary>运行时生成一张网格贴图（深色底 + 边缘亮线），无需外部资源。
        /// 开 mipmap 链 + 三线性过滤 + 各向异性，并加粗亮线，消除远距摩尔纹闪烁。</summary>
        private static Texture2D MakeGridTexture()
        {
            const int size = 256;
            const int line = 4; // 线宽（像素），加粗以减少远距摩尔纹
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8
            };
            var baseCol = new Color32(38, 42, 50, 255);
            var lineCol = new Color32(96, 130, 165, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, (x < line || y < line) ? lineCol : baseCol);
            tex.Apply(true); // 生成 mipmap 链
            return tex;
        }
    }
}
