using System.Collections.Generic;
using FPS_Training.Data.Models;
using FPS_Training.Data.Persistence;
using UnityEngine;

namespace FPS_Training.Data
{
    /// <summary>
    /// 地图库（2026-10-19 自定义地图系统，见《自定义地图系统设计文档_20261019.md》）。
    ///
    /// 加载口径镜像 <see cref="ScenarioLibrary"/>：优先外置 `StreamingAssets/config/maps.json`
    /// （缺失/损坏/版本不符 → 回落内置表并告警，绝不黑屏）。
    /// 内置表（9 条）= ①standard / comprehensive 双旧布局的数据化转录（与 EnvironmentField 代码布局
    /// 逐值一致，门禁比对 prop 数防回归）②3 张新地图（desert_town / symmetric_range / ruin_outpost）
    /// ③4 套模板（arena / town / field / minimal_template，供人工复制修改后直接使用）。
    ///
    /// 自定义地图的用户路径（本期）：复制 `maps.template.json` 里的注释样例 → 存为 `maps.json`
    /// 修改参数 → 重启游戏即生效；外置文件一旦存在即整体接管地图库。
    /// </summary>
    public static class MapLibrary
    {
        private static List<MapDefinition> _all;

        /// <summary>当前生效的地图表（外置优先，回落内置）。启动后首次访问时加载一次。</summary>
        public static List<MapDefinition> All
        {
            get
            {
                if (_all != null) return _all;
                // 异步平台（WebGL/Android）：StreamingAssets 无法同步读，优先用启动预载结果
                // （见 ExternalConfigPreloader）；未预载到则回落内置表，绝不黑屏。
                if (StreamingAssetsReader.IsAsyncPlatform)
                {
                    _all = ExternalConfigCache.Maps ?? BuildBuiltin();
                    if (ExternalConfigCache.Maps == null)
                        Debug.LogWarning("[MapLibrary] 异步平台未预载到 maps.json，回落内置表");
                    return _all;
                }
                if (ExternalMapConfig.TryLoadFromFile(out var external, out var error))
                {
                    _all = external;
                }
                else
                {
                    if (error != null && !error.Contains("文件不存在"))
                        Debug.LogWarning($"[MapLibrary] 外置 maps.json 加载失败，回落内置表: {error}");
                    _all = BuildBuiltin();
                }
                return _all;
            }
        }

        /// <summary>按 ID 查找；找不到返回 null（调用方回落旧双布局）。</summary>
        public static MapDefinition Find(string id) =>
            string.IsNullOrEmpty(id) ? null : All.Find(m => m.Id == id);

        /// <summary>
        /// 适用于指定模式的地图（2026-10-20 地图下拉，设计文档 §7.1）：
        /// 排除模板条目（`*_template` 只是 maps.json 的复制源，不是能选的地图），
        /// 再按 MapDefinition.Modes 白名单过滤（Modes 为空 = 通用，恒入选）。
        /// 用途：训练库的地图下拉只列"对当前场景有意义的地图"。
        /// 找不到任何适用地图时返回空列表（调用方应回落到"随场景默认"），绝不抛异常。
        /// </summary>
        public static List<MapDefinition> ForMode(string modeId) => SelectForMode(All, modeId);

        /// <summary>
        /// 过滤的纯函数版本（不触碰"当前生效地图表"）：从给定列表里挑出适用于 modeId 的非模板地图。
        /// 拆出来是为了单测可确定性——直接测 <see cref="ForMode"/> 会被"用户放了 maps.json 没有"影响，
        /// 门禁断言应始终打在内置表上（与既有 CustomMapTests 一律用 BuildBuiltin 同口径）。
        /// </summary>
        public static List<MapDefinition> SelectForMode(IReadOnlyList<MapDefinition> source, string modeId)
        {
            var list = new List<MapDefinition>();
            if (source == null) return list;
            foreach (var m in source)
            {
                if (m == null || m.IsTemplate) continue;
                if (m.SupportsMode(modeId)) list.Add(m);
            }
            return list;
        }

        /// <summary>仅内置表（外置文件回落来源 / 门禁校验对象）。</summary>
        public static List<MapDefinition> BuildBuiltin()
        {
            var maps = new List<MapDefinition>
            {
                Standard(),
                Comprehensive(),
                DesertTown(),
                SymmetricRange(),
                RuinOutpost(),
                ArenaTemplate(),
                TownTemplate(),
                FieldTemplate(),
                MinimalTemplate(),
            };
            return maps;
        }

