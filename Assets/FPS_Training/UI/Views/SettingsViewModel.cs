using FPS_Training.Data.Models;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 设置面板的 ViewModel：收口「设置数据源」职责（2026-10-12，原 SettingsPanelView 直连拆出）。
    /// - View（SettingsPanelView 及其 partial 子面板）只读 <see cref="Current"/> 渲染；数据源切换走 <see cref="Adopt"/>。
    /// - 变更提交通道保持既有契约：View.ApplySettings() → ISettingsPanel.OnSettingsChanged →
    ///   UIRegistrationController 统一应用（服务下发 + 落盘）。VM 不自行保存，避免与 Boot 双写。
    /// - 2026-10-15：设置导入/导出（VM 通道 + UI 按钮）一并移除——配置本身已在本地存档持久化，
    ///   整份备份/分享场景对单机训练工具极低频；保留语言包导入导出（翻译模板工具）。
    ///   IConfigLoader 注入通道（BindPersistence/AttachLoader）随之移除，持久化由 Boot 直接走 ConfigLoader。
    /// </summary>
    public sealed class SettingsViewModel
    {
        /// <summary>当前设置（View 与 Boot 共享同一实例；null = 尚未 Bind）</summary>
        public GameSettings Current { get; private set; }

        /// <summary>采纳一份新的设置对象（BindSettings / 恢复默认后切换数据源）</summary>
        public void Adopt(GameSettings settings) => Current = settings;
    }
}
