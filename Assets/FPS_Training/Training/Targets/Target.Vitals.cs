using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;
using GamePause = FPS_Training.Core.Time.GamePause;

namespace FPS_Training.Training.Targets
{
    /// <summary>Target 的人形靶构建（5 部位）+ 浮动血条（朝向相机广告牌 / 受击掉血变色 / 被掩体遮挡隐藏）。
    /// 从单体文件拆出的 partial，行为不变。</summary>
    public partial class Target
    {
        /// <summary>用基础图元拼出"人形靶（5 部位：头/胸/腹/臂/腿）"。
        /// 每个身体部件独立碰撞体 + BodyPartMarker，命中后由标记精确判定部位（不再仅靠高度估算）。
        /// 父级保留覆盖全身的胶囊碰撞体，仅用于移动碰撞(MoveWithCollision)与命中高度兜底。</summary>
        private void BuildHumanoid()
        {
            var baseRend = GetComponent<Renderer>();
            if (baseRend != null) baseRend.enabled = false;
            // 复用本物体自带的默认材质（克隆后），避免 new Material(Shader.Find("Standard")) 在
            // 构建后的 Player 里因 Standard 着色器未被打包而拿到 null 并抛 ArgumentNullException。
            if (_mat == null)
            {
                var r = GetComponent<Renderer>();
                if (r != null) _mat = r.material;
                else
                {
                    var s = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
                    _mat = s != null ? new Material(s) : null;
                }
            }

            // 头部：球
            MakePart(PrimitiveType.Sphere, "Head", new Vector3(0f, 0.62f, 0f), new Vector3(0.32f, 0.32f, 0.32f), BodyPart.Head);
            // 胸部：盒
            MakePart(PrimitiveType.Cube, "Chest", new Vector3(0f, 0.28f, 0f), new Vector3(0.36f, 0.30f, 0.22f), BodyPart.Chest);
            // 腹部：盒
            MakePart(PrimitiveType.Cube, "Abdomen", new Vector3(0f, 0.02f, 0f), new Vector3(0.30f, 0.24f, 0.18f), BodyPart.Abdomen);
            // 左臂 / 右臂（四肢）
            MakePart(PrimitiveType.Cube, "ArmL", new Vector3(-0.26f, 0.26f, 0f), new Vector3(0.10f, 0.42f, 0.12f), BodyPart.Arm);
            MakePart(PrimitiveType.Cube, "ArmR", new Vector3(0.26f, 0.26f, 0f), new Vector3(0.10f, 0.42f, 0.12f), BodyPart.Arm);
            // 左腿 / 右腿（四肢）
            MakePart(PrimitiveType.Cube, "LegL", new Vector3(-0.11f, -0.34f, 0f), new Vector3(0.13f, 0.50f, 0.15f), BodyPart.Leg);
            MakePart(PrimitiveType.Cube, "LegR", new Vector3(0.11f, -0.34f, 0f), new Vector3(0.13f, 0.50f, 0.15f), BodyPart.Leg);

            // 父级胶囊：覆盖全身，仅用于移动碰撞 + 命中高度兜底（不依赖它做精确分区）
            var sc = GetComponent<SphereCollider>();
            if (sc != null) Destroy(sc);
            var cc = gameObject.AddComponent<CapsuleCollider>();
            cc.radius = 0.24f;
            cc.height = 1.25f;
            cc.center = new Vector3(0f, 0.05f, 0f);
            _capsule = cc;

            // 浮动血条：背景(半透明黑) + 填充(绿=充足 / 红=不足)，挂头顶，Update 里朝向相机广告牌
            _hpBarRoot = new GameObject("HpBar");
            _hpBarRoot.transform.SetParent(transform, false);
            _hpBarRoot.transform.localPosition = new Vector3(0f, 0.98f, 0f);

            var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.transform.SetParent(_hpBarRoot.transform, false);
            bg.transform.localScale = new Vector3(0.54f, 0.1f, 1f);
            var bgRend = bg.GetComponent<Renderer>();
            if (bgRend != null)
            {
                bgRend.material.color = new Color(0f, 0f, 0f, 0.5f);
                bgRend.sortingOrder = 0;   // 层序：底槽最后
            }
            _hpBarBg = bg.transform;
            Destroy(bg.GetComponent<Collider>());

            _hpBarFill = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _hpBarFill.transform.SetParent(_hpBarRoot.transform, false);
            var fillRend = _hpBarFill.GetComponent<Renderer>();
            if (fillRend != null)
            {
                fillRend.material.color = HpColorHealthy;
                fillRend.sortingOrder = 1;   // 填充压在底槽之上
                // 必须持有材质引用：UpdateHpBar() 用它做空判断与绿→红变色，
                // 缺失会让填充条永远停在 Quad 默认 1×1 大小（头顶"绿色大板"）。
                _hpBarFillMat = fillRend.material;
            }
            Destroy(_hpBarFill.GetComponent<Collider>());

            // 血条数值（世界空间，作为血条子物体随其广告牌朝相机）：**单层**蓝色小字。
            // 沿革：白字 → 辨识度差；深色主字 + 浅色描边的双层做法 → 被看成"白黑两层字"，故按反馈改单层。
            // 字体显式指定 LegacyRuntime：内置 Arial 在 Player 中可能失效（HUD 血条曾有同类问题）。
            var hpFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            _hpBarText = new GameObject("HpText").AddComponent<TextMesh>();
            _hpBarText.transform.SetParent(_hpBarRoot.transform, false);
            // 摆在血条**上方**（不在血条中间）：居中会压住填充条，低血时数字落在黑底槽上也难读
            _hpBarText.transform.localPosition = new Vector3(0f, HP_BAR_TEXT_Y, 0.06f);
            _hpBarText.anchor = TextAnchor.MiddleCenter;
            _hpBarText.alignment = TextAlignment.Center;
            _hpBarText.fontSize = 64;
            _hpBarText.characterSize = HpTextCharacterSize;
            _hpBarText.color = HpTextColor;
            if (hpFont != null) _hpBarText.font = hpFont;
            var textRend = _hpBarText.GetComponent<Renderer>();
            if (textRend != null) textRend.sortingOrder = 2;   // 数值压在填充之上
            // 先按相机方向摆层序再刷血条：否则首帧填充与底槽同层（z 均为 0）可能闪一下
            if (_cam == null) _cam = Camera.main;
            LayoutHpBarLayers();
            UpdateHpBar();
        }