        // ---------- 内置布局：旧双布局的数据化转录（逐值对照 EnvironmentField.BuildStandard/BuildComprehensive） ----------

        /// <summary>标准竞技场（= BuildStandard，22 props + 3 scatter）。</summary>
        public static MapDefinition Standard()
        {
            var m = Base("standard", "标准竞技场", "正前靶区大量可直接射击的靶，其余三面补齐掩体与多样地形");
            P(m, "cover", -36, 14, 5, 1.2f, 1); P(m, "cover", 0, 14, 5, 1.2f, 1); P(m, "cover", 36, 14, 5, 1.2f, 1);
            P(m, "obstacle", -22, 20, 1.5f, 3, 1.5f); P(m, "obstacle", 22, 20, 1.5f, 3, 1.5f);
            P(m, "house", -14, 40, 10, 6, 8);
            P(m, "vehicle", 30, 24, 4, 1.6f, 2.2f, "patrol", 6, 14);
            // 2026-10-14：巡环马挪到 120°（右后侧），巡环轨迹完全避开 ±70° 靶生成扇形（防挡靶/挡弹）
            P(m, "horse", 120, 32, 1, 2, 1, "circular", 8, 10);
            P(m, "cover", 90, 20, 6, 1.2f, 1);
            P(m, "crate", 78, 11, 1.4f, 1.4f, 1.4f); P(m, "crate", 102, 13, 1.8f, 1.8f, 1.8f);
            P(m, "stairs", 66, 17, 3, 1.5f, 2.4f);
            P(m, "mound", 108, 22, 6, 1.6f, 6);
            P(m, "window", -90, 22, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "crevice", -66, 19, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "obstacle", -110, 26, 1.6f, 2.6f, 1.6f);
            P(m, "slope", -78, 14, 6, 2, 4);
            P(m, "cover", 152, 16, 5, 1.2f, 1); P(m, "cover", -152, 16, 5, 1.2f, 1);
            P(m, "crater", 180, 24, 6, 0.7f, 6);
            P(m, "house", 158, 40, 9, 5, 7);
            P(m, "obstacle", 200, 28, 1.6f, 3, 1.6f);
            S(m, "tree", 10, 34, 14, 0.8f, 3, 0.8f);
            S(m, "rock", 12, 38, 10, 2, 1.6f, 2);
            S(m, "mound", 18, 40, 4, 7, 1.8f, 7);
            return m;
        }

        /// <summary>综合战场（= BuildComprehensive，31 props + 4 scatter）。</summary>
        public static MapDefinition Comprehensive()
        {
            var m = Base("comprehensive", "综合战场", "四周密布障碍物，靶型由综合模式混编，整体多样训练");
            // 前方靶区：矮墙三道 + 石柱（保留部分遮挡，近靶仍可直接打）
            P(m, "cover", -36, 14, 5, 1.2f, 1); P(m, "cover", 0, 14, 5, 1.2f, 1); P(m, "cover", 36, 14, 5, 1.2f, 1);
            P(m, "obstacle", -22, 20, 1.5f, 3, 1.5f); P(m, "obstacle", 22, 20, 1.5f, 3, 1.5f);
            // 大型遮挡与动态物（车高 1.1m 可跳上，4 种运动轨迹形成速度差）
            P(m, "house", -14, 40, 10, 6, 8);
            P(m, "house", 165, 36, 9, 5.5f, 7);
            P(m, "vehicle", 30, 24, 4, 1.1f, 2.2f, "patrol", 4, 14);
            P(m, "vehicle", 210, 26, 4, 1.1f, 2.2f, "patrol", 6, 12);
            P(m, "vehicle", 145, 22, 4, 1.1f, 2.2f, "circular", 5, 9);
            P(m, "vehicle", -55, 20, 4, 1.1f, 2.2f, "circular", 7, 7);
            P(m, "horse", 0, 32, 1, 2, 1, "circular", 8, 10);
            P(m, "horse", 180, 30, 1, 2, 1, "circular", 5, 8);
            // 可攀爬箱子（近处，方便抢占制高点）
            P(m, "crate", -16, 9, 1.4f, 1.4f, 1.4f); P(m, "crate", 20, 12, 1.4f, 1.4f, 1.4f);
            P(m, "crate", 100, 11, 1.8f, 1.8f, 1.8f); P(m, "crate", -130, 12, 1.6f, 1.6f, 1.6f);
            // 形态多样件：坡道 / 楼梯 / 窗墙 / 夹缝 / 弹坑
            P(m, "slope", -78, 16, 6, 2, 4); P(m, "slope", 128, 18, 6, 2, 4);
            P(m, "stairs", 66, 17, 3, 1.5f, 2.4f);
            P(m, "stairs", -118, 20, 3.4f, 1.8f, 2.6f);
            P(m, "stairs", 180, 22, 3, 1.5f, 2.4f);
            P(m, "window", -90, 22, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", 90, 24, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", 145, 26, 3.6f, 2.4f, 0.5f, faceCenter: true);
            P(m, "crevice", -66, 19, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "crevice", 112, 21, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "crevice", -160, 22, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "crater", -150, 24, 6, 0.7f, 6);
            P(m, "crater", 60, 28, 7, 0.8f, 7);
            P(m, "pit", -30, 28, 4, 0.1f, 4);
            // 环形散布：填满四周，不再只铺正前方一条带
            S(m, "tree", 8, 36, 18, 0.8f, 3, 0.8f);
            S(m, "rock", 10, 38, 14, 2, 1.6f, 2);
            S(m, "mound", 16, 40, 6, 6.5f, 1.7f, 6.5f);
            S(m, "cover", 16, 32, 6, 4, 1.2f, 1);
            return m;
        }

