using System;
using System.Collections;
using FPS_Training.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// 启动闪屏：展示 Logo 与加载提示，短暂延时后回调进入下一界面
    /// </summary>
    public class SplashView : ViewBase, ISplashView
    {
        private Text _progressText;
        private Coroutine _coroutine;

        public event Action OnSplashDone;

        protected override void BuildUI()
        {
            CreatePanel("Bg", Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0.5f, 0.5f),
                UITheme.PanelBg);

            CreateText("Logo", "FPS_Training", 72, UITheme.Accent,
                TextAnchor.MiddleCenter, Root, new Vector2(700, 120), new Vector2(0, 60));
            CreateText("Sub", "FPS 基本功训练工具", 28, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(500, 50), new Vector2(0, -20));

            _progressText = CreateText("Progress", "正在加载资源…", 22, UITheme.TextSecondary,
                TextAnchor.MiddleCenter, Root, new Vector2(500, 40), new Vector2(0, -120));
        }

        public void Begin()
        {
            Show();
            StopCoroutineSafe();
            _coroutine = StartCoroutine(SplashRoutine());
        }

        private void StopCoroutineSafe()
        {
            if (_coroutine != null) { StopCoroutine(_coroutine); _coroutine = null; }
        }

        private IEnumerator SplashRoutine()
        {
            float t = 0f;
            while (t < 1.5f)
            {
                t += Time.deltaTime;
                if (_progressText != null)
                    _progressText.text = Localization.Tr("正在加载资源… {0}%", Mathf.FloorToInt(t / 1.5f * 100));
                yield return null;
            }
            StopCoroutineSafe();
            OnSplashDone?.Invoke();
        }
    }
}
