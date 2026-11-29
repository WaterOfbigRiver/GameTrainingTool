using System;
using System.IO;
using FPS_Training.Core;
using FPS_Training.Core.Character;
using FPS_Training.Data;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using FPS_Training.Features.Sensitivity;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>SettingsPanelView 的「语言」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        private RectTransform _langDropdown;   // 语言下拉列表容器（点按钮展开）
        private GameObject _langBlocker;       // 全屏透明遮罩：点空白关闭下拉

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int WebDownload_SaveAs(string fileName, string content);
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int WebLangPack_OpenFile();
#endif

        private static string LanguageButtonLabel()
        {
            var lang = Localization.CurrentLanguage;
            return Localization.Tr("语言") + ": " + Localization.LanguageDisplayName(lang);
        }

        /// <summary>构建语言下拉列表（默认隐藏）：全屏遮罩 + 纵向排布的全部语言按钮，当前语言高亮</summary>
        private void BuildLanguageDropdown(RectTransform parent)
        {
            // 透明遮罩：覆盖整页，点击任意空白处关闭下拉（置于下拉之下）
            _langBlocker = new GameObject("LangBlocker", typeof(RectTransform));
            _langBlocker.transform.SetParent(parent, false);
            var brt = _langBlocker.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var bImg = _langBlocker.AddComponent<Image>();
            bImg.color = new Color(0, 0, 0, 0);   // 全透明但可接收射线
            bImg.raycastTarget = true;
            var bBtn = _langBlocker.AddComponent<Button>();
            bBtn.transition = Selectable.Transition.None;
            var langClose = UiClickLog.Wrap("SettingsPanelView", "LangBlocker", "点击空白关闭语言下拉", CloseLanguageDropdown);
            bBtn.onClick.AddListener(() => langClose());

            // 下拉容器：纵向布局 + 内容自适应高度
            _langDropdown = new GameObject("LangDropdown", typeof(RectTransform)).GetComponent<RectTransform>();
            _langDropdown.SetParent(parent, false);
            _langDropdown.anchorMin = new Vector2(0.5f, 0.5f);
            _langDropdown.anchorMax = new Vector2(0.5f, 0.5f);
            _langDropdown.pivot = new Vector2(0.5f, 1f);                 // 顶部居中，向下展开
            _langDropdown.anchoredPosition = new Vector2(-140, 40 - 22); // 紧贴语言按钮下方
            _langDropdown.sizeDelta = new Vector2(220, 0);
            var dImg = _langDropdown.gameObject.AddComponent<Image>();
            dImg.color = UITheme.PanelBg;
            dImg.raycastTarget = true;
            var vlg = _langDropdown.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.spacing = 2;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = _langDropdown.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var langs = Localization.SupportedLanguages;
            for (int i = 0; i < langs.Length; i++)
            {
                var lang = langs[i];
                var btn = CreateButton("LangOpt_" + lang, Localization.LanguageDisplayName(lang), 16,
                    _langDropdown, new Vector2(200, 30), Vector2.zero, () => SelectLanguage(lang));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 30;
                le.flexibleWidth = 1;
                if (lang == Localization.CurrentLanguage)
                    ApplyToggleVisual(btn, true, UITheme.Accent, UITheme.ButtonBg);
            }

            _langDropdown.gameObject.SetActive(false);
            _langBlocker.gameObject.SetActive(false);
        }

        /// <summary>点击语言按钮：展开/收起下拉列表</summary>
        private void ToggleLanguageDropdown()
        {
            if (_langDropdown == null || _langBlocker == null) return;
            bool open = !_langDropdown.gameObject.activeSelf;
            _langDropdown.gameObject.SetActive(open);
            _langBlocker.gameObject.SetActive(open);
            if (open)
            {
                _langBlocker.transform.SetAsLastSibling();
                _langDropdown.transform.SetAsLastSibling();   // 下拉置于遮罩之上
            }
        }

        /// <summary>关闭下拉列表（点空白或选中后调用）</summary>
        private void CloseLanguageDropdown()
        {
            if (_langDropdown != null) _langDropdown.gameObject.SetActive(false);
            if (_langBlocker != null) _langBlocker.gameObject.SetActive(false);
        }

        /// <summary>从下拉列表选中某语言：立即切换、持久化、重建本页，并关闭下拉</summary>
        private void SelectLanguage(string lang)
        {
            if (_current == null) return;
            _current.Language = lang;
            Localization.SetLanguage(lang);
            // 语言-字体套联动：当前套显示不了新语言文字时自动切换（如韩文 → 韩文黑体套）
            UITheme.EnsurePackSupports(lang);
            // 立即持久化（GameBootstrap 的 OnSettingsChanged 会 SaveSettings + 再次 SetLanguage）
            ApplySettings();
            CloseLanguageDropdown();
            // 重建本页以即时刷新文案（其它页在 Show 时懒重建）
            Rebuild();
            BindSettings(_current);
            BindCrosshair(_crosshairSvc);
        }

        // 2026-10-15：语言包导出/导入走原生文件对话框（另存为 / 打开文件）。
        // 用户取消 → "已取消"；平台无对话框工具 → 回退旧的固定路径行为（LangDir 扫描）。
        // （"导出/导入设置"按钮已精简移除——配置本身已在本地存档持久化。）

        /// <summary>用户可见目录（文档优先，回退主目录）下的建议文件路径，供对话框初始定位</summary>
        private static string DefaultUserFile(string fileName)
        {
            try
            {
                var docs = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                var root = string.IsNullOrEmpty(docs)
                    ? System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile)
                    : docs;
                return string.IsNullOrEmpty(root) ? fileName : Path.Combine(root, fileName);
            }
            catch (System.Exception)
            {
                return fileName;
            }
        }

        /// <summary>导出当前语言为 JSON 语言包（弹"另存为"选保存位置；无对话框工具时回退 LangDir），供玩家作翻译模板</summary>
        private void ExportLangPack()
        {
            try
            {
                var lang = Localization.CurrentLanguage;
#if UNITY_WEBGL && !UNITY_EDITOR
                var fileName = lang + ".json";
                if (WebDownload_SaveAs(fileName, Localization.ExportCurrentPack()) != 0)
                {
                    ShowStatus(Localization.Tr("已导出语言包") + ": " + fileName);
                    return;
                }
                ShowStatus(Localization.Tr("导出失败") + ": 浏览器下载不可用");
                return;
#endif
                var target = NativeFileDialog.SaveFile(
                    Localization.Tr("导出语言包"), DefaultUserFile(lang + ".json"), "JSON", "json");
                if (target != null)
                {
                    File.WriteAllText(target, Localization.ExportCurrentPack());
                    ShowStatus(Localization.Tr("已导出语言包") + ": " + target);
                }
                else if (NativeFileDialog.IsSupported)
                {
                    ShowStatus(Localization.Tr("已取消"));
                }
                else
                {
                    // 回退：无对话框工具，写 LangDir 固定路径
                    var dir = Localization.LangDir;
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    var path = Path.Combine(dir, lang + ".json");
                    File.WriteAllText(path, Localization.ExportCurrentPack());
                    ShowStatus(Localization.Tr("已导出语言包") + ": " + path);
                }
            }
            catch (System.Exception e)
            {
                ShowStatus(Localization.Tr("导出失败") + ": " + e.Message);
            }
        }

        /// <summary>弹"打开文件"选择一个语言包 JSON 导入（无对话框工具时回退扫描 LangDir），导入后即时重建本页</summary>
        private void ImportLangPacks()
        {
            try
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                if (WebLangPack_OpenFile() != 0) return;
                ShowStatus(Localization.Tr("导入失败") + ": 浏览器文件选择器不可用");
                return;
#endif
                var file = NativeFileDialog.OpenFile(Localization.Tr("导入语言包"), "JSON", "json");
                if (file == null && NativeFileDialog.IsSupported)
                {
                    ShowStatus(Localization.Tr("已取消"));
                    return;
                }

                string importedLang = null;
                if (file != null)
                {
                    importedLang = Localization.ImportLangPackFile(file);
                }

                Rebuild();
                BindSettings(_current);
                BindCrosshair(_crosshairSvc);

                if (importedLang != null)
                {
                    ShowStatus(Localization.Tr("导入成功") + ": " + importedLang);
                }
                else
                {
                    // 回退：无对话框工具，扫描 LangDir 全部 *.json
                    var imported = Localization.ImportAllFromLangDir();
                    if (imported != null && imported.Count > 0)
                        ShowStatus(Localization.Tr("导入成功") + ": " + string.Join(", ", imported));
                    else
                        ShowStatus(Localization.Tr("未发现新语言包") + " (" + Localization.LangDir + ")");
                }
            }
            catch (System.Exception e)
            {
                ShowStatus(Localization.Tr("导入失败") + ": " + e.Message);
            }
        }

        public void HandleBrowserLangPackResult(string importedLang, string error)
        {
            Rebuild();
            BindSettings(_current);
            BindCrosshair(_crosshairSvc);
            ShowStatus(error == null
                ? Localization.Tr("导入成功") + ": " + importedLang
                : Localization.Tr("导入失败") + ": " + error);
        }
    }
}