        // ---------- 3 张新地图（设计文档 §5） ----------

        /// <summary>沙漠小镇：正西房屋群形成窄巷（CQB），正前开阔靶区；配 2 台车辆一静一动堵巷口。</summary>
        public static MapDefinition DesertTown()
        {
            // 城镇 CQB：房屋群 + 窄巷 + 掩体密集 → 综合战术 / 乱斗 / 人质救援
            var m = Base("desert_town", "沙漠小镇", "正西房屋群形成窄巷，正前开阔靶区，车辆堵巷口",
                "comprehensive,skirmish,hostage");
            // 正西房屋群（-90°~-140°）形成窄巷：房屋 + 窗墙 + 夹缝
            P(m, "house", -95, 36, 9, 5, 7);
            P(m, "house", -110, 42, 10, 6, 8);
            P(m, "house", -125, 38, 8, 5, 7);
            P(m, "house", -140, 44, 9, 6, 8);
            P(m, "window", -100, 30, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", -130, 32, 3.6f, 2.4f, 0.5f, faceCenter: true);
            P(m, "crevice", -112, 26, 3.2f, 2.4f, 0.6f, faceCenter: true);
            // 正前 0°±40° 开阔靶区仅矮墙两道（部分遮挡）
            P(m, "cover", 0, 16, 5, 1.2f, 1);
            P(m, "cover", 30, 14, 5, 1.2f, 1);
            // 车辆 2 台一静一动堵巷口
            P(m, "vehicle", -78, 24, 4, 1.1f, 2.2f);
            P(m, "vehicle", -60, 30, 4, 1.1f, 2.2f, "patrol", 5, 12);
            // 东南侧辅助地形：楼梯 + 木箱（抢占制高点）
            P(m, "stairs", 45, 20, 3, 1.5f, 2.4f);
            P(m, "crate", 10, 10, 1.4f, 1.4f, 1.4f);
            P(m, "crate", -40, 12, 1.6f, 1.6f, 1.6f);
            P(m, "obstacle", 70, 26, 1.5f, 3, 1.5f);
            // 环形散布以岩石为主，树稀疏（荒漠感）
            S(m, "rock", 12, 40, 16, 2, 1.6f, 2);
            S(m, "tree", 15, 38, 6, 0.8f, 3, 0.8f);
            return m;
        }

        /// <summary>对称靶场：全周每 60° 一组「矮墙+石柱+木箱」，无动态物——最接近纯 aim 的干净环境。</summary>
        public static MapDefinition SymmetricRange()
        {
            // 无掩体的干净场：只给纯瞄准类模式（乱斗在无掩体场地会退化成站桩对枪）
            var m = Base("symmetric_range", "对称靶场", "全周对称三件套，无动态物，纯瞄准环境",
                "static,flick,track,longrange,reflex");
            for (var i = 0; i < 6; i++)
            {
                var a = i * 60f;
                P(m, "cover", a, 18, 5, 1.2f, 1);
                P(m, "obstacle", a + 25, 26, 1.5f, 3, 1.5f);
                P(m, "crate", a - 20, 12, 1.6f, 1.6f, 1.6f);
            }
            // 对角楼梯 + 两侧窗墙（少量多样件）
            P(m, "stairs", 30, 24, 3, 1.5f, 2.4f);
            P(m, "stairs", 210, 24, 3, 1.5f, 2.4f);
            P(m, "window", 90, 28, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", 270, 28, 4.2f, 2.4f, 0.5f, faceCenter: true);
            S(m, "tree", 12, 36, 8, 0.8f, 3, 0.8f);
            return m;
        }

        /// <summary>废墟前哨：弹坑/土丘起伏地形为主，车辆 3 台 + 马 2 匹多速巡环，障碍密度高、视线碎。</summary>
        public static MapDefinition RuinOutpost()
        {
            // 视线碎 + 掩体多：综合战术 / 乱斗 / 人质救援
            var m = Base("ruin_outpost", "废墟前哨", "弹坑土丘起伏地形，车辆与马匹多速巡环，视线碎",
                "comprehensive,skirmish,hostage");
            // 起伏地形：弹坑 ×3 + 土丘 ×5
            P(m, "crater", 0, 24, 7, 0.8f, 7);
            P(m, "crater", 130, 26, 6, 0.7f, 6);
            P(m, "crater", -120, 22, 6, 0.7f, 6);
            P(m, "mound", 30, 34, 6, 1.6f, 6);
            P(m, "mound", 160, 30, 7, 1.8f, 7);
            P(m, "mound", 250, 28, 6, 1.6f, 6);
            P(m, "mound", -60, 36, 7, 1.7f, 7);
            P(m, "mound", 100, 20, 5, 1.5f, 5);
            // 废墟窗墙 ×2
            P(m, "window", -90, 25, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", 75, 27, 4.2f, 2.4f, 0.5f, faceCenter: true);
            // 动态物：车辆 3 台（2 巡 1 绕）+ 马 2 匹对角巡环
            P(m, "vehicle", -30, 22, 4, 1.1f, 2.2f, "patrol", 5, 14);
            P(m, "vehicle", 140, 24, 4, 1.1f, 2.2f, "patrol", 4, 12);
            P(m, "vehicle", 215, 22, 4, 1.1f, 2.2f, "circular", 6, 10);
            P(m, "horse", 45, 32, 1, 2, 1, "circular", 8, 10);
            P(m, "horse", 225, 30, 1, 2, 1, "circular", 7, 9);
            // 掩体与石柱（视线碎）
            P(m, "cover", -15, 12, 5, 1.2f, 1); P(m, "cover", 60, 14, 5, 1.2f, 1);
            P(m, "cover", -105, 16, 5, 1.2f, 1); P(m, "cover", 185, 18, 5, 1.2f, 1);
            P(m, "obstacle", -45, 20, 1.5f, 3, 1.5f); P(m, "obstacle", 15, 30, 1.5f, 3, 1.5f);
            P(m, "obstacle", 120, 18, 1.5f, 3, 1.5f);
            S(m, "rock", 10, 36, 12, 2, 1.6f, 2);
            S(m, "tree", 12, 40, 10, 0.8f, 3, 0.8f);
            S(m, "mound", 18, 40, 4, 6, 1.6f, 6);
            return m;
        }

        // ---------- 4 套模板（设计文档 §6，复制源，不出现在场景浏览器） ----------

        /// <summary>arena_template：四周对称竞技场骨架（按 90° 四组掩体，可自行加密）。</summary>
        public static MapDefinition ArenaTemplate()
        {
            var m = Base("arena_template", "竞技场模板", "四周对称骨架：每 90° 一组矮墙+石柱，可按 45° 插值加密");
            P(m, "cover", 0, 16, 5, 1.2f, 1); P(m, "cover", 90, 16, 5, 1.2f, 1);
            P(m, "cover", 180, 16, 5, 1.2f, 1); P(m, "cover", 270, 16, 5, 1.2f, 1);
            P(m, "obstacle", 45, 24, 1.5f, 3, 1.5f); P(m, "obstacle", 135, 24, 1.5f, 3, 1.5f);
            P(m, "obstacle", 225, 24, 1.5f, 3, 1.5f); P(m, "obstacle", 315, 24, 1.5f, 3, 1.5f);
            P(m, "stairs", 60, 18, 3, 1.5f, 2.4f);
            P(m, "stairs", 240, 18, 3, 1.5f, 2.4f);
            S(m, "tree", 10, 34, 12, 0.8f, 3, 0.8f);
            S(m, "rock", 12, 36, 8, 2, 1.6f, 2);
            return m;
        }

        /// <summary>town_template：城镇窄巷骨架（房屋群 + 窗墙/夹缝 faceCenter=true，可调 angle/dist/size）。</summary>
        public static MapDefinition TownTemplate()
        {
            var m = Base("town_template", "城镇模板", "房屋群窄巷骨架：调房屋 angle/dist/size 与窗墙夹缝位置");
            P(m, "house", -100, 40, 10, 6, 8);
            P(m, "house", -140, 38, 9, 5, 7);
            P(m, "house", 160, 42, 10, 6, 8);
            P(m, "window", -90, 28, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "window", 120, 26, 4.2f, 2.4f, 0.5f, faceCenter: true);
            P(m, "crevice", -115, 30, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "crevice", 75, 22, 3.2f, 2.4f, 0.6f, faceCenter: true);
            P(m, "vehicle", 30, 22, 4, 1.1f, 2.2f);
            S(m, "rock", 12, 38, 8, 2, 1.6f, 2);
            return m;
        }

        /// <summary>field_template：野战起伏地形骨架（弹坑/土丘/坡 + 动态物，可调数量与直径）。</summary>
        public static MapDefinition FieldTemplate()
        {
            var m = Base("field_template", "野战模板", "起伏地形骨架：弹坑/土丘/坡数量直径 + 动态物 speed/range");
            P(m, "crater", 0, 22, 7, 0.8f, 7);
            P(m, "crater", 120, 24, 6, 0.7f, 6);
            P(m, "crater", -120, 24, 6, 0.7f, 6);
            P(m, "mound", 30, 34, 6, 1.6f, 6);
            P(m, "mound", 150, 32, 7, 1.8f, 7);
            P(m, "mound", 270, 30, 6, 1.6f, 6);
            P(m, "mound", -75, 36, 7, 1.7f, 7);
            P(m, "slope", 60, 18, 6, 2, 4);
            P(m, "slope", -60, 18, 6, 2, 4);
            P(m, "vehicle", 90, 26, 4, 1.1f, 2.2f, "patrol", 5, 14);
            P(m, "horse", 180, 30, 1, 2, 1, "circular", 8, 10);
            S(m, "rock", 10, 36, 12, 2, 1.6f, 2);
            S(m, "mound", 16, 40, 5, 6, 1.6f, 6);
            return m;
        }

        /// <summary>minimal_template：近空白场（仅四面矮墙），自定义地图起步的推荐起点。</summary>
        public static MapDefinition MinimalTemplate()
        {
            var m = Base("minimal_template", "空白场模板", "近空白场（四面矮墙），自定义地图起步推荐起点");
            P(m, "cover", 0, 12, 5, 1.2f, 1);
            P(m, "cover", 90, 12, 5, 1.2f, 1);
            P(m, "cover", 180, 12, 5, 1.2f, 1);
            P(m, "cover", 270, 12, 5, 1.2f, 1);
            return m;
        }

        // ---------- 组装小工具 ----------

        /// <summary>
        /// 组装骨架。modes = 适用模式白名单（逗号分隔）；null/空 = 全模式通用。
        /// 通用 = 旧行为：既有的 standard/comprehensive 两布局不限制模式，任何场景都能选。
        /// </summary>
        private static MapDefinition Base(string id, string name, string desc, string modes = null) =>
            new MapDefinition
            {
                Id = id, DisplayName = name, Description = desc,
                Author = "FPS_Training Tool", Modes = modes ?? ""
            };

        private static void P(MapDefinition m, string kind, float angle, float dist,
            float sx, float sy, float sz, string motion = "static", float speed = 0f, float range = 0f,
            bool faceCenter = false) =>
            m.Props.Add(new MapProp
            {
                Kind = kind, Motion = motion, Speed = speed, Range = range,
                Angle = angle, Dist = dist, FaceCenter = faceCenter, Size = new[] { sx, sy, sz },
            });

        private static void S(MapDefinition m, string kind, float minDist, float maxDist, int count,
            float sx, float sy, float sz) =>
            m.Scatter.Add(new MapScatter { Kind = kind, MinDist = minDist, MaxDist = maxDist, Count = count, Size = new[] { sx, sy, sz } });
    }
}
