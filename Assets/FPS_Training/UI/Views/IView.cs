using System;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 视图基接口
    /// </summary>
    public interface IView
    {
        void Show();
        void Hide();
        bool IsVisible { get; }
        void BindData(object data);
    }

    /// <summary>
    /// 视图导航器接口
    /// </summary>
    public interface IViewNavigator
    {
        void NavigateTo(string viewId);
        void GoBack();
        /// <summary>当前可见视图的 id（"MainMenu" 等）；用于在 Esc 返回时判断是否已处于顶层菜单。</summary>
        string CurrentViewId { get; }
    }
}