        /// <summary>皮肤替换件的名称后缀（与程序化部件区分，便于来回切换）。</summary>
        private const string SkinPartSuffix = "_Skin";

        /// <summary>
        /// Tier B（皮肤换装第二期，2026-10-21）：按插槽替换头部 / 躯干 / 四肢的网格。
        ///
        /// 视觉白名单（§9.7）：只换网格与材质，**不触碰碰撞分区与部位标记**——
        /// 替换件会重新挂上 <c>BodyPartMarker</c>，命中判定与默认皮肤完全一致。
        ///
        /// 实现要点：程序化部件**隐藏而非销毁**，皮肤件按 "_Skin" 后缀复用，
        /// 于是"换回默认皮肤 / 对象池复用"只需切换显隐 —— 零重建、零泄漏、幂等。
        /// </summary>
        private void ApplyCharacterSkinTierB(SkinDef skin)
        {
            if (_bodyRoot == null) return;
            ApplyPartSlot("Head", skin != null ? skin.HeadPrefab : null);
            ApplyPartSlot("Chest", skin != null ? skin.TorsoPrefab : null);
            ApplyPartSlot("Abdomen", skin != null ? skin.TorsoPrefab : null);
            ApplyPartSlot("ArmL", skin != null ? skin.LimbPrefab : null);
            ApplyPartSlot("ArmR", skin != null ? skin.LimbPrefab : null);
            ApplyPartSlot("LegL", skin != null ? skin.LimbPrefab : null);
            ApplyPartSlot("LegR", skin != null ? skin.LimbPrefab : null);
        }

        private void ApplyPartSlot(string partName, string prefabPath)
        {
            var proc = _bodyRoot.transform.Find(partName);
            if (proc == null) return;
            var skinPart = _bodyRoot.transform.Find(partName + SkinPartSuffix);

            if (string.IsNullOrEmpty(prefabPath))
            {
                // 无皮肤（默认）：切回程序化部件
                proc.gameObject.SetActive(true);
                if (skinPart != null) skinPart.gameObject.SetActive(false);
                return;
            }

            if (skinPart == null)
            {
                var prefab = Resources.Load<GameObject>(prefabPath);
                if (prefab == null)
                {
                    // 资源缺失只回落该部件，不整靶失败（§6 回落策略）
                    GameDebugger.Warn("Skin", $"部件预制体缺失: {partName} <- {prefabPath}，沿用程序化部件");
                    proc.gameObject.SetActive(true);
                    return;
                }
                var marker = proc.GetComponent<BodyPartMarker>();
                var part = marker != null ? marker.Part : BodyPart.Chest;
                var go = UnityEngine.Object.Instantiate(prefab, _bodyRoot.transform, false);
                go.name = partName + SkinPartSuffix;
                go.transform.localPosition = proc.transform.localPosition;
                go.transform.localRotation = proc.transform.localRotation;
                go.transform.localScale = proc.transform.localScale;
                go.layer = gameObject.layer;
                // 部位标记必须重新挂：否则打中替换件拿不到部位，命中判定会退化
                if (go.GetComponent<BodyPartMarker>() == null)
                    go.AddComponent<BodyPartMarker>().Part = part;
                var r = go.GetComponentInChildren<Renderer>();
                if (r != null && _mat != null) r.material = _mat;   // 沿用当前材质（受击变红/服装材质）
                skinPart = go.transform;
            }
            else
            {
                // 复用已实例化的皮肤件：材质可能已随服装皮肤改变，重新绑定
                var r = skinPart.GetComponentInChildren<Renderer>();
                if (r != null && _mat != null) r.material = _mat;
            }
            proc.gameObject.SetActive(false);
            skinPart.gameObject.SetActive(true);
        }

