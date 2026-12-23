using System;
using CubeShift.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CubeShift.EditorTools
{
    /// <summary>Play normally from the menu, or isolate one scene for safe designer iteration.</summary>
    [InitializeOnLoad]
    public static class CubeShiftPlayFromLevelOne
    {
        private const string MenuPath = "Assets/Scenes/MainMenu.unity";
        private const string PracticePath = "CubeShift.Editor.PreviewScene";

        static CubeShiftPlayFromLevelOne()
        {
            ApplyStartScene();
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            SessionState.EraseString(PracticePath);
            ApplyStartScene();
        }

        private static void ApplyStartScene()
        {
            string selected = SessionState.GetString(PracticePath, "");
            var preview = string.IsNullOrEmpty(selected) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(selected);
            EditorSceneManager.playModeStartScene = preview != null ? preview : AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPath);
        }

        [MenuItem("Tools/Cube Shift/Play From Main Menu")]
        public static void PlayFromMainMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            SessionState.EraseString(PracticePath);
            ApplyStartScene();
            EditorApplication.isPlaying = true;
        }

        public static void PlayPractice(int level)
        {
            if (!CampaignRules.IsLevel(level) || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string path = $"Assets/Scenes/Level_{level:00}.unity";
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) { Debug.LogError($"Missing practice scene {path}."); return; }
            SessionState.SetString(PracticePath,path);
            ApplyStartScene();
            Debug.Log($"[Cube Shift] Practice: {level:00}. Campaign progress is kept in memory until Play Mode ends.");
            EditorApplication.isPlaying = true;
        }
    }
}
