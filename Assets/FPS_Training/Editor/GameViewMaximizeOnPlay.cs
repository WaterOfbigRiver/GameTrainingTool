using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace FPS_Training.Editor
{
    // 缓解编辑器里"鼠标能转、键盘不动"的焦点坑：
    // ① 默认开启 Game View 的 "Maximize on Play"，让 Game View 独占视图、焦点更稳；
    // ② 进入 Play 模式时自动把 Game View 设为键盘焦点（EditorWindow.Focus），
    //    这样按 Play 后即可直接用 WASD/方向键，无需再手动点一下游戏画面。
    // 两个问题的区别（都表现为"键盘没反应"）：
    //  - 编辑器窗口丢了 OS 焦点（点到 Unity 外面）：鼠标+键盘全死，InputService 会打黄警告；
    //  - Game View 面板没拿到键盘焦点（点了 Console/层级/页签栏）：鼠标照常、GetKey 返回 false，不报警。
    //    本脚本的自动聚焦解决的是第二种，且只对"进 Play"这一时刻生效，不打扰平时在 Scene/其它面板的工作。
    // GameView 是 Unity 内部类型，用反射设置其 maximizeOnPlay 字段/属性、并调用 Focus()。
    [InitializeOnLoad]
    public static class GameViewMaximizeOnPlay
    {
        static GameViewMaximizeOnPlay()
        {
            EditorApplication.delayCall += EnableMaximizeOnPlay;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode)
                return;
            EnableMaximizeOnPlay();
            FocusGameView();
        }

        /// <summary>对所有已打开的 Game View 窗口设置 maximizeOnPlay=true（默认开启最大化播放）。</summary>
        private static void EnableMaximizeOnPlay()
        {
            var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameViewType == null)
                return;

            var prop = gameViewType.GetProperty("maximizeOnPlay",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            var field = prop == null
                ? gameViewType.GetField("m_MaximizeOnPlay",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                : null;
            if (prop == null && field == null)
                return;

            var windows = Resources.FindObjectsOfTypeAll(gameViewType);
            if (windows.Length == 0)
            {
                // 没有任何 Game View 打开时，确保默认窗口也带上设置。
                var w = EditorWindow.GetWindow(gameViewType, false, null, false);
                if (w != null)
                    windows = new Object[] { w };
            }

            foreach (var w in windows)
            {
                if (prop != null && prop.CanWrite)
                    prop.SetValue(w, true, null);
                else if (field != null)
                    field.SetValue(w, true);
            }
        }

        /// <summary>进入 Play 模式时把 Game View 设为键盘焦点，使 WASD/方向键立即生效。</summary>
        private static void FocusGameView()
        {
            var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameViewType == null)
                return;

            foreach (var w in Resources.FindObjectsOfTypeAll(gameViewType))
            {
                if (w is EditorWindow ew)
                {
                    ew.Focus();
                    Debug.Log("[FPS_Training] 已进入 Play 模式：已自动聚焦 Game View，WASD/方向键现在应当可用（若之后点了 Console/层级等面板，键盘焦点会被抢走，需再点一下游戏画面）。");
                }
            }
        }
    }
}