        /// <summary>创建一个身体部件子物体：保留其碰撞体（供精确命中分区）+ 挂 BodyPartMarker，材质共用 _mat。
        /// 部件挂在 _bodyRoot 下，便于整体姿态缩放/旋转。</summary>
        private GameObject MakePart(PrimitiveType type, string name, Vector3 pos, Vector3 scale, BodyPart part)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(_bodyRoot.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.layer = gameObject.layer;
            go.GetComponent<Renderer>().material = _mat; // 共用材质：受击整体变红
            go.AddComponent<BodyPartMarker>().Part = part;
            return go;
        }

        private void ApplyColor(Color c)
        {
            if (_mat != null) _mat.color = c;
        }

        /// <summary>把服装材质应用到人形全部部件（遍历 _bodyRoot 子物体），并记为 _mat（受击整体变红共用）。</summary>
        private void ApplyClothingMaterial(Material m)
        {
            if (_bodyRoot == null || m == null) return;
            foreach (Transform t in _bodyRoot.transform)
            {
                var r = t.GetComponent<Renderer>();
                if (r != null) r.material = m;
            }
        }

        /// <summary>刷新头顶血条：填充宽度=血量比例；颜色按比例阈值取"绿(充足) / 红(不足)"；
        /// 左端固定、向右 depleted。数值文字主字与描边层同步刷新。</summary>
        private void UpdateHpBar()
        {
            if (_hpBarFill == null || _hpBarFillMat == null) return;
            float ratio = _maxHp > 0f ? Mathf.Clamp01(_hp / _maxHp) : 0f;
            _hpBarFill.transform.localScale = new Vector3(0.5f * ratio, 0.08f, 1f);
            _hpBarFill.transform.localPosition = new Vector3(-0.25f * (1f - ratio), 0f, _hpFillZ);
            // 阈值制配色：充足=绿、不足=红（旧实现的线性 Lerp 会让满血也偏黄绿）
            _hpBarFillMat.color = ratio >= HP_LOW_RATIO ? HpColorHealthy : HpColorLow;
            var txt = $"{Mathf.CeilToInt(_hp)}/{Mathf.CeilToInt(_maxHp)}";
            if (_hpBarText != null) _hpBarText.text = txt;
        }

        /// <summary>按"本地 +Z 是否指向相机"摆放血条四层的前后次序（广告牌之后调用）。
        /// 背景/填充是不透明材质、文字是 TextMesh（字体材质），仅靠固定 z 偏移时若方向取反会出现
        /// "黑底盖住填充"或"文字被埋掉"；这里改用实际相机方向定符号，
        /// 并配合创建时设定的 sortingOrder（底槽 0 < 填充 1 < 数值 2）双重保证层序。</summary>
        private void LayoutHpBarLayers()
        {
            if (_hpBarRoot == null || _cam == null) return;
            var toCam = _cam.transform.position - _hpBarRoot.transform.position;
            int sign = Vector3.Dot(_hpBarRoot.transform.forward, toCam) >= 0f ? 1 : -1;
            if (_hpBarLaidOut && sign == _hpBarLayerSign) return;
            _hpBarLayerSign = sign;
            _hpBarLaidOut = true;
            _hpFillZ = sign * HP_BAR_FILL_OFFSET;
            if (_hpBarBg != null) SetLocalZ(_hpBarBg, sign * HP_BAR_BG_OFFSET);
            if (_hpBarFill != null) SetLocalZ(_hpBarFill.transform, _hpFillZ);
            if (_hpBarText != null) SetLocalZ(_hpBarText.transform, sign * HP_BAR_TEXT_OFFSET);
        }

        private static void SetLocalZ(Transform t, float z)
        {
            var p = t.localPosition;
            p.z = z;
            t.localPosition = p;
        }

        /// <summary>受击血色反馈：受击越重越红，用于直观看到"掉血"</summary>
        private void FlashBlood()
        {
            // D9（2026-10-21）：与同文件 :134 口径一致加 _maxHp>0 保护——
            // _maxHp 为 0 时 float 除零得到 ±∞/NaN，血色反馈颜色 NaN 会让材质变黑/变透明。
            var t = _maxHp > 0f ? Mathf.Clamp01(1f - _hp / _maxHp) : 0f;
            ApplyColor(Color.Lerp(_baseColor, Color.red, t * 0.85f));
        }

        /// <summary>在命中落点生成一个向上飘动的红色伤害数字（世界空间，越远字体越小；对象池复用）。</summary>
        private void SpawnDamageNumber(Vector3 worldPos, float dmg)
        {
            if (dmg <= 0f) return;
            DamageNumber.Spawn(worldPos, dmg, Color.red);
        }
    }
}
