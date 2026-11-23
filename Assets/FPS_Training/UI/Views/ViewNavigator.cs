using System.Collections.Generic;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 视图导航器：管理视图注册、切换与返回栈
    /// </summary>
    public class ViewNavigator : IViewNavigator
    {
        private readonly Dictionary<string, IView> _views = new Dictionary<string, IView>();
        // 用 List 充当返回栈：Add=压栈、[Count-1]=栈顶、RemoveAt(Count-1)=弹栈。
        // 相比 Stack，List 支持按值移除，便于"去重"（见 NavigateTo）。
        private readonly List<string> _history = new List<string>();
        private string _currentViewId;

        public void RegisterView(string viewId, IView view)
        {
            _views[viewId] = view;
        }

        public void NavigateTo(string viewId)
        {
            if (!_views.ContainsKey(viewId))
            {
                GameDebugger.Error("Nav", $"NavigateTo('{viewId}') 失败：视图未注册（已注册 {_views.Count} 个，当前={_currentViewId ?? "null"}）");
                Debug.LogWarning($"[ViewNavigator] 未注册视图: {viewId}");
                return;
            }

            string from = _currentViewId;
            int stackBefore = _history.Count;

            // 隐藏当前
            if (!string.IsNullOrEmpty(_currentViewId) && _views.ContainsKey(_currentViewId))
                _views[_currentViewId].Hide();

            // 去重：若目标视图已存在于返回栈中（例如"训练库 → 倒计时 → 取消 → 训练库"），
            // 先移除旧实例，避免后续 GoBack 落回已被取消的瞬态页（倒计时）。
            _history.Remove(viewId);

            // 将"当前页"压入返回栈（仅在确实发生了前进、且当前页非空时）。
            // 注意：原实现误把"目标页"压栈，导致返回目标而非来源页。
            if (!string.IsNullOrEmpty(_currentViewId) && _currentViewId != viewId)
                _history.Add(_currentViewId);

            _currentViewId = viewId;
            _views[viewId].Show();
            GameDebugger.Event("Nav", $"NavigateTo: '{from}' -> '{viewId}' | 返回栈 {stackBefore}->{_history.Count} 栈顶={( _history.Count>0 ? _history[_history.Count-1] : "空")}");
        }

        public void GoBack()
        {
            if (_history.Count == 0)
            {
                // 无历史时 fallback 到主菜单，避免用户在子页面点击/按 Esc 返回后静默卡住
                GameDebugger.Event("Nav", $"GoBack: 返回栈为空（当前='{_currentViewId}'），尝试 fallback 到 MainMenu");
                if (!string.IsNullOrEmpty(_currentViewId)
                    && _currentViewId != "MainMenu"
                    && _views.ContainsKey("MainMenu"))
                {
                    NavigateTo("MainMenu");
                }
                return;
            }

            var prev = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            if (!string.IsNullOrEmpty(_currentViewId) && _views.ContainsKey(_currentViewId))
                _views[_currentViewId].Hide();
            string from = _currentViewId;
            _currentViewId = prev;
            _views[prev].Show();
            GameDebugger.Event("Nav", $"GoBack: '{from}' -> '{prev}' | 返回栈剩余 {_history.Count}");
        }

        public string CurrentViewId => _currentViewId;

        public T GetView<T>(string viewId) where T : class, IView
        {
            return _views.TryGetValue(viewId, out var v) ? v as T : null;
        }
    }
}
