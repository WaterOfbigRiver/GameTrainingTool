using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// 第一人称武器视图模型（皮肤换装系统，2026-10-20；细节化拼装，2026-10-22）。
    ///
    /// 挂在相机下的子物体：一把程序化拼装的占位枪模（默认），应用武器皮肤材质。
    /// 枪械皮肤 = 给此模型换材质/贴图（Tier A）或换预制体（Tier B）；default = 程序化占位 + 中性材质。
    ///
    /// 占位枪模由多个基础体拼出细节（2026-10-22）：枪身(Receiver) / 枪管(Barrel) / 枪口环(Muzzle) /
    /// 握把(Grip) / 扳机(Trigger)+护圈(Guard) / 枪托(Stock,长枪) / 弹匣(Mag) / 前后准星(Sight)，
    /// 狙击枪额外带瞄准镜(Scope)。按 WeaponCategory 决定长短与是否含枪托/弹匣/瞄准镜。
    ///
    /// 视觉白名单约束（见《皮肤换装系统设计文档》§9.7）：本组件只换网格/材质，绝不触碰任何判定性字段
    /// （弹道/后坐/散布/部位倍率/命中逻辑/碰撞/移速/血量）。武器手感与判定与皮肤完全解耦。
    /// </summary>
    public class WeaponViewmodel : MonoBehaviour
    {
        private GameObject _root;
        private Renderer _renderer;
        private Material _defaultMat;
        private Material _currentMat;
        /// <summary>当前根物体是否为默认占位拼装（Tier B 皮肤换成预制体后置 false，BuildWeapon 跳过）。</summary>
        private bool _usingPlaceholder = true;

        // 拼装部件使用的共享材质（一次创建，复用；Teardown 时销毁）
        private Material _matBody;
        private Material _matMetal;
        private Material _matGrip;
        private Material _matAccent;

        /// <summary>每个拼装部件：渲染器 + 它的默认材质（皮肤清除后用于还原细节配色）。</summary>
        private class Part { public Renderer r; public Material def; }
        private System.Collections.Generic.List<Part> _parts = new System.Collections.Generic.List<Part>();

        /// <summary>在相机下创建占位枪模容器（仅一次），并拼出默认造型。</summary>
        public void Setup(Transform cam)
        {
            if (_root != null) return;
            _root = new GameObject("WeaponViewmodel");
            _root.transform.SetParent(cam, false);
            _root.transform.localPosition = ItemModelSpec.Weapon.LocalPosition;
            _root.transform.localEulerAngles = ItemModelSpec.Weapon.LocalEuler;
            _root.transform.localScale = Vector3.one;

            _matBody   = MakeMat(new Color(0.20f, 0.20f, 0.24f)); // 枪身：暗枪铁色
            _matMetal  = MakeMat(new Color(0.45f, 0.46f, 0.50f)); // 枪管/准星：亮金属
            _matGrip   = MakeMat(new Color(0.12f, 0.12f, 0.14f)); // 握把/护木：近黑
            _matAccent = MakeMat(new Color(0.85f, 0.72f, 0.18f)); // 准星/枪口环：醒目黄，便于辨认
            _defaultMat = _matBody;
            _currentMat = _defaultMat;
            _usingPlaceholder = true;

            BuildWeapon(WeaponCategory.AssaultRifle); // 默认造型，Equip→SetShape 会立即按真实枪型重建
            var body = _root.transform.Find("Body");
            _renderer = body != null ? body.GetComponent<Renderer>() : _root.GetComponentInChildren<Renderer>();
        }

        public void SetVisible(bool visible)
        {
            if (_root != null) _root.SetActive(visible);
        }

        /// <summary>
        /// 按武器大类重建占位枪模的造型与长短（2026-10-22）：手枪/匕首为短小，长枪类为修长，狙击最长且带镜。
        /// 仅作用于默认占位拼装；若皮肤 Tier B 已换成自定义预制体（<see cref="_usingPlaceholder"/>=false）则跳过。
        /// 纯视觉，不触碰任何判定性字段（与皮肤系统白名单一致）。
        /// </summary>
        public void SetShape(WeaponCategory category)
        {
            if (_root == null || !_usingPlaceholder) return;
            BuildWeapon(category);
        }

        // ===== 拼装实现 =====

        private void BuildWeapon(WeaponCategory c)
        {
            ClearParts();

            if (c == WeaponCategory.Knife) { BuildKnife(); return; }

            float L = ItemModelSpec.Weapon.LengthOf(c);          // 枪身长度（沿 +Z）
            bool pistol   = c == WeaponCategory.Pistol;
            bool smg      = c == WeaponCategory.Smg;
            bool longGun  = c == WeaponCategory.AssaultRifle
                        || c == WeaponCategory.MachineGun
                        || c == WeaponCategory.Sniper
                        || c == WeaponCategory.Shotgun;
            bool hasStock = longGun;                              // 长枪带枪托；手枪/冲锋枪无
            bool hasMag   = smg || c == WeaponCategory.AssaultRifle || c == WeaponCategory.MachineGun; // 弹匣
            float barrelExt = pistol ? 0.10f : (smg ? 0.12f : 0.20f); // 枪管伸出长度

            // 枪身（Receiver）
            AddPart(PrimitiveType.Cube, "Body",
                new Vector3(0.06f, 0.07f, L), Vector3.zero, Vector3.zero, _matBody);

            // 枪管（沿 +Z 的细长圆柱）
            AddPart(PrimitiveType.Cylinder, "Barrel",
                new Vector3(0.02f * 2f, barrelExt, 0.02f * 2f),
                new Vector3(0f, 0.005f, L / 2f + barrelExt / 2f),
                new Vector3(90f, 0f, 0f), _matMetal);

            // 枪口环（醒目黄，便于一眼看到枪口朝向）
            AddPart(PrimitiveType.Cylinder, "Muzzle",
                new Vector3(0.028f * 2f, 0.02f, 0.028f * 2f),
                new Vector3(0f, 0.005f, L / 2f + barrelExt),
                new Vector3(90f, 0f, 0f), _matAccent);

            // 握把（向后下方倾斜）
            AddPart(PrimitiveType.Cube, "Grip",
                new Vector3(0.05f, 0.14f, 0.06f),
                new Vector3(0f, -0.10f, -L / 2f + 0.05f),
                new Vector3(18f, 0f, 0f), _matGrip);

            // 扳机 + 扳机护圈
            AddPart(PrimitiveType.Cube, "Trigger",
                new Vector3(0.02f, 0.035f, 0.03f),
                new Vector3(0f, -0.055f, -L / 2f + 0.10f),
                Vector3.zero, _matMetal);
            AddPart(PrimitiveType.Cube, "Guard",
                new Vector3(0.05f, 0.015f, 0.07f),
                new Vector3(0f, -0.088f, -L / 2f + 0.11f),
                Vector3.zero, _matGrip);

            // 枪托（长枪）
            if (hasStock)
            {
                float stockLen = c == WeaponCategory.Sniper ? 0.26f : 0.18f;
                AddPart(PrimitiveType.Cube, "Stock",
                    new Vector3(0.05f, 0.10f, stockLen),
                    new Vector3(0f, -0.01f, -L / 2f - stockLen / 2f),
                    Vector3.zero, _matBody);
            }

            // 弹匣（冲锋枪/步枪/机枪，挂在枪身下方靠前）
            if (hasMag)
            {
                AddPart(PrimitiveType.Cube, "Mag",
                    new Vector3(0.045f, 0.13f, 0.06f),
                    new Vector3(0f, -0.10f, -L / 2f + 0.14f),
                    Vector3.zero, _matGrip);
            }

            // 前后准星（照门 + 准星），前准星用醒目黄
            AddPart(PrimitiveType.Cube, "SightRear",
                new Vector3(0.04f, 0.03f, 0.02f),
                new Vector3(0f, 0.055f, -L / 2f + 0.05f),
                Vector3.zero, _matMetal);
            AddPart(PrimitiveType.Cube, "SightFront",
                new Vector3(0.03f, 0.035f, 0.02f),
                new Vector3(0f, 0.058f, L / 2f - 0.03f),
                Vector3.zero, _matAccent);

            // 狙击枪：瞄准镜（沿 +Z 的圆柱）+ 两道镜环
            if (c == WeaponCategory.Sniper)
            {
                AddPart(PrimitiveType.Cylinder, "Scope",
                    new Vector3(0.05f * 2f, 0.16f, 0.05f * 2f),
                    new Vector3(0f, 0.06f, 0f),
                    new Vector3(90f, 0f, 0f), _matMetal);
                AddPart(PrimitiveType.Cube, "ScopeRing1",
                    new Vector3(0.055f, 0.07f, 0.02f),
                    new Vector3(0f, 0.04f, -0.05f), Vector3.zero, _matGrip);
                AddPart(PrimitiveType.Cube, "ScopeRing2",
                    new Vector3(0.055f, 0.07f, 0.02f),
                    new Vector3(0f, 0.04f, 0.05f), Vector3.zero, _matGrip);
            }
        }

        /// <summary>匕首：刀身 + 护手 + 刀柄（短小）。</summary>
        private void BuildKnife()
        {
            float L = ItemModelSpec.Weapon.LengthOf(WeaponCategory.Knife);
            AddPart(PrimitiveType.Cube, "Blade",
                new Vector3(0.015f, 0.05f, L * 1.6f),
                new Vector3(0f, 0f, L * 0.3f), Vector3.zero, _matMetal);
            AddPart(PrimitiveType.Cube, "Guard",
                new Vector3(0.06f, 0.02f, 0.03f),
                new Vector3(0f, 0f, -L * 0.5f), Vector3.zero, _matGrip);
            AddPart(PrimitiveType.Cube, "Handle",
                new Vector3(0.03f, 0.04f, L * 0.9f),
                new Vector3(0f, 0f, -L * 0.95f), Vector3.zero, _matGrip);
        }

        private void ClearParts()
        {
            if (_root == null) return;
            for (int i = _root.transform.childCount - 1; i >= 0; i--)
                Object.Destroy(_root.transform.GetChild(i).gameObject);
            _parts.Clear();
        }

        private GameObject AddPart(PrimitiveType pt, string nm, Vector3 scale, Vector3 pos, Vector3 euler, Material mat)
        {
            var go = GameObject.CreatePrimitive(pt);
            go.name = nm;
            go.transform.SetParent(_root.transform, false);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);   // 纯视觉，碰撞由判定逻辑自己做
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.material = mat;
            _parts.Add(new Part { r = r, def = mat });
            return go;
        }

        // 本地材质工厂（不在 Core 里依赖 Training.FxMaterial，遵守 asmdef 分层）：
        // 复刻 FxMaterial.Opaque 的语义——用必打包的 Sprites/Default 着色器建不透明纯色材质。
        // 按颜色缓存，避免每次换枪/换形状都 new Material 造成 GPU 资源泄漏。
        private static Shader _fxShader;
        private static readonly System.Collections.Generic.Dictionary<Color, Material> _matCache
            = new System.Collections.Generic.Dictionary<Color, Material>();

        private static Material MakeMat(Color c)
        {
            if (_matCache.TryGetValue(c, out var cached) && cached != null) return cached;
            if (_fxShader == null)
                _fxShader = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
            var m = _fxShader != null ? new Material(_fxShader) : null;
            if (m == null) return null;
            m.color = new Color(c.r, c.g, c.b, 1f);
            _matCache[c] = m;
            return m;
        }

        // ===== 皮肤换装（保持与原系统一致的层级语义）=====

        /// <summary>
        /// 应用武器皮肤：null 或 default → 还原占位细节配色；否则按层级加载 WeaponMaterial（Tier A）或 ViewModelPrefab（Tier B）。
        /// 资源缺失一律回落默认并告警，绝不抛异常（§9.9 运行期兜底校验）。
        /// </summary>
        public void ApplySkin(SkinDef weaponSkin)
        {
            if (_renderer == null) return;
            if (weaponSkin == null)
            {
                RestoreDefaultMats();
                _currentMat = _defaultMat;
                return;
            }

            // Tier B：自定义视图模型预制体（换网格）
            if (!string.IsNullOrEmpty(weaponSkin.ViewModelPrefab))
            {
                var prefab = Resources.Load<GameObject>(weaponSkin.ViewModelPrefab);
                if (prefab != null)
                {
                    if (_root != null) Object.Destroy(_root);
                    _parts.Clear();
                    _root = Object.Instantiate(prefab, transform, false);
                    _root.name = "WeaponViewmodel";
                    _renderer = _root.GetComponentInChildren<Renderer>();
                    _currentMat = _renderer != null ? _renderer.material : _defaultMat;
                    _usingPlaceholder = false;   // 换成自定义预制体：造型由预制体决定，BuildWeapon 不再接管
                    return;
                }
                GameDebugger.Warn("Skin", $"武器视图模型预制体缺失: {weaponSkin.ViewModelPrefab}，回落占位");
            }

            // Tier A：仅换材质/贴图（整体着色，覆盖占位细节配色）
            if (!string.IsNullOrEmpty(weaponSkin.WeaponMaterial))
            {
                var mat = Resources.Load<Material>(weaponSkin.WeaponMaterial);
                if (mat != null)
                {
                    if (_currentMat != null && _currentMat != _defaultMat) Object.Destroy(_currentMat);
                    _currentMat = Object.Instantiate(mat);   // 克隆：避免改写共享资源
                    foreach (var p in _parts) if (p.r != null) p.r.material = _currentMat;
                    return;
                }
                GameDebugger.Warn("Skin", $"武器皮肤材质缺失: {weaponSkin.WeaponMaterial}，回落默认");
            }

            RestoreDefaultMats();
            _currentMat = _defaultMat;
        }

        private void RestoreDefaultMats()
        {
            foreach (var p in _parts)
                if (p.r != null && p.def != null) p.r.material = p.def;
        }

        public void Teardown()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
            _renderer = null;
            if (_currentMat != null && _currentMat != _defaultMat) Object.Destroy(_currentMat);
            if (_matBody != null)   Object.Destroy(_matBody);
            if (_matMetal != null)  Object.Destroy(_matMetal);
            if (_matGrip != null)   Object.Destroy(_matGrip);
            if (_matAccent != null) Object.Destroy(_matAccent);
            _matBody = _matMetal = _matGrip = _matAccent = null;
            _defaultMat = null;
            _parts.Clear();
        }
    }
}
