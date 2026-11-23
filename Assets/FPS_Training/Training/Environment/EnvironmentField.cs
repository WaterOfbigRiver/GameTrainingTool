using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Environment
{
    /// <summary>
    /// 训练场地环境物生成器（纯运行时，无需预制体场景）。
    /// 在玩家四周（360°）布置掩体/障碍/房屋/车辆/马匹，以及山包、弹坑、楼梯、窗墙、夹缝等地形形态。
    ///
    /// 2026-10-12 真机走查修复：
    /// ① 旧布局把环境物全铺在玩家视线正前方（+Z）一条扇形里，身后/左右三面都是空地，
    ///    地图看起来"只有一半"；现按角度均匀铺满四周（靶仍只在正前方扇形生成，互不冲突）。
    /// ② 旧布局只有方盒掩体与石柱，形态单一；现新增山包（可踩的土丘）、弹坑（四面围堰的洼地）、
    ///    楼梯（可走上去的台阶）、窗墙（带真实窗洞，可穿窗射击）、夹缝（可侧身穿行/透缝射击）。
    /// </summary>
    public class EnvironmentField
    {
        private readonly List<SceneProp> _props = new List<SceneProp>();
        private readonly Transform _parent;
        // 场地布局用独立固定种子随机源（2026-10-14）：
        // ① 训练器场地布局可复现，利于肌肉记忆与"手感问题"复现定位；
        // ② BatchTest 端到端开火用例沿 x=0 直线射击，全局 Random 撒点曾把树随机落到
        //    射击线上造成门禁概率性挂（10-14 复跑时通过、本次复跑被挡）。
        // 靶体生成等玩法随机仍走全局 UnityEngine.Random，不受本种子影响。
        // 2026-10-19 自定义地图：改为可重置——BuildArena(MapDefinition) 按地图 ID 重新播种
        //（同版本同地图散布可复现）；旧 bool 路径不重置，保持既有序列零回归。
        private System.Random _layoutRng = new System.Random(20261014);

        /// <summary>布局专用随机浮点（min~max 均匀），替代 ScatterRing 等布局处的全局 Random。</summary>
        private float LayoutRandom(float min, float max)
            => (float)(_layoutRng.NextDouble() * (max - min) + min);

        public EnvironmentField(Transform parent = null)
        {
            _parent = parent;
        }

        /// <summary>在玩家所在位置四周布置环境。comprehensive=true 时生成密集多样的综合战场。</summary>
        public void BuildArena(Vector3 playerPos, float forward) => BuildArena(playerPos, forward, false);

        public void BuildArena(Vector3 playerPos, float forward, bool comprehensive)
        {
            Clear();
            if (comprehensive) BuildComprehensive(playerPos, forward);
            else BuildStandard(playerPos, forward);
        }

        /// <summary>
        /// 按地图定义布景（2026-10-19 自定义地图系统，见《自定义地图系统设计文档_20261019.md》）。
        /// definition=null 时与旧 BuildArena(bool=false) 行为完全一致（零回归兜底）。
        /// 复用既有 Spawn/ScatterRing（层归属/配色/贴地/可爬登记零新渲染路径）；
        /// 护栏：出生点 2m 内拒绝、未知 kind 跳过、dynamic 仅 vehicle/horse（其余强制 static）、
        /// 全图环境物 >200 告警（性能护栏，不回滚）。
        /// </summary>
        public void BuildArena(Vector3 playerPos, float forward, FPS_Training.Data.Models.MapDefinition definition)
        {
            Clear();
            if (definition == null) { BuildStandard(playerPos, forward); return; }
            // 每图固定种子：散布按地图 ID 派生 → 同版本同地图可复现（旧双布局路径不重置，保持既有序列）
            _layoutRng = new System.Random(MapPropMapper.SeedOf(definition.Id));

            var total = 0;
            // 2026-10-20 修复（F3）：手改 maps.json 时 props / scatter 字段可能缺失（null），直接 foreach 会 NRE。
            // 缺失即视为空（与"空图"同口径，调用方回落内置表）。
            if (definition.Props != null)
            {
                foreach (var p in definition.Props)
                {
                    if (!MapPropMapper.TryKind(p.Kind, out var kind)) { WarnSkip(definition.Id, $"未知类型 kind={p.Kind}"); continue; }
                    if (p.Dist < 2f) { WarnSkip(definition.Id, $"{kind} 距出生点 {p.Dist:0.#}m < 2m（出生点护栏）"); continue; }
                    if (!MapPropMapper.TryMotion(p.Motion, out var motion)) motion = PropMotion.Static;
                    if (motion != PropMotion.Static && !MapPropMapper.IsDynamicAllowed(kind))
                    { WarnSkip(definition.Id, $"{kind} 不支持 {motion}，强制 static"); motion = PropMotion.Static; }
                    var size = MapPropMapper.ToSize(p.Size);
                    Spawn(kind, motion,
                        motion == PropMotion.Static ? 0f : p.Speed,
                        motion == PropMotion.Static ? 0f : p.Range,
                        Around(playerPos, p.Angle, p.Dist),
                        p.FaceCenter ? Facing(p.Angle) : Yaw(p.Angle),
                        size);
                    total++;
                }
            }
            if (definition.Scatter != null)
            {
                foreach (var s in definition.Scatter)
                {
                    if (!MapPropMapper.TryKind(s.Kind, out var kind)) { WarnSkip(definition.Id, $"未知散布类型 kind={s.Kind}"); continue; }
                    if (s.Count <= 0) continue;
                    ScatterRing(kind, playerPos, s.MinDist, s.MaxDist, s.Count, MapPropMapper.ToSize(s.Size));
                    total += s.Count;
                }
            }
            if (total > 200)
                Debug.LogWarning($"[EnvironmentField] 地图「{definition.Id}」环境物 {total} 个 > 200（性能护栏，请精简布局）");
        }

        private static void WarnSkip(string mapId, string reason) =>
            Debug.LogWarning($"[EnvironmentField] 地图「{mapId}」跳过非法条目: {reason}");

        /// <summary>标准竞技场：靶区（正前方）留出大量可直接射击的靶，其余三面补齐掩体与多样地形。</summary>
        private void BuildStandard(Vector3 playerPos, float forward)
        {
            // 掩体布局目标：在玩家前方(靶生成 5–30m)内形成「部分遮挡」——既保留大量可直接射击的靶，
            // 又让部分靶(尤其正前方/近轴的远靶)被掩体挡住，从而支持「掩体后探头 / 绕掩体」训练。
            // 关键：掩体落在靶生成扇形(±70°)覆盖到的横向范围(≈±13m)内，且位于多数靶(>14m)之前。

            // ===== 正前方（±70° 靶区）：矮墙 / 石柱 / 房屋 / 车辆 / 马 =====
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, -36f, 14f), Yaw(-36f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 0f, 14f), Yaw(0f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 36f, 14f), Yaw(36f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, -22f, 20f), Yaw(-22f), new Vector3(1.5f, 3f, 1.5f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, 22f, 20f), Yaw(22f), new Vector3(1.5f, 3f, 1.5f));
            Spawn(PropKind.House, PropMotion.Static, 0f, 0f, Around(playerPos, -14f, 40f), Yaw(-14f), new Vector3(10f, 6f, 8f));
            Spawn(PropKind.Vehicle, PropMotion.Patrol, 6f, 14f, Around(playerPos, 30f, 24f), Yaw(30f), new Vector3(4f, 1.6f, 2.2f));
            // 2026-10-14：巡环马从 0°(正前) 挪到 120°(右后侧)——半径 10 的巡环轨迹原本周期性横穿
            // 正前靶区(x=0, z22~42)，随机相位/走位会挡子弹与靶（BatchTest 端到端用例概率性挂）。
            // 新圆心 (27.7,-16) 的轨迹 x∈17.7~37.7，完全避开 ±70° 靶生成扇形。
            Spawn(PropKind.Horse, PropMotion.Circular, 8f, 10f, Around(playerPos, 120f, 32f), Yaw(120f), new Vector3(1f, 2f, 1f));

            // ===== 右侧（+90° 方向）：掩体墙 + 木箱（可攀爬）+ 楼梯 =====
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 90f, 20f), Yaw(90f), new Vector3(6f, 1.2f, 1f));
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, 78f, 11f), Yaw(78f), new Vector3(1.4f, 1.4f, 1.4f));
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, 102f, 13f), Yaw(102f), new Vector3(1.8f, 1.8f, 1.8f));
            Spawn(PropKind.Stairs, PropMotion.Static, 0f, 0f, Around(playerPos, 66f, 17f), Ascend(66f), new Vector3(3f, 1.5f, 2.4f));
            Spawn(PropKind.Mound, PropMotion.Static, 0f, 0f, Around(playerPos, 108f, 22f), Yaw(108f), new Vector3(6f, 1.6f, 6f));

            // ===== 左侧（-90° 方向）：窗墙（可穿窗射击）+ 夹缝 + 石柱 =====
            Spawn(PropKind.Window, PropMotion.Static, 0f, 0f, Around(playerPos, -90f, 22f), Facing(-90f), new Vector3(4.2f, 2.4f, 0.5f));
            Spawn(PropKind.Crevice, PropMotion.Static, 0f, 0f, Around(playerPos, -66f, 19f), Facing(-66f), new Vector3(3.2f, 2.4f, 0.6f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, -110f, 26f), Yaw(-110f), new Vector3(1.6f, 2.6f, 1.6f));
            Spawn(PropKind.Slope, PropMotion.Static, 0f, 0f, Around(playerPos, -78f, 14f), Yaw(-78f), new Vector3(6f, 2f, 4f));

            // ===== 后方（180° 方向）：矮墙 + 弹坑（凹陷掩体）+ 房屋 =====
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 152f, 16f), Yaw(152f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, -152f, 16f), Yaw(-152f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Crater, PropMotion.Static, 0f, 0f, Around(playerPos, 180f, 24f), Yaw(180f), new Vector3(6f, 0.7f, 6f));
            Spawn(PropKind.House, PropMotion.Static, 0f, 0f, Around(playerPos, 158f, 40f), Yaw(158f), new Vector3(9f, 5f, 7f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, 200f, 28f), Yaw(200f), new Vector3(1.6f, 3f, 1.6f));

            // ===== 环形散布：树 / 岩 / 山包，填满四周空地 =====
            ScatterRing(PropKind.Tree, playerPos, 10f, 34f, 14, new Vector3(0.8f, 3f, 0.8f));
            ScatterRing(PropKind.Rock, playerPos, 12f, 38f, 10, new Vector3(2f, 1.6f, 2f));
            ScatterRing(PropKind.Mound, playerPos, 18f, 40f, 4, new Vector3(7f, 1.8f, 7f));
        }

        /// <summary>
        /// 综合战场：四周密布障碍物（树/石/箱/坡/窗/坑/楼/包/夹缝 + 掩体/房屋/车辆/马），
        /// 靶型也由综合模式混编（站/蹲/趴/移动/攻击），用于"整体多样训练"。
        /// </summary>
        private void BuildComprehensive(Vector3 playerPos, float forward)
        {
            // ===== 前方靶区：矮墙三道 + 石柱（保留部分遮挡，近靶仍可直接打） =====
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, -36f, 14f), Yaw(-36f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 0f, 14f), Yaw(0f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Cover, PropMotion.Static, 0f, 0f, Around(playerPos, 36f, 14f), Yaw(36f), new Vector3(5f, 1.2f, 1f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, -22f, 20f), Yaw(-22f), new Vector3(1.5f, 3f, 1.5f));
            Spawn(PropKind.Obstacle, PropMotion.Static, 0f, 0f, Around(playerPos, 22f, 20f), Yaw(22f), new Vector3(1.5f, 3f, 1.5f));

            // ===== 大型遮挡与动态物 =====
            Spawn(PropKind.House, PropMotion.Static, 0f, 0f, Around(playerPos, -14f, 40f), Yaw(-14f), new Vector3(10f, 6f, 8f));
            Spawn(PropKind.House, PropMotion.Static, 0f, 0f, Around(playerPos, 165f, 36f), Yaw(165f), new Vector3(9f, 5.5f, 7f));
            // 2026-10-12 多车与上车坐车：车高从 1.6m 降到 1.1m（玩家跳跃 1m 可直接上），速度 4~6m/s。
            // 4 种运动轨迹：①慢速前后巡逻 ②中速前后巡逻（与 ① 形成速度差，便于比较"动态掩体移动速率"）③绕圈 ④快速绕圈。
            Spawn(PropKind.Vehicle, PropMotion.Patrol,   4f, 14f, Around(playerPos,  30f, 24f), Yaw( 30f), new Vector3(4f, 1.1f, 2.2f));
            Spawn(PropKind.Vehicle, PropMotion.Patrol,   6f, 12f, Around(playerPos, 210f, 26f), Yaw(210f), new Vector3(4f, 1.1f, 2.2f));
            Spawn(PropKind.Vehicle, PropMotion.Circular, 5f,  9f, Around(playerPos, 145f, 22f), Yaw(145f), new Vector3(4f, 1.1f, 2.2f));
            Spawn(PropKind.Vehicle, PropMotion.Circular, 7f,  7f, Around(playerPos, -55f, 20f), Yaw(-55f), new Vector3(4f, 1.1f, 2.2f));
            Spawn(PropKind.Horse, PropMotion.Circular, 8f, 10f, Around(playerPos, 0f, 32f), Yaw(0f), new Vector3(1f, 2f, 1f));
            Spawn(PropKind.Horse, PropMotion.Circular, 5f, 8f, Around(playerPos, 180f, 30f), Yaw(180f), new Vector3(1f, 2f, 1f));

            // ===== 可攀爬箱子（近处，方便抢占制高点） =====
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, -16f, 9f), Yaw(-16f), new Vector3(1.4f, 1.4f, 1.4f));
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, 20f, 12f), Yaw(20f), new Vector3(1.4f, 1.4f, 1.4f));
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, 100f, 11f), Yaw(100f), new Vector3(1.8f, 1.8f, 1.8f));
            Spawn(PropKind.Crate, PropMotion.Static, 0f, 0f, Around(playerPos, -130f, 12f), Yaw(-130f), new Vector3(1.6f, 1.6f, 1.6f));

            // ===== 形态多样件：坡道 / 楼梯 / 窗墙 / 夹缝 / 弹坑（四周各来一份以上） =====
            Spawn(PropKind.Slope, PropMotion.Static, 0f, 0f, Around(playerPos, -78f, 16f), Yaw(-78f), new Vector3(6f, 2f, 4f));
            Spawn(PropKind.Slope, PropMotion.Static, 0f, 0f, Around(playerPos, 128f, 18f), Yaw(128f), new Vector3(6f, 2f, 4f));

            Spawn(PropKind.Stairs, PropMotion.Static, 0f, 0f, Around(playerPos, 66f, 17f), Ascend(66f), new Vector3(3f, 1.5f, 2.4f));
            Spawn(PropKind.Stairs, PropMotion.Static, 0f, 0f, Around(playerPos, -118f, 20f), Ascend(-118f), new Vector3(3.4f, 1.8f, 2.6f));
            Spawn(PropKind.Stairs, PropMotion.Static, 0f, 0f, Around(playerPos, 180f, 22f), Ascend(180f), new Vector3(3f, 1.5f, 2.4f));

            Spawn(PropKind.Window, PropMotion.Static, 0f, 0f, Around(playerPos, -90f, 22f), Facing(-90f), new Vector3(4.2f, 2.4f, 0.5f));
            Spawn(PropKind.Window, PropMotion.Static, 0f, 0f, Around(playerPos, 90f, 24f), Facing(90f), new Vector3(4.2f, 2.4f, 0.5f));
            Spawn(PropKind.Window, PropMotion.Static, 0f, 0f, Around(playerPos, 145f, 26f), Facing(145f), new Vector3(3.6f, 2.4f, 0.5f));

            Spawn(PropKind.Crevice, PropMotion.Static, 0f, 0f, Around(playerPos, -66f, 19f), Facing(-66f), new Vector3(3.2f, 2.4f, 0.6f));
            Spawn(PropKind.Crevice, PropMotion.Static, 0f, 0f, Around(playerPos, 112f, 21f), Facing(112f), new Vector3(3.2f, 2.4f, 0.6f));
            Spawn(PropKind.Crevice, PropMotion.Static, 0f, 0f, Around(playerPos, -160f, 22f), Facing(-160f), new Vector3(3.2f, 2.4f, 0.6f));

            Spawn(PropKind.Crater, PropMotion.Static, 0f, 0f, Around(playerPos, -150f, 24f), Yaw(-150f), new Vector3(6f, 0.7f, 6f));
            Spawn(PropKind.Crater, PropMotion.Static, 0f, 0f, Around(playerPos, 60f, 28f), Yaw(60f), new Vector3(7f, 0.8f, 7f));
            Spawn(PropKind.Pit, PropMotion.Static, 0f, 0f, Around(playerPos, -30f, 28f), Yaw(-30f), new Vector3(4f, 0.1f, 4f));

            // ===== 环形散布：填满四周（树/岩/山包），不再只铺正前方一条带 =====
            ScatterRing(PropKind.Tree, playerPos, 8f, 36f, 18, new Vector3(0.8f, 3f, 0.8f));
            ScatterRing(PropKind.Rock, playerPos, 10f, 38f, 14, new Vector3(2f, 1.6f, 2f));
            ScatterRing(PropKind.Mound, playerPos, 16f, 40f, 6, new Vector3(6.5f, 1.7f, 6.5f));
            ScatterRing(PropKind.Cover, playerPos, 16f, 32f, 6, new Vector3(4f, 1.2f, 1f));
        }

        /// <summary>
        /// 以玩家为圆心、整圈（0~360°）随机撒一批同类型障碍。
        /// 旧实现只在正前方 ±14m 的横带里撒点，导致左右与身后完全空着。
        /// </summary>
        private void ScatterRing(PropKind kind, Vector3 playerPos, float minD, float maxD, int count, Vector3 scale)
        {
            for (int i = 0; i < count; i++)
            {
                float d = LayoutRandom(minD, maxD);
                // 均分扇区 + 区内抖动：避免纯随机出现"这一侧一个都没有"
                float baseAng = 360f / count * i;
                float ang = baseAng + LayoutRandom(-(180f / count) * 0.8f, (180f / count) * 0.8f);
                Spawn(kind, PropMotion.Static, 0f, 0f, Around(playerPos, ang, d), Yaw(ang), scale);
            }
        }

        /// <summary>以玩家为圆心的极坐标取点：0° = 玩家正前方(+Z)，顺时针为正（+90° 在右手侧）。</summary>
        private static Vector3 Around(Vector3 origin, float angleDeg, float dist)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            return origin + new Vector3(Mathf.Sin(a) * dist, 0f, Mathf.Cos(a) * dist);
        }

        /// <summary>绕 Y 旋转到指定方位（0° = 朝向 +Z），用于让墙面/掩体"横在"该方位上。</summary>
        private static Quaternion Yaw(float angleDeg) => Quaternion.Euler(0f, angleDeg, 0f);

        /// <summary>让物体的局部 +Z 指向圆心（玩家），窗墙/夹缝用：窗洞/缝口正面朝向玩家便于利用。
        /// 物体按 Around(ang, d) 摆在圆周上，朝向圆心即朝向 ang+180° 的方位角。</summary>
        private static Quaternion Facing(float angleDeg) => Yaw(angleDeg + 180f);

        /// <summary>楼梯上行方向：局部 +Z 指向远离玩家的方向（玩家从低处走向高处）。</summary>
        private static Quaternion Ascend(float angleDeg) => Yaw(angleDeg);

        private void Spawn(PropKind kind, PropMotion motion, float speed, float range, Vector3 pos, Vector3 scale)
            => Spawn(kind, motion, speed, range, pos, Quaternion.identity, scale);

        private void Spawn(PropKind kind, PropMotion motion, float speed, float range, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = (kind == PropKind.Horse)
                ? GameObject.CreatePrimitive(PrimitiveType.Capsule)
                : (kind == PropKind.Mound
                    ? GameObject.CreatePrimitive(PrimitiveType.Sphere)
                    : GameObject.CreatePrimitive(PrimitiveType.Cube));
            // 关键：把环境物分到 Environment 层，ShootingService 才会将其识别为"可挡弹的掩体/障碍"。
            // 若层未定义（NameToLayer 返回 -1）则保留默认层，避免非法层号。
            var envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) go.layer = envLayer;
            if (_parent != null) go.transform.SetParent(_parent);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.transform.rotation = rot;
            // 按类型上色，提升辨识度（掩体/障碍/房屋/车辆/马 一眼可辨），无需外部贴图。
            var rend = go.GetComponent<Renderer>();
            // 复用刚创建图元自带的默认材质改色，避免运行时 Shader.Find("Standard") 在构建后的
            // Player 里返回 null（构建只打包被资源引用到的着色器），导致 new Material(null) 抛
            // ArgumentNullException。SceneProp.Configure→ApplyLook 会按类型再用自有配色覆盖此色。
            if (rend != null) rend.material.color = PropColor(kind);
            // 所有环境物压低到地面（含马匹）：中心下移"实际半高"，消除悬浮。
            // Cube 基高 1 → 半高 = scale.y*0.5；Capsule（马）基高 2 → 半高 = scale.y*1.0。
            // 复合形态（窗墙/夹缝/楼梯/弹坑）以"原点=地面"自拼子件，y 归零即可。
            // 再下沉 0.01 使底面与地面（顶面 y=0）略有交叠，消除共面 Z-fighting。
            float halfH = (kind == PropKind.Horse) ? scale.y : scale.y * 0.5f;
            float y = SceneProp.IsGroundAnchored(kind) ? 0f : halfH - 0.01f;
            go.transform.position = new Vector3(pos.x, y, pos.z);

            var prop = go.AddComponent<SceneProp>();
            prop.Configure(kind, motion, speed, range, go.transform.position, rot);
            _props.Add(prop);
        }

        public void Clear()
        {
            foreach (var p in _props)
                if (p != null) Object.Destroy(p.gameObject);
            _props.Clear();
            // 立即清空可攀爬物登记（OnDestroy 在帧末才触发，避免过渡帧里 TryClimb 命中已销毁对象）
            SceneProp.ResetClimbables();
        }

        /// <summary>各环境物类型的基础色（无外部贴图时的辨识配色）。</summary>
        private static Color PropColor(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.Cover:    return new Color(0.55f, 0.50f, 0.40f); // 沙土矮墙
                case PropKind.Obstacle: return new Color(0.62f, 0.63f, 0.66f); // 石灰岩柱
                case PropKind.House:    return new Color(0.45f, 0.32f, 0.28f); // 砖红房屋
                case PropKind.Vehicle:  return new Color(0.30f, 0.42f, 0.70f); // 蓝漆车辆
                case PropKind.Horse:    return new Color(0.50f, 0.35f, 0.20f); // 棕马
                case PropKind.Tree:     return new Color(0.40f, 0.28f, 0.16f); // 树干棕
                case PropKind.Rock:     return new Color(0.50f, 0.50f, 0.52f); // 岩石灰
                case PropKind.Slope:    return new Color(0.55f, 0.55f, 0.60f); // 水泥坡
                case PropKind.Crate:    return new Color(0.60f, 0.42f, 0.20f); // 木箱
                case PropKind.Mound:    return new Color(0.42f, 0.38f, 0.26f); // 土丘
                case PropKind.Pit:      return new Color(0.08f, 0.08f, 0.10f); // 坑底暗
                case PropKind.Crater:   return new Color(0.42f, 0.36f, 0.28f); // 弹坑围堰土
                case PropKind.Stairs:   return new Color(0.58f, 0.58f, 0.62f); // 石阶
                case PropKind.Window:   return new Color(0.52f, 0.52f, 0.56f); // 窗墙灰
                case PropKind.Crevice:  return new Color(0.46f, 0.47f, 0.50f); // 夹缝墙灰
                default:                return Color.gray;
            }
        }
    }
}
