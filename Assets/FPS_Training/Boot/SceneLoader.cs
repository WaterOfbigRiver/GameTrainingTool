using System;
using UnityEngine.SceneManagement;

namespace FPS_Training.Boot
{
    /// <summary>
    /// 场景加载器实现
    /// </summary>
    public class SceneLoader : ISceneLoader
    {
        public void LoadScene(string sceneName)
        {
            SceneManager.LoadScene(sceneName);
        }

        public void LoadSceneAsync(string sceneName, Action onComplete)
        {
            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op != null) op.completed += _ => onComplete?.Invoke();
        }
    }
}
