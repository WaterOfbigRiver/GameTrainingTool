using FPS_Training.Data.Models;             // ItemModelSpec（占位模型规格，2026-10-22 锁定）
using FPS_Training.Training.Projectiles;   // FxMaterial（运行时材质工厂，与手雷/烟雾共用）
using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Pickups
{
    /// <summary>
    /// 场上单个拾取物。
    /// 视觉沿用项目"图元拼装 + 纯色"做法：底座方块（按种类上色：红/绿/蓝/橙，作为远处最先看到的主识别色块）
    /// + 放大的分部件拟真标识件（白十字 / 橄榄手雷 / 钢灰烟雾罐 / 橄榄子弹盒）。
    /// 底座颜色与零件形状双重识别，远看也能一眼分清是什么盒。
    /// 所有尺寸 / 配色取自 ItemModelSpec.Pickup（占位规格锁定，皮肤不改动判定）。
    /// 悬浮微动（上下浮动 + 绕 Y 旋转）是让它在一片地形里能被看见的关键——
    /// 静态小方块在复杂背景上几乎不可能被玩家注意到。
    /// </summary>
    public class PickupItem : MonoBehaviour
    {
        private PickupDef _def;
        private float _bobPhase;
        private float _age;
        private float _respawn;
        private bool _built;
        private bool _available;
        private Transform _root;
        // 每个零件一份材质：多零件多色拼装下不能共用一份（共用会被后写的颜色整体覆盖）
        private readonly List<Material> _mats = new List<Material>();

        public PickupKind Kind => _def.Kind;
        public PickupDef Def => _def;
        /// <summary>当前可被拾取（拾取后进入重生倒计时，一次性道具则直接消失）。</summary>
        public bool IsAvailable => _available;
        /// <summary>一次性道具已被取走 → 可回收进池。</summary>
        public bool IsGone { get; private set; }
        public Vector3 Position => transform.position;

        private void Awake()
        {
            gameObject.SetActive(false);
        }

        public void Setup(in PickupDef def, Vector3 pos, float phase01)
        {
            _def = def;
            _bobPhase = phase01 * 6.283f;
            _age = 0f;
            _respawn = 0f;
            _available = true;
            IsGone = false;
            transform.position = pos;
            Build();
            gameObject.SetActive(true);
        }

        private void Build()
        {
            if (_built) return;
            _root = new GameObject("Root").transform;
            _root.SetParent(transform, false);

            // 底座：扁方块，按种类上色（主识别色块，不再统一红色）
            var base_ = GameObject.CreatePrimitive(PrimitiveType.Cube);
            base_.name = "Base";
            base_.transform.SetParent(_root, false);
            base_.transform.localScale = ItemModelSpec.Pickup.BaseScale;
            var bc = base_.GetComponent<Collider>();
            if (bc != null) Destroy(bc);   // 纯视觉：拾取走距离判定，不需要碰撞体
            FxMaterial.Apply(base_.GetComponent<Renderer>(), RentMat(BaseColorFor(_def.Kind)));

            // 标识件：多零件拟真拼装，浮在底座之上（底座颜色主识别，造型二次确认）
            var y = ItemModelSpec.Pickup.MarkY;
            if (_def.Kind == PickupKind.Health) BuildHealthMarker(y);
            else if (_def.Kind == PickupKind.Grenade) BuildGrenadeMarker(y);
            else if (_def.Kind == PickupKind.Ammo) BuildAmmoMarker(y);
            else BuildSmokeMarker(y);

            _built = true;
        }

        /// <summary>血包：两片白十字。</summary>
        private void BuildHealthMarker(float y)
        {
            var c = ItemModelSpec.Pickup.CrossWhite;
            var w = ItemModelSpec.Pickup.CrossW;
            var t = ItemModelSpec.Pickup.CrossT;
            var l = ItemModelSpec.Pickup.CrossL;
            MakePlate("CrossH", new Vector3(w, t, l), new Vector3(0f, y, 0f), c);
            MakePlate("CrossV", new Vector3(l, t, w), new Vector3(0f, y, 0f), c);
        }

        /// <summary>手雷：橄榄弹体 + 深色环带 + 引信帽 + 侧保险握片。</summary>
        private void BuildGrenadeMarker(float y)
        {
            var body = ItemModelSpec.Pickup.GrenadeBody;
            var metal = ItemModelSpec.Pickup.MetalDark;
            var by = y - 0.03f;
            MakeSphere("Body", ItemModelSpec.Pickup.GrenadeDiameter, new Vector3(0f, by, 0f), body);
            // 环带：略宽于弹体的扁圆柱，暗示"菠萝弹"分段
            MakeCylinder("Band", new Vector3(ItemModelSpec.Pickup.GrenadeBandD, ItemModelSpec.Pickup.GrenadeBandH, ItemModelSpec.Pickup.GrenadeBandD),
                new Vector3(0f, by, 0f), metal);
            // 引信帽：弹体正上方
            MakeCylinder("Fuse", new Vector3(ItemModelSpec.Pickup.FuseD, ItemModelSpec.Pickup.FuseH, ItemModelSpec.Pickup.FuseD),
                new Vector3(0f, y + 0.13f, 0f), metal);
            // 保险握片：贴弹体侧面竖起
            MakeBox("Lever", new Vector3(ItemModelSpec.Pickup.LeverW, ItemModelSpec.Pickup.LeverH, ItemModelSpec.Pickup.LeverD),
                new Vector3(0.105f, y + 0.06f, 0f), metal);
        }

        /// <summary>烟雾弹：浅钢灰罐体 + 蓝色识别色带 + 深灰顶盖（发射口）。</summary>
        private void BuildSmokeMarker(float y)
        {
            var steel = ItemModelSpec.Pickup.SmokeBody;
            var cap = ItemModelSpec.Pickup.SmokeCap;
            var band = ItemModelSpec.Pickup.BaseSmoke;   // 与底座同色：拟真色带兼顾识别
            var cy = y - 0.02f;
            MakeCylinder("Body", new Vector3(ItemModelSpec.Pickup.SmokeRadius * 2f, ItemModelSpec.Pickup.SmokeHeight, ItemModelSpec.Pickup.SmokeRadius * 2f),
                new Vector3(0f, cy, 0f), steel);
            MakeCylinder("Band", new Vector3(ItemModelSpec.Pickup.SmokeBandR * 2f, ItemModelSpec.Pickup.SmokeBandH, ItemModelSpec.Pickup.SmokeBandR * 2f),
                new Vector3(0f, cy, 0f), band);
            MakeCylinder("Cap", new Vector3(ItemModelSpec.Pickup.SmokeCapR * 2f, ItemModelSpec.Pickup.SmokeCapH, ItemModelSpec.Pickup.SmokeCapR * 2f),
                new Vector3(0f, y + 0.15f, 0f), cap);
        }

        /// <summary>子弹盒：深橄榄箱体 + 浅色盒盖 + 前脸金属卡扣 + 顶部提手。</summary>
        private void BuildAmmoMarker(float y)
        {
            var body = ItemModelSpec.Pickup.AmmoBody;
            var lid = ItemModelSpec.Pickup.AmmoLid;
            var metal = ItemModelSpec.Pickup.MetalDark;
            var by = y - 0.02f;
            MakeBox("Body", new Vector3(ItemModelSpec.Pickup.AmmoBoxX, ItemModelSpec.Pickup.AmmoBoxY, ItemModelSpec.Pickup.AmmoBoxZ),
                new Vector3(0f, by, 0f), body);
            MakeBox("Lid", new Vector3(ItemModelSpec.Pickup.AmmoLidX, ItemModelSpec.Pickup.AmmoLidY, ItemModelSpec.Pickup.AmmoLidZ),
                new Vector3(0f, y + 0.08f, 0f), lid);
            MakeBox("Latch", new Vector3(ItemModelSpec.Pickup.LatchX, ItemModelSpec.Pickup.LatchY, ItemModelSpec.Pickup.LatchD),
                new Vector3(0f, by, 0.101f), metal);
            // 提手：两根立柱 + 顶部横杆
            MakeBox("HandleL", new Vector3(ItemModelSpec.Pickup.HandleBarT, ItemModelSpec.Pickup.HandlePostY, ItemModelSpec.Pickup.HandleBarT),
                new Vector3(-0.11f, y + 0.125f, 0f), metal);
            MakeBox("HandleR", new Vector3(ItemModelSpec.Pickup.HandleBarT, ItemModelSpec.Pickup.HandlePostY, ItemModelSpec.Pickup.HandleBarT),
                new Vector3(0.11f, y + 0.125f, 0f), metal);
            MakeBox("HandleBar", new Vector3(ItemModelSpec.Pickup.HandleBarX, ItemModelSpec.Pickup.HandleBarT, ItemModelSpec.Pickup.HandleBarT),
                new Vector3(0f, y + 0.165f, 0f), metal);
        }

        /// <summary>登记一份材质，统一在 OnDestroy 销毁（多零件多色，不能共用一份）。</summary>
        private Material RentMat(Color color)
        {
            var m = FxMaterial.Opaque(color);
            _mats.Add(m);
            return m;
        }

        /// <summary>底座颜色按种类：血包红 / 手雷绿 / 烟雾蓝 / 子弹盒橙。</summary>
        private static Color BaseColorFor(PickupKind k)
        {
            switch (k)
            {
                case PickupKind.Grenade: return ItemModelSpec.Pickup.BaseGrenade;
                case PickupKind.Smoke:   return ItemModelSpec.Pickup.BaseSmoke;
                case PickupKind.Ammo:    return ItemModelSpec.Pickup.BaseAmmo;
                default:                 return ItemModelSpec.Pickup.BaseHealth;   // Health
            }
        }

        private void MakeSphere(string nm, float diameter, Vector3 localPos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = nm;
            go.transform.SetParent(_root, false);
            go.transform.localScale = new Vector3(diameter, diameter, diameter);
            go.transform.localPosition = localPos;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            FxMaterial.Apply(go.GetComponent<Renderer>(), RentMat(color));
        }

        private void MakeCylinder(string nm, Vector3 scale, Vector3 localPos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = nm;
            go.transform.SetParent(_root, false);
            go.transform.localScale = scale;
            go.transform.localPosition = localPos;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            FxMaterial.Apply(go.GetComponent<Renderer>(), RentMat(color));
        }

        private void MakeBox(string nm, Vector3 scale, Vector3 localPos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nm;
            go.transform.SetParent(_root, false);
            go.transform.localScale = scale;
            go.transform.localPosition = localPos;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            FxMaterial.Apply(go.GetComponent<Renderer>(), RentMat(color));
        }

        private void MakePlate(string nm, Vector3 scale, Vector3 localPos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nm;
            go.transform.SetParent(_root, false);
            go.transform.localScale = scale;
            go.transform.localPosition = localPos;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            FxMaterial.Apply(go.GetComponent<Renderer>(), RentMat(color));
        }

        /// <summary>推进一帧（浮动动画 + 重生倒计时）。</summary>
        public void Step(float dt)
        {
            if (IsGone) return;
            if (!_available)
            {
                _respawn -= dt;
                if (_respawn <= 0f && PickupDef.IsRespawnable(_def)) { _available = true; Show(true); }
                return;
            }
            // 用累计 dt 而非 Time.time：暂停时 Tick 不被调用 → 浮动自然定格（与 GamePause 口径一致）
            _age += dt;
            var y = ItemModelSpec.Pickup.Height + Mathf.Sin(_age * ItemModelSpec.Pickup.BobSpeed + _bobPhase) * ItemModelSpec.Pickup.BobAmp;
            if (_root != null) _root.localPosition = new Vector3(0f, y, 0f);
            _root.Rotate(Vector3.up, ItemModelSpec.Pickup.SpinSpeed * dt, Space.Self);
        }

        /// <summary>被拾取：可用态关闭，一次性道具直接标记可回收。</summary>
        public void Consume()
        {
            _available = false;
            _respawn = _def.RespawnSec;
            if (!PickupDef.IsRespawnable(_def)) { IsGone = true; Show(false); }
            else Show(false);
        }

        private void Show(bool on)
        {
            if (_root != null) _root.gameObject.SetActive(on);
        }

        public void Retire()
        {
            IsGone = true;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            for (var i = 0; i < _mats.Count; i++)
                if (_mats[i] != null) Destroy(_mats[i]);
            _mats.Clear();
        }
    }
}
