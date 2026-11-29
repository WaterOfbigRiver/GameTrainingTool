using System.Collections.Generic;
using System.Reflection;
using FPS_Training.Data;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 内置译文完整性门禁（T6）：
    /// - 14 种语言全注册；13 个内置语言包条目数两两相等——此前"每语言包条目数必须相等"
    ///   只靠人工纪律（在 5,800 行单文件里同步 14 处），漏一处即表现为"切到某语言该按钮显示中文源"；
    /// - 各语言键集与英文基线完全一致（兜住"数量相等但键错位/漏键"的情况）；
    /// - 任何键重复都会在字典静态初始化时抛 TypeInitializationException，本 fixture 触碰字典即暴露。
    /// 条目数/键集一律反射读取 Builtin* 静态字段（RegisterLanguage 只向 _dicts 拷贝条目、
    /// 玩家 LangDir 语言包也只并入 _dicts）——保证测的是编译期内置数据，不受本机玩家包导入影响。
    /// </summary>
    [TestFixture]
    public class LocalizationTests
    {
        /// <summary>语言码 → 内置字典字段名（partial 拆分文件 Data/Localization/Localization.*.cs）</summary>
        private static readonly Dictionary<string, string> BuiltinFields = new Dictionary<string, string>
        {
            { "en", "BuiltinEn" },
            { "zh-TW", "BuiltinZhTW" },
            { "ja", "BuiltinJa" },
            { "ko", "BuiltinKo" },
            { "ru", "BuiltinRu" },
            { "de", "BuiltinDe" },
            { "fr", "BuiltinFr" },
            { "pt-BR", "BuiltinPtBr" },
            { "es", "BuiltinEs" },
            { "it", "BuiltinIt" },
            { "nl", "BuiltinNl" },
            { "pl", "BuiltinPl" },
            { "tr", "BuiltinTr" },
        };

        // 429 = 420 + M2 游戏预设联动 9 条（选择器标签复用引导页已有 key「目标游戏」）；
        // 434 = 429 + M3 细粒度瞄准数据 5 条（结算指标行 + 趋势按钮 平滑度/角速度 + 趋势标题 ×2，得分复用已有 key）；
        // 442 = 434 + 帮助/FAQ 页 8 条（标题/引导/三条误区 各 标题+正文，短板 #19 / 主线 B）；
        // 449 = 442 + UI 字体套 7 条（按钮「UI 字体」+ 六套显示名 现代黑体/古典宋体/日式明朝/
        // 像素复古/繁体黑体/韩文黑体）——0.4.0 收敛纯内置套：黑/宋/明/像素/繁五套 + 韩文
        // 联动专用套（切韩文 UI 自动切它，语言切离自动回默认）。
        // 450 = 449 + 结算面板计划串场按钮「下一步」1 条（2026-10-18）。
        // 452 = 450 + 自测六项目版 1 条（「六维均取自最近一次标准化自测。」）+ 成绩列表截断提示
        // 1 条（「已显示最近 {0} 局…」，2026-10-18）；轮次标题与开始提示为原地替换不增减。
        // 454 = 452 + 自测中断部分成绩 2 条（「部分完成 {0}/{1} 轮」摘要标注 +
        // 「最近一次自测为部分完成…」诊断前缀，2026-10-18）。
        // 487 = 454 + 漏翻补齐 33 条（2026-10-19）：主菜单「帮助」、武器名「手枪/匕首」（weapons.json
        // displayName 经 CreateText/CreateButton/SetWeapon 走 Tr）、姿态 蹲/趴、设置页「重置/重置默认」、
        // 关于页版本行占位 key「版本 {0} · Unity {1}」、屏幕诊断条与输入 DiagLine 全部标签
        // （聚焦/锁/光标可见/隐藏/增量/轴/未锁定/像素兜底/路径/准星α/被藏!/激活/会话/热度/后坐/散布/
        // input:未就绪/[F7隐藏 F11快照]）及视角路径值（未锁定(视角门控)/PROBE×3/SWITCH/ZERO/
        // PIXEL 回中）。其余修复为代码侧漏包 Tr 或键名尾随 \n 查不到，不增减条目。
        // 493 = 487 + 三张新地图场景 6 条（2026-10-19 自定义地图系统）：场景名「综合战术·沙漠小镇/
        // 对称靶场/废墟前哨」+ 各自描述（ScenarioLibrary 与 scenarios.json 同步绑定 MapId）。
        // 新增文案时需同步全部语言并更新此基线。
        // 494 = 493 + 训练库人质局劫匪人数步进控件 1 条（2026-10-20，仅人质场景显示）。
        // 508 = 494 + 战术对抗系统 14 条（2026-10-20）：
        // 513 = 508 + 子弹盒背包系统 5 条（2026-10-22）：子弹盒 {0} / 使用子弹盒 +{0} / 没有子弹盒了 /
        //     子弹已满，子弹盒作废 / 近战武器无需子弹。13 个语言包各 +5，故总数 +5 而非 +5×13。
        //   短键 11 条（地图 / 随场景默认 / 「手雷 {0} · 烟雾 {1}」/「⚠ 手雷！」/ 没有手雷了 /
        //     没有烟雾弹了 / 这个角度扔不出去 /「击杀 {0} · 手雷 {1}」/ 战术对抗·新兵场 / 老兵场 / 精英场）
        //   + 三条乱斗场景描述（全员战术敌人…）。13 个语言包各 +14，故总数 +14 而非 +14×13。
        private const int BaselineEntryCount = 513;

        [Test]
        public void All_14_Languages_Supported()
        {
            var langs = Localization.SupportedLanguages;
            Assert.AreEqual(14, langs.Length, $"应注册 14 种语言，实际 {langs.Length}");
            Assert.IsTrue(Localization.IsSupported(Localization.SourceLanguage), "源语言 zh-CN 应始终可用");
            foreach (var pair in BuiltinFields)
                Assert.IsTrue(Localization.IsSupported(pair.Key), $"内置语言 {pair.Key} 应已注册");
            // 源语言 key 即译文、无内置字典；玩家导入 zh-CN 包后 EntryCount 会 >0（运行时行为，不做硬断言）
        }

        [Test]
        public void Builtin_EntryCounts_AllEqual()
        {
            int expected = -1;
            foreach (var pair in BuiltinFields)
            {
                var dict = BuiltinDict(pair.Key);
                Assert.IsTrue(dict != null, $"语言 {pair.Key} 内置字典字段缺失（partial 拆分文件被误删？）");
                int n = dict.Count;
                Assert.IsTrue(n > 0, $"语言 {pair.Key} 内置条目数应 > 0");
                if (expected < 0) expected = n;
                Assert.AreEqual(expected, n, $"语言 {pair.Key} 内置条目数({n})与其他语言({expected})不一致");
            }
            Assert.AreEqual(BaselineEntryCount, expected,
                "内置条目基线数：新增 UI 文案时须在全部语言包同步补充后再改此基线");
        }

        [Test]
        public void Builtin_KeySets_MatchEnBaseline()
        {
            var baseline = BuiltinDict("en");
            Assert.IsTrue(baseline != null && baseline.Count == BaselineEntryCount,
                $"英文基线键集应为 {BaselineEntryCount} 条");
            foreach (var pair in BuiltinFields)
            {
                if (pair.Key == "en") continue;
                var keys = BuiltinDict(pair.Key);
                Assert.IsTrue(keys != null, $"语言 {pair.Key} 内置字典字段缺失（partial 拆分文件被误删？）");
                Assert.AreEqual(baseline.Count, keys.Count, $"语言 {pair.Key} 键数与英文基线不一致");
                foreach (var key in baseline.Keys)
                    Assert.IsTrue(keys.ContainsKey(key), $"语言 {pair.Key} 缺键: {key}");
            }
        }

        [Test]
        public void Tr_SwitchesAndFallsBack()
        {
            try
            {
                Localization.SetLanguage("en");
                Assert.AreEqual("Settings", Localization.Tr("设置"));
                Localization.SetLanguage("ja");
                Assert.AreEqual("完了", Localization.Tr("完成"));
                // 未登记的 key 原样返回（缺译不崩）
                Assert.AreEqual("未登记的文案键XYZ", Localization.Tr("未登记的文案键XYZ"));
            }
            finally
            {
                Localization.SetLanguage(Localization.SourceLanguage);
                Assert.AreEqual("设置", Localization.Tr("设置"));
            }
        }

        /// <summary>
        /// 2026-10-19 漏翻补齐回归门禁：此前屏幕诊断条 / HUD 武器名 / 主菜单「帮助」等
        /// 33 处文案缺键，切英文后仍显示中文。本用例保证这批 key 在全部非源语言下
        /// 均已登记（Tr 不回退中文源），防止后续再漏。
        /// </summary>
        [Test]
        public void I18n_Fix_Batch_Of_33_Keys_Registered_In_AllLanguages()
        {
            var keys = new[]
            {
                "帮助", "手枪", "匕首", "姿态: 蹲", "姿态: 趴", "重置", "重置默认",
                "版本 {0} · Unity {1}", "input:未就绪", "准星α", "被藏!", "激活", "会话",
                "热度", "后坐", "散布", "[F7隐藏 F11快照]", "聚焦", "锁", "光标可见",
                "隐藏", "增量", "轴", "未锁定", "像素兜底", "路径", "未锁定(视角门控)",
                "PROBE(未见位移，回锁定)", "PROBE(解锁探测 剩{0}帧)",
                "SWITCH(轴失效，下一帧起用像素差值)",
                "PROBE(零轴 {0} 帧 -> 隐形解锁探测 {1} 帧)",
                "ZERO(零轴 {0} 帧；指针未动属正常，不切模式)", "PIXEL(None 回中 #{0})",
            };
            try
            {
                foreach (var lang in new[] { "en", "zh-TW", "ja", "ko", "ru", "de", "fr", "pt-BR", "es", "it", "nl", "pl", "tr" })
                {
                    var dict = BuiltinDict(lang);
                    Assert.IsTrue(dict != null, $"语言 {lang} 内置字典缺失");
                    foreach (var key in keys)
                        Assert.IsTrue(dict.ContainsKey(key), $"语言 {lang} 漏译 key: {key}");
                }
                // 抽样验证译文确实生效（非回退中文源）
                Localization.SetLanguage("en");
                Assert.AreEqual("Help", Localization.Tr("帮助"));
                Assert.AreEqual("Pistol", Localization.Tr("手枪"));
                Assert.AreEqual("Knife", Localization.Tr("匕首"));
                Assert.AreEqual("Stance: Prone", Localization.Tr("姿态: 趴"));
                Assert.IsTrue(Localization.Tr("[F7隐藏 F11快照]") == "[F7 Hide F11 Snapshot]");
            }
            finally
            {
                Localization.SetLanguage(Localization.SourceLanguage);
            }
        }

        /// <summary>
        /// F5 i18n 回归门禁（2026-10-21）：ScenarioBrowserView / CountdownView / StatsPanelView.List
        /// 共 18 处 UI 字面量在 d3b087c 包裹 Localization.Tr。经核对，这 18 个 key 的 13 语言译文
        /// 此前已随内置语言包（baseline 508）在全部非源语言登记完毕——即 F5 的「13 语言补 key」
        /// 实际早已完成，d3b087c 只是把代码从硬编码中文切到调用既有 Tr()。本用例锁定这 18 个 key
        /// 在 13 语言下均登记且译文非空（Tr 不回落中文源），防后续手滑清空/删除某语言译文导致切语言露中文。
        /// </summary>
        [Test]
        public void F5_I18n_Keys_Registered_In_AllLanguages()
        {
            var keys = new[]
            {
                "取消返回", "训练库", "全部", "点击定位", "快速甩枪", "跟枪", "微操", "综合战术",
                "该分类下暂无训练任务", "选择一个训练", "点击左侧任务查看说明。", "劫匪人数",
                "开始训练", "本地排行", "返回主菜单",
                "暂无数据可导出", "暂无训练记录", "该模式下暂无记录",
            };
            try
            {
                foreach (var lang in new[] { "en", "zh-TW", "ja", "ko", "ru", "de", "fr", "pt-BR", "es", "it", "nl", "pl", "tr" })
                {
                    Localization.SetLanguage(lang);
                    var dict = BuiltinDict(lang);
                    Assert.IsTrue(dict != null, $"语言 {lang} 内置字典缺失");
                    foreach (var key in keys)
                    {
                        Assert.IsTrue(dict.ContainsKey(key), $"语言 {lang} 漏译 F5 key: {key}");
                        // 译文必须非空（空译文会被 Tr 回落中文源，等同缺译）
                        var tr = Localization.Tr(key);
                        Assert.IsFalse(string.IsNullOrEmpty(tr), $"语言 {lang} F5 key 译文为空: {key}");
                        // 「≠中文源」仅对异形文字语言判定：zh-TW/ja 存在简繁/中日同形词
                        // （如 zh-TW 的 取消返回/全部/微操 译文与源文逐字相同），是合法现象，
                        // 口径与 All_Translations_NonEmpty 的 CJK 门禁注释一致（2026-10-22 修误报）。
                        if (lang != "zh-TW" && lang != "ja")
                            Assert.AreNotEqual(key, tr, $"语言 {lang} F5 key 仍回落中文源: {key}");
                    }
                }
                // 抽样验证英文译文确实生效（非回退中文）
                Localization.SetLanguage("en");
                Assert.AreEqual("Comprehensive Tactics", Localization.Tr("综合战术"));
                Assert.AreEqual("Select a Training", Localization.Tr("选择一个训练"));
                Assert.AreEqual("No training tasks in this category", Localization.Tr("该分类下暂无训练任务"));
                Assert.AreEqual("Click a task on the left to see details.", Localization.Tr("点击左侧任务查看说明。"));
                Assert.AreEqual("No records for this mode", Localization.Tr("该模式下暂无记录"));
                Assert.AreEqual("Terrorists", Localization.Tr("劫匪人数"));
            }
            finally
            {
                Localization.SetLanguage(Localization.SourceLanguage);
            }
        }

        /// <summary>
        /// 全矩阵补全门禁（2026-10-21 后续）：在既有"条数相等 / 键集一致 / 33+18 条逐值抽查"之上，
        /// 把校验扩到 13 个非源语言包 × 508 条 key 的整张矩阵：
        /// 1) 每值必须非空（空值会被 Tr 回落中文源，等同漏译）——这是真正会导致"切语言露中文"的风险；
        /// 2) 非 CJK 目标语言（en/de/fr/es/it/nl/pl/pt-BR/ru/tr）的译文不得含任何 CJK 字符，
        ///    即不得把中文源文案误填进非中文包。注意：MA3/MA5/DPI/CS2/VALORANT/cm/360 等"本身就是
        ///    拉丁/符号"的中性 key 值==键是合法现象，zh-TW/ja 的"返回/命中率/低中高"等是简繁/中日
        ///    同形汉字，本就相同——故不能简单用 value!=key 判，必须按"非 CJK 包禁止出现 CJK"判。
        /// 此前只有条数/键集/抽样三道闸，漏译值（空或误填中文）逃得过去。
        /// </summary>
        [Test]
        public void All_Translations_NonEmpty_And_NoCjk_In_NonCjkPacks()
        {
            var cjkLangs = new HashSet<string> { "ja", "ko", "zh-TW" };
            foreach (var pair in BuiltinFields)
            {
                var dict = BuiltinDict(pair.Key);
                Assert.IsTrue(dict != null, $"语言 {pair.Key} 内置字典缺失");
                foreach (var kv in dict)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(kv.Value),
                        $"语言 {pair.Key} 译文为空（将回落中文源）: key={kv.Key}");
                    if (!cjkLangs.Contains(pair.Key))
                        Assert.IsFalse(ContainsCjk(kv.Value),
                            $"语言 {pair.Key} 译文含 CJK（疑似中文源误填）: key={kv.Key} val={kv.Value}");
                }
            }
        }

        [Test]
        public void BrowserJsonImport_ValidatesCodeAndOverridesBuiltin()
        {
            var originalLanguage = Localization.CurrentLanguage;
            var originalPack = Localization.ExportPack("en");
            try
            {
                Assert.Throws<System.ArgumentException>(() => Localization.ImportLangPackFromJson("../en", "{}"));
                Assert.Throws<System.Exception>(() => Localization.ImportLangPackFromJson("en", "{"));
                const string json = "{\"__name__\":\"English Test\",\"keys\":[\"设置\"],\"values\":[\"Settings Test\"]}";
                Assert.AreEqual("en", Localization.ImportLangPackFromJson("en", json));
                Assert.AreEqual("English Test", Localization.LanguageDisplayName("en"));
                Localization.SetLanguage("en");
                Assert.AreEqual("Settings Test", Localization.Tr("设置"));
            }
            finally
            {
                Localization.ImportLangPackFromJson("en", originalPack);
                Localization.SetLanguage(originalLanguage);
            }
        }

        private static bool ContainsCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var c in s)
            {
                var cp = (int)c;
                if ((cp >= 0x3000 && cp <= 0x303F) ||   // CJK 符号和标点
                    (cp >= 0x3400 && cp <= 0x9FFF) ||   // CJK 扩展 A / 统一表意
                    (cp >= 0xF900 && cp <= 0xFAFF) ||   // 兼容表意
                    (cp >= 0xFF00 && cp <= 0xFFEF))     // 全角字符
                    return true;
            }
            return false;
        }

        private static Dictionary<string, string> BuiltinDict(string lang)
        {
            var field = typeof(Localization).GetField(BuiltinFields[lang],
                BindingFlags.NonPublic | BindingFlags.Static);
            return field?.GetValue(null) as Dictionary<string, string>;
        }
    }
}
