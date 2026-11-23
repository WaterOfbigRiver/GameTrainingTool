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
    /// <summary>SettingsPanelView 的「确认弹窗 / 状态提示 / 重置」方法组（从 god 文件拆分出的 partial 部分，行为不变）。</summary>
    public partial class SettingsPanelView
    {
        // 2026-10-15：通用确认弹窗（模态）——目前仅"恢复默认设置"使用（破坏性操作防误触）
        private RectTransform _confirmPanel;   // 弹窗容器（含遮罩），默认隐藏
        private Text _confirmMsg;              // 正文文本
        private System.Action _confirmAction;  // 「确认」时执行的回调

        private void ShowStatus(string msg)
        {
            if (_statusText == null) return;
            _statusText.text = msg;
            CancelInvoke(nameof(ClearStatus));
            Invoke(nameof(ClearStatus), 3f);
        }

        private void ClearStatus()
        {
            if (_statusText != null) _statusText.text = "";
        }

        /// <summary>构建通用确认弹窗：全屏半透明遮罩 + 居中卡片（标题/正文/确认/取消）。
        /// 在 BuildUI 末尾创建，确保 UI 层级在全部页面之上；遮罩点击不关闭（强制二选一，防误触）。</summary>
        private void BuildConfirmDialog()
        {
            _confirmPanel = CreatePanel("ConfirmDialog", Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(0.5f, 0.5f), new Color(0f, 0f, 0f, 0.55f));   // 全屏半透明遮罩即容器
            var p = _confirmPanel;

            var card = CreatePanel("ConfirmCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(480, 230), new Vector2(0.5f, 0.5f), UITheme.PanelBg);   // 居中卡片 480x230
            card.transform.SetParent(p, false);   // CreatePanel 默认挂 Root，重挂到遮罩下（SetParent false 保留锚点/尺寸）

            CreateText("CfTitle", "恢复默认设置", 24, UITheme.Accent, TextAnchor.MiddleCenter,
                card, new Vector2(440, 36), new Vector2(0, 78));
            _confirmMsg = CreateText("CfMsg", "", 18, UITheme.TextPrimary, TextAnchor.MiddleCenter,
                card, new Vector2(440, 60), new Vector2(0, 28));

            CreateButton("CfYes", "确认", 22, card, new Vector2(180, 48),
                new Vector2(-105, -62), OnConfirmYes);
            CreateButton("CfNo", "取消", 22, card, new Vector2(180, 48),
                new Vector2(105, -62), OnConfirmNo);

            p.gameObject.SetActive(false);
        }

        /// <summary>弹出确认框：msg 为正文（已本地化），onConfirm 在点「确认」后执行</summary>
        private void ShowConfirm(string msg, System.Action onConfirm)
        {
            if (_confirmPanel == null) { onConfirm?.Invoke(); return; }   // 兜底：未构建时直接执行（不阻塞功能）
            _confirmAction = onConfirm;
            if (_confirmMsg != null) _confirmMsg.text = msg;
            _confirmPanel.gameObject.SetActive(true);
            _confirmPanel.transform.SetAsLastSibling();
        }

        private void OnConfirmYes()
        {
            var act = _confirmAction;
            CloseConfirmDialog();
            act?.Invoke();
        }

        private void OnConfirmNo() => CloseConfirmDialog();

        private void CloseConfirmDialog()
        {
            _confirmAction = null;
            if (_confirmPanel != null) _confirmPanel.gameObject.SetActive(false);
        }

        /// <summary>
        /// 恢复默认设置：用字段默认值（new GameSettings()）整体替换当前设置实例，
        /// 再 Rebuild 重跑 BuildUI 把键位 idx / 准星 / 倍镜 / 靶色 / 语言等一次性初始化的本地状态复位，
        /// 最后 BindSettings 同步滑块/标签并落盘。参照导入设置的刷新范式。
        /// 2026-10-15：外层包确认弹窗（破坏性操作，全量复位且立即落盘不可撤销）。
        /// </summary>
        private void ResetAllSettings()
        {
            _vm.Adopt(new GameSettings());   // 替换为默认实例（GameSettings 字段声明即默认值）
            Rebuild();                        // 重跑 BuildUI：重新初始化键位 idx / 准星 / 倍镜 / 靶色 / 语言等本地 UI 状态
            BindSettings(_vm.Current);        // 同步滑块/标签/分辨率等
            BindCrosshair(_crosshairSvc);
            ApplySettings();                  // 应用 + 落盘
            ShowStatus(Localization.Tr("已恢复默认设置"));
        }

        /// <summary>画面页分区重置（2026-10-15）：音量/灵敏度X/Y/FOV/DPI/平滑/分辨率/全屏 → new GameSettings() 默认。
        /// p0 无草稿快照（滑条即时写 _current），重置后立即应用生效；不动键位/准星/倍镜/HUD 等其它分区。</summary>
        private void ResetDisplayDefaults()
        {
            if (_current == null) return;
            var def = new GameSettings();
            _current.MasterVolume = def.MasterVolume;
            _current.MouseSensitivity = def.MouseSensitivity;
            _current.MouseSensitivityY = def.MouseSensitivityY;
            _current.FOV = def.FOV;
            _current.DPI = def.DPI;
            _current.MouseSmoothing = def.MouseSmoothing;
            _current.MouseSmoothingAmount = def.MouseSmoothingAmount;
            _current.ResolutionX = def.ResolutionX;
            _current.ResolutionY = def.ResolutionY;
            _current.Fullscreen = def.Fullscreen;
            _mouseSmoothing = def.MouseSmoothing;          // BindSettings 只同步 _mouseSmoothing，_smoothAmount 需手动
            _smoothAmount = def.MouseSmoothingAmount;
            BindSettings(_current);                        // 重刷全部滑条/标签/分辨率标签与下拉高亮
            ApplySettings();                               // 即时生效（分辨率/全屏切换 Screen.SetResolution）
            ShowStatus(Localization.Tr("已恢复默认设置"));
        }
    }
}
