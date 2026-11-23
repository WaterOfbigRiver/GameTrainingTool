using UnityEngine;

namespace FPS_Training.UI
{
    /// <summary>
    /// UI 主题：统一字体（内置字体套 + 中文回退链）与配色板
    /// 所有视图/控件通过此类取色取字体，避免硬编码
    /// </summary>
    public static class UITheme
    {
        // ===== 字体套（Font Pack）=====
        // 一套 = 同一家族多字重按"角色"分工（正文/标题），全部取自
        // 「免费商用字体」目录（SIL OFL 授权，可随游戏商业分发），字体文件位于
        // Resources/Fonts/（随包内置，离线可用）；许可证见同目录 LICENSE-*.txt。
        // 商业发行约束：不使用操作系统字体栈（OS 字体授权不可随游戏分发且效果不可控），
        // 六套均为纯内置字体。各套正文/标题全角色切换，差异肉眼立辨。
        public class FontPack
        {
            public string Id;        // 套 id（持久化于 GameSettings.UiFontPackId）
            public string NameKey;   // 下拉显示名（中文源文案 key，走 Localization）
            public string BodyPath;  // 正文 Resources 路径（不含扩展名）
            public string TitlePath; // 标题 Resources 路径
        }

        /// <summary>内置字体套（顺序即设置页下拉顺序，首位为默认套）</summary>
        public static readonly FontPack[] FontPacks =
        {
            // 现代黑体套（默认）：思源黑体 SC 家族——Regular 正文 / Bold 标题
            //（来源 08_NotoSansCJKsc.zip，OFL）
            new FontPack { Id = "sans", NameKey = "现代黑体",
                BodyPath = "Fonts/NotoSansCJKsc-Regular",
                TitlePath = "Fonts/NotoSansCJKsc-Bold" },
            // 古典宋体套：思源宋体 SC 家族——Regular 正文 / Heavy 标题
            //（横细竖粗衬线字形与黑体对比强烈；来源 09_SourceHanSerifSC.zip，OFL）
            new FontPack { Id = "serif", NameKey = "古典宋体",
                BodyPath = "Fonts/SourceHanSerifSC-Regular",
                TitlePath = "Fonts/SourceHanSerifSC-Heavy" },
            // 日式明朝套：思源宋体 J 语言版（全字集含简中字形、默认日文字形变体，
            // 骨/直/关等写法与简中明显不同且不缺字）——Regular 正文 / Bold 标题
            //（来源 07_SourceHanSerifJ.zip，OFL）
            new FontPack { Id = "jpserif", NameKey = "日式明朝",
                BodyPath = "Fonts/SourceHanSerifJ-Regular",
                TitlePath = "Fonts/SourceHanSerifJ-Bold" },
            // 像素复古套：2026-10-18 起与其它套统一字体（原 HUD 数字专用 Press Start 2P
            // 按用户反馈移除）；现仅标题字重与默认套不同（Medium），保留套位兼容旧存档 id=pixel
            new FontPack { Id = "pixel", NameKey = "像素复古",
                BodyPath = "Fonts/NotoSansCJKsc-Regular",
                TitlePath = "Fonts/NotoSansCJKsc-Medium" },
            // 繁体黑体套：思源黑体 TC 语言版（繁体字形差异）——Regular 正文 / Bold 标题
            //（来源 19_NotoSansTC.zip，OFL）
            new FontPack { Id = "tc_sans", NameKey = "繁体黑体",
                BodyPath = "Fonts/NotoSansTC-Regular",
                TitlePath = "Fonts/NotoSansTC-Bold" },
            // 韩文黑体套：思源黑体 KR 语言版（唯一含谚文的套，韩文 UI 专用）——Regular 正文 / Bold 标题
            //（来源 17_NotoSansKR.zip，OFL；KR 字集无简化汉字，语言切离韩文时由
            //  EnsurePackSupports 自动切回默认套）
            new FontPack { Id = "kr_sans", NameKey = "韩文黑体",
                BodyPath = "Fonts/NotoSansKR-Regular",
                TitlePath = "Fonts/NotoSansKR-Bold" },
        };

        private const string DefaultPackId = "sans";

        private static string _packId = DefaultPackId;
        // 字体版本：切换字体套时自增，供视图在 Show 时按需重建（与 Localization.Version 同机制）
        private static int _fontVersion = 0;

        /// <summary>当前字体套 id（设置值非法时读取会自动回落默认套）</summary>
        public static string PackId
        {
            get => IsKnownPack(_packId) ? _packId : DefaultPackId;
            set
            {
                if (!IsKnownPack(value) || _packId == value) return;
                _packId = value;
                _body = _title = null;   // 清缓存，下次取字体重载
                _fontVersion++;
            }
        }

        /// <summary>字体版本号：切换套时自增（ViewBase 懒重建依据）</summary>
        public static int Version => _fontVersion;

        public static bool IsKnownPack(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            foreach (var p in FontPacks) if (p.Id == id) return true;
            return false;
        }

        // 语言→代表字探针：切 UI 语言时检测当前字体套能否显示该语言文字（缺字则自动联动）
        private static char ProbeCharOf(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return '\0';
            if (lang.StartsWith("ko")) return '한';   // 谚文（五套主套均无，韩文黑体套专有）
            return '\0';                              // 其余语言拉丁/希腊/西里尔各套通用，无需联动
        }

