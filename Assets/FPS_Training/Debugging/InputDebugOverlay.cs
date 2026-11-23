using UnityEngine;

namespace FPS_Training.Debugging
{
    /// <summary>
    /// 屏幕诊断条（IMGUI 常驻左上角，F7 显隐）：实时显示 输入/光标/流程/准星 链路状态，
    /// 用于排查"鼠标脱离屏幕再回来后不能转向/没准星"一类时序问题（2026-10-15 用户实测）。
    ///
    /// 用 OnGUI 而非 UGUI：不依赖 Canvas/视图切换/射线，任何视图（含对局 HUD）下都稳定可见；
    /// 内容由 GameBootstrap 注册的 <see cref="GameDebugger.OverlayLineProvider"/> 提供（每帧刷新）。
    /// 2026-10-17：对局 HUD 视图自动隐藏（<see cref="GameDebugger.OverlaySuppress"/>，IMGUI 恒在
    /// UGUI 之上会压住顶栏计分）；背景改按内容实测尺寸自适应，窄窗口下折行时背景随之加高，
    /// 文字不再溢出黑底叠到其它 UI 上。
    /// 颜色约定：绿=正常（锁定/有增量/准星显示），黄/红=异常态（未锁/零增量/准星隐藏）。
    /// </summary>
    public class InputDebugOverlay : MonoBehaviour
    {
        private GUIStyle _style;

        private void OnGUI()
        {
            if (!GameDebugger.OverlayVisible) return;
            if (GameDebugger.OverlaySuppress != null && GameDebugger.OverlaySuppress()) return;
            var line = GameDebugger.OverlayLineProvider?.Invoke();
            if (string.IsNullOrEmpty(line)) return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            }

            // 自适应排版：先按单行量宽，放得下就单行；放不下（窄窗口）在限宽内折行、背景随行数加高
            var content = new GUIContent(line);
            float maxW = Screen.width - 12f;
            var single = _style.CalcSize(content);
            bool wrap = single.x + 12f > maxW;
            _style.wordWrap = wrap;
            _style.fixedWidth = wrap ? maxW - 12f : 0f;
            var fitted = wrap ? _style.CalcSize(content) : single;
            var rect = new Rect(6f, 6f, wrap ? maxW : single.x + 12f, fitted.y + 6f);

            var oldColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = oldColor;
            GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, rect.width - 12f, rect.height - 6f), line, _style);
        }
    }
}
