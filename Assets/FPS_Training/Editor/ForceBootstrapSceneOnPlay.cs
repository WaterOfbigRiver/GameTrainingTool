using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FPS_Training.Editor
{
    // 防"空场景进 Play"：本项目的地面/灯光/玩家/相机/UI 全部由 GameBootstrap 在运行时装配，
    // 场景里若没有 GameBootstrap，进 Play 后只剩默认相机对着天空盒，表现为"啥都没有"。
    // 因此在进入 Play 前（ExitingEditMode）检查当前活动场景是否为启动场景 BootstrapScene，
    // 不是则自动切换；当前场景有未保存改动时先弹保存提示，避免误丢工作。
    [InitializeOnLoad]
    public static class ForceBootstrapSceneOnPlay
    {
        private const string BootstrapScenePath = "Assets/FPS_Training/Boot/BootstrapScene.unity";

        static ForceBootstrapSceneOnPlay()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode)
                return;

            var active = SceneManager.GetActiveScene();
            if (active.path == BootstrapScenePath)
                return;

            // 未保存的改动先问一句；用户选"取消"则中止进入 Play。
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorApplication.isPlaying = false;
                return;
            }

            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[FPS_Training] 无法打开启动场景 {BootstrapScenePath}，已中止进入 Play。");
                EditorApplication.isPlaying = false;
                return;
            }

            Debug.Log($"[FPS_Training] 当前场景不是启动场景，已自动切换到 {BootstrapScenePath} 再进入 Play。");
        }
    }
}