        /// <summary>
        /// 语言-字体套联动：切到 lang 后若当前套显示不了该语言代表字形，自动切到能显示的套。
        /// 目前唯一缺口是韩文（kr_sans 是唯一含谚文的套，且其对简中缺字 → 语言切离韩文时切回默认套）。
        /// 在语言切换（设置页/启动装载存档）两处入口调用，幂等。
        /// </summary>
        public static void EnsurePackSupports(string lang)
        {
            char probe = ProbeCharOf(lang);
            if (probe != '\0')
            {
                if (BodyFont != null && BodyFont.HasCharacter(probe)) return;  // 当前套已支持
                foreach (var p in FontPacks)
                {
                    if (string.IsNullOrEmpty(p.BodyPath)) continue;
                    var f = Resources.Load<Font>(p.BodyPath);
                    if (f != null && f.HasCharacter(probe)) { PackId = p.Id; return; }
                }
                return;  // 无套支持（不该发生）→ 维持现状
            }
            // 语言不需要特殊字形：若停在 KR 专用套（对其他语言缺字严重），切回默认套
            if (PackId == "kr_sans") PackId = DefaultPackId;
        }

        private static FontPack CurrentPack
        {
            get
            {
                var id = PackId;
                foreach (var p in FontPacks) if (p.Id == id) return p;
                return FontPacks[0];
            }
        }

        // ===== 两角色字体（按当前套懒加载并缓存）=====
        private static Font _body;
        private static Font _title;

        /// <summary>正文字体（绝大多数 UI 文案）</summary>
        public static Font BodyFont => GetRole(ref _body, p => p.BodyPath);
        /// <summary>标题字体（面板大标题等强调场景）</summary>
        public static Font TitleFont => GetRole(ref _title, p => p.TitlePath);

        /// <summary>
        /// 全局 UI 字体（正文；保留旧名以兼容既有调用点）
        /// </summary>
        public static Font Font => BodyFont;

        private static Font GetRole(ref Font cache, System.Func<FontPack, string> pathOf)
        {
            if (cache != null) return cache;
            var path = pathOf(CurrentPack);
            if (!string.IsNullOrEmpty(path))
            {
                var f = Resources.Load<Font>(path);
                if (f != null)
                {
                    cache = f;
                    return cache;
                }
                // 内置文件缺失（工程被裁剪等极端情况）→ 回落 OS 栈，保证不崩
            }
            cache = ResolveOsFont();
            return cache;
        }

        // ===== OS 字体栈兜底（仅当内置字体文件缺失时临时顶上，正常三套不走此路径）=====
        /// <summary>
        /// 候选系统字体名（优先中文字体；Windows 雅黑 → 黑体 → 宋体，Mac 苹方，Linux Noto）
        /// </summary>
        private static readonly string[] FontCandidates =
        {
            "Microsoft YaHei",      // Windows 微软雅黑
            "Microsoft YaHei UI",
            "SimHei",               // Windows 黑体
            "SimSun",               // Windows 宋体
            "PingFang SC",          // macOS 苹方
            "Heiti SC",
            "Noto Sans CJK SC",     // Linux 思源黑体
            "Arial"                 // 最终回退（无中文，仅保证英文可读）
        };

        private static Font ResolveOsFont()
        {
            foreach (var name in FontCandidates)
            {
                try
                {
                    var f = Font.CreateDynamicFontFromOSFont(name, 16);
                    if (f != null) return f;
                }
                catch
                {
                    // 该字体不可用，继续尝试下一个
                }
            }

            // 内置回退（Arial，中文可能显示为方块）
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ===== 配色板 =====
        public static readonly Color TextPrimary = new Color(0.95f, 0.95f, 0.97f);   // 主文字
        public static readonly Color TextSecondary = new Color(0.70f, 0.72f, 0.78f); // 次要文字
        public static readonly Color Accent = new Color(0.30f, 0.80f, 1.00f);        // 强调/标题（青蓝）
        public static readonly Color Highlight = new Color(1.00f, 0.90f, 0.40f);     // 结果高亮（金黄）
        public static readonly Color Success = new Color(0.50f, 0.95f, 0.60f);       // 成功（绿）
        public static readonly Color Danger = new Color(1.00f, 0.45f, 0.40f);        // 警示（红）

        public static readonly Color PanelBg = new Color(0.08f, 0.09f, 0.12f, 0.92f);      // 面板底色
        public static readonly Color ButtonBg = new Color(0.18f, 0.20f, 0.26f, 1f);        // 按钮常态
        public static readonly Color ButtonHighlight = new Color(0.28f, 0.32f, 0.42f, 1f); // 按钮悬停
        public static readonly Color ButtonPressed = new Color(0.13f, 0.14f, 0.19f, 1f);   // 按钮按下
        public static readonly Color SliderBg = new Color(0.26f, 0.28f, 0.34f, 1f);        // 滑块轨道
        public static readonly Color SliderFill = new Color(0.30f, 0.70f, 1.00f, 1f);      // 滑块填充

        // ===== 字号 =====
        public const int FontSizeTitle = 28;   // 大标题
        public const int FontSizeHeading = 22; // 小标题/按钮
        public const int FontSizeBody = 18;    // 正文/标签
    }
}
