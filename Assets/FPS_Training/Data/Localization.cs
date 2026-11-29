using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FPS_Training.Data
{
    /// <summary>
    /// 多语言本地化：以"中文源文案"为 key，按当前语言返回译文。
    /// 设计取舍（对齐 OpenAimTrainer 的"源文案即 msgid"策略）：
    /// - 当前为源语言 zh-CN 或 key 未登记时，原样返回中文源文案 → 缺译也不崩、对中文用户始终可读；
    /// - 新增/覆盖语言只需放一个 JSON 语言包到 Lang 目录（或内置兜底），无需改调用点。
    ///
    /// 语言包格式（JSON，用 Unity JsonUtility 兼容的平行数组，便于玩家用任意编辑器修改）：
    /// {
    ///   "__name__": "English",             // 显示名（可选，缺省用语言码）
    ///   "keys":   ["设置", "返回", ...],    // 中文源文案（key），请勿改动
    ///   "values": ["Settings", "Back", ...] // 对应译文；与 keys 等长
    /// }
    ///
    /// 玩家流程（小语种）：
    /// 1) 设置页点「导出语言包」→ 生成 LangDir/&lt;当前语言&gt;.json（含全部中文 key + 现有译文作参考）；
    /// 2) 复制为 fr.json 等，把 values 翻译成目标语言、改 __name__；
    /// 3) 放回 LangDir，点「导入语言包」→ 新语言自动出现在「语言」循环里。
    ///
    /// 加载顺序：静态构造注册内置兜底（全部 14 种语言）→ Init() 在运行时从 LangDir 加载玩家包并覆盖/新增。
    /// LangDir = Application.persistentDataPath/Lang（玩家可自由读写）。
    ///
    /// 已内置 14 种主流语言（简体中文为源语言，其余 13 种含完整内置译文）：
    /// 简体中文 / 繁体（台湾）/ English / 日本語 / 한국어 /
    /// Русский / Deutsch / Français / Português / Español / Italiano / Nederlands / Polski / Türkçe
    /// </summary>
    public static partial class Localization
    {
        /// <summary>源语言（key 本身即译文；始终存在，作为缺译兜底）</summary>
        public const string SourceLanguage = "zh-CN";

        // 语言码 -> 该语言的 {中文key -> 译文}
        private static readonly Dictionary<string, Dictionary<string, string>> _dicts
            = new Dictionary<string, Dictionary<string, string>>();
        // 语言码 -> 显示名
        private static readonly Dictionary<string, string> _displayNames
            = new Dictionary<string, string>();
        // 全部已知中文 key（用于导出模板完整性；随各语言注册收集）
        private static readonly HashSet<string> _allKeys = new HashSet<string>();

        private static string _current = SourceLanguage;
        // 语言版本：每次语言真正变化（切语言 / 导入新包）自增，供视图在 Show 时按需重建（懒重建）
        private static int _version = 0;

        // 编译期内置兜底字典已按语言拆分为 partial 文件：Data/Localization/Localization.<Lang>.cs（内容不变，完整性由 Tests/LocalizationTests 门禁校验）
        static Localization()
        {
            RegisterLanguage(SourceLanguage, null, "简体中文");
            RegisterLanguage("en", BuiltinEn, "English");
            RegisterLanguage("zh-TW", BuiltinZhTW, "繁体（台湾）");
            RegisterLanguage("ja", BuiltinJa, "日本語");
            RegisterLanguage("ko", BuiltinKo, "한국어");
            RegisterLanguage("ru", BuiltinRu, "Русский");
            RegisterLanguage("de", BuiltinDe, "Deutsch");
            RegisterLanguage("fr", BuiltinFr, "Français");
            RegisterLanguage("pt-BR", BuiltinPtBr, "Português");
            RegisterLanguage("es", BuiltinEs, "Español");
            RegisterLanguage("it", BuiltinIt, "Italiano");
            RegisterLanguage("nl", BuiltinNl, "Nederlands");
            RegisterLanguage("pl", BuiltinPl, "Polski");
            RegisterLanguage("tr", BuiltinTr, "Türkçe");
            // 文件加载推迟到 Init()（需运行时路径 Application.persistentDataPath）
        }

        /// <summary>运行时初始化：从 LangDir 加载玩家语言包（覆盖/新增内置）。须在加载 settings（Sanitize）前调用。</summary>
        public static void Init()
        {
            try { ImportAllFromLangDir(); }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Localization] 初始化加载语言包失败: {e.Message}");
            }
        }

        /// <summary>语言包目录（玩家可自由读写）</summary>
        public static string LangDir => Path.Combine(Application.persistentDataPath, "Lang");

        /// <summary>当前已注册（可用）的语言码列表：源语言永远首位，其余按字母序</summary>
        public static string[] SupportedLanguages
        {
            get
            {
                var list = new List<string>(_dicts.Keys);
                list.Sort((a, b) =>
                {
                    if (a == SourceLanguage) return -1;
                    if (b == SourceLanguage) return 1;
                    return string.CompareOrdinal(a, b);
                });
                return list.ToArray();
            }
        }

        /// <summary>已移除语言的历史别名：旧存档里的语言码映射到现行语言（避免被 Sanitize 直接回退成简体）。</summary>
        private static readonly Dictionary<string, string> _legacyAliases = new Dictionary<string, string>
        {
            // 2026-10-14：繁體中文（香港）与台灣版仅十余处用词差异，已合并为单一 zh-TW
            { "zh-HK", "zh-TW" },
        };

        /// <summary>把已移除/历史语言码归一化为现行语言码；无别名或空值则原样返回。</summary>
        public static string NormalizeLanguage(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return lang;
            return _legacyAliases.TryGetValue(lang, out var mapped) ? mapped : lang;
        }

        public static bool IsSupported(string lang) => !string.IsNullOrEmpty(lang) && _dicts.ContainsKey(lang);

        /// <summary>
        /// 指定语言包的条目数（语言不存在返回 -1）。
        ///
        /// 存在的意义：**"每语言包条目数必须相等"这一硬校验此前只靠人工纪律**——新增一条 UI 文案时
        /// 要在同一个 5,800 行文件里同步 14 处，漏一处就表现为"切到某语言该按钮显示中文源"。
        /// 暴露计数后可由单元测试把它变成门禁（见 Tests/LocalizationTests）。
        /// </summary>
        public static int EntryCount(string lang)
        {
            if (!_dicts.TryGetValue(lang, out var d)) return -1;
            return d != null ? d.Count : -1;
        }

        public static string CurrentLanguage
        {
            get => _current;
            set
            {
                if (string.IsNullOrEmpty(value) || !IsSupported(value) || _current == value) return;
                _current = value;
                _version++;
            }
        }

        public static int Version => _version;

        public static void SetLanguage(string lang) => CurrentLanguage = lang;

        public static string Tr(string text)
        {
            if (string.IsNullOrEmpty(text) || _current == SourceLanguage) return text;
            if (_dicts.TryGetValue(_current, out var d) && d.TryGetValue(text, out var v) && !string.IsNullOrEmpty(v))
                return v;
            return text; // 缺译返回中文源
        }

        /// <summary>
        /// 带参数的查表：key 本身含 {0} 占位符，先查译文再做 string.Format。
        /// 用于"奔跑键: {0}"这类前缀拼接文本——旧实现 "前缀" + 变量 拼接绕过了本地化，
        /// 表现为切语言后拼接段仍显示中文（2026-10-15）。
        /// </summary>
        public static string Tr(string text, params object[] args)
        {
            if (args == null || args.Length == 0) return Tr(text);
            return string.Format(Tr(text), args);
        }

        public static string LanguageDisplayName(string lang)
        {
            if (_displayNames.TryGetValue(lang, out var n) && !string.IsNullOrEmpty(n)) return n;
            return lang;
        }

        // ===== 语言包导入导出 =====

        /// <summary>导出某语言为 JSON 语言包字符串（含全部已知 key；缺译用中文源填充）</summary>
        public static string ExportPack(string lang)
        {
            var keysList = new List<string>(_allKeys);
            keysList.Sort();
            var values = new string[keysList.Count];
            for (int i = 0; i < keysList.Count; i++)
                values[i] = GetTranslation(lang, keysList[i]);
            var pack = new LangPack
            {
                __name__ = LanguageDisplayName(lang),
                keys = keysList.ToArray(),
                values = values
            };
            return JsonUtility.ToJson(pack, true);
        }

        /// <summary>导出当前语言（方便玩家拿作模板）</summary>
        public static string ExportCurrentPack() => ExportPack(_current);

        /// <summary>扫描 LangDir 下全部 *.json，加载为新语言（文件名即语言码；同名 key 覆盖内置）。返回成功导入的语言码。</summary>
        public static List<string> ImportAllFromLangDir()
        {
            var imported = new List<string>();
            var dir = LangDir;
            if (!Directory.Exists(dir)) return imported;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                var lang = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrEmpty(lang)) continue;
                string json;
                try { json = File.ReadAllText(file); }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[Localization] 读取语言包失败 {file}: {e.Message}");
                    continue;
                }
                if (LoadPackFromJson(lang, json)) imported.Add(lang);
            }
            if (imported.Count > 0) _version++; // 触发已打开页面的懒重建
            return imported;
        }

        /// <summary>导入单个语言包 JSON 文件（2026-10-15：配合原生文件对话框"选择文件导入"）。
        /// 文件名即语言码；同名 key 覆盖内置。失败抛异常，由调用方转为状态提示（异常消息属日志无需翻译）。</summary>
        public static string ImportLangPackFile(string file)
        {
            var lang = Path.GetFileNameWithoutExtension(file);
            var json = File.ReadAllText(file);
            return ImportLangPackFromJson(lang, json);
        }

        /// <summary>按语言码导入 JSON 文本，供原生文件与 WebGL 文件选择器共用同一校验路径。</summary>
        public static string ImportLangPackFromJson(string lang, string json)
        {
            if (!IsValidLanguageCode(lang))
                throw new System.ArgumentException("invalid language code: " + lang);
            if (!LoadPackFromJson(lang, json))
                throw new System.Exception("invalid lang pack format: " + lang);
            _version++;
            return lang;
        }

        // ===== 内部 =====

        private static bool IsValidLanguageCode(string lang)
        {
            if (string.IsNullOrEmpty(lang) || lang.Length > 32) return false;
            if (!char.IsLetterOrDigit(lang[0])) return false;
            foreach (var c in lang)
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_') return false;
            return true;
        }

        private static string GetTranslation(string lang, string key)
        {
            if (lang == SourceLanguage) return key;
            if (_dicts.TryGetValue(lang, out var d) && d.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v))
                return v;
            return key;
        }

        private static void RegisterLanguage(string lang, Dictionary<string, string> dict, string name)
        {
            if (!_dicts.ContainsKey(lang)) _dicts[lang] = new Dictionary<string, string>();
            if (dict != null)
            {
                foreach (var kv in dict)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    _dicts[lang][kv.Key] = kv.Value ?? "";
                    _allKeys.Add(kv.Key);
                }
            }
            if (!string.IsNullOrEmpty(name)) _displayNames[lang] = name;
        }

        private static bool LoadPackFromJson(string lang, string json)
        {
            LangPack pack;
            try { pack = JsonUtility.FromJson<LangPack>(json); }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Localization] 解析语言包失败 {lang}: {e.Message}");
                return false;
            }
            if (pack == null || pack.keys == null || pack.values == null || pack.keys.Length != pack.values.Length)
            {
                Debug.LogWarning($"[Localization] 语言包格式错误（keys/values 长度不一致或缺失）: {lang}");
                return false;
            }
            var dict = new Dictionary<string, string>();
            for (int i = 0; i < pack.keys.Length; i++)
            {
                var k = pack.keys[i];
                if (string.IsNullOrEmpty(k)) continue;
                dict[k] = pack.values[i] ?? "";
            }
            RegisterLanguage(lang, dict, pack.__name__);
            return true;
        }

        [System.Serializable]
        public class LangPack
        {
            public string __name__ = "";
            public string[] keys;
            public string[] values;
        }
    }
}
