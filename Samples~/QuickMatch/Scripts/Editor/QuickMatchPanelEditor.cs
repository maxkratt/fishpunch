using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FishPunch.Samples.QuickMatch.Editor
{
    /// <summary>
    /// Inspector for <see cref="QuickMatchPanel"/>: its fields, and a warning with a fix while the sample's two scenes are not in the build.
    /// </summary>
    [CustomEditor(typeof(QuickMatchPanel))]
    public class QuickMatchPanelEditor : UnityEditor.Editor
    {
        /// <summary>
        /// The paths of the sample's scenes that are missing from, or disabled in, the build.
        /// </summary>
        private readonly List<string> _missingScenePaths = new();

        private void OnEnable() => FindMissingScenes();

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            if (_missingScenePaths.Count == 0)
                return;

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Quick Match loads its scenes by name, and importing a sample does not add them to the build.", MessageType.Warning);

            if (GUILayout.Button("Add both scenes to the build"))
                AddMissingScenes();
        }

        private void FindMissingScenes()
        {
            _missingScenePaths.Clear();

            foreach (string sceneGuid in AssetDatabase.FindAssets($"{QuickMatchSession.MenuSceneName} t:Scene"))
            {
                string scenePath = AssetDatabase.GUIDToAssetPath(sceneGuid);
                string sceneName = Path.GetFileNameWithoutExtension(scenePath);

                if (sceneName is not (QuickMatchSession.MenuSceneName or QuickMatchSession.GameSceneName))
                    continue;

                if (!IsSceneInBuild(scenePath))
                    _missingScenePaths.Add(scenePath);
            }

            // The menu goes in first, so a build with no other scenes starts on it.
            _missingScenePaths.Sort((a, b) => IsMenuScene(b).CompareTo(IsMenuScene(a)));
        }

        private void AddMissingScenes()
        {
            List<EditorBuildSettingsScene> buildScenes = new(EditorBuildSettings.scenes);

            foreach (string scenePath in _missingScenePaths)
            {
                buildScenes.RemoveAll(buildScene => buildScene.path == scenePath);
                buildScenes.Add(new EditorBuildSettingsScene(scenePath, true));
            }

            EditorBuildSettings.scenes = buildScenes.ToArray();
            FindMissingScenes();
        }

        private static bool IsMenuScene(string scenePath) => Path.GetFileNameWithoutExtension(scenePath) == QuickMatchSession.MenuSceneName;

        private static bool IsSceneInBuild(string scenePath)
        {
            foreach (EditorBuildSettingsScene buildScene in EditorBuildSettings.scenes)
            {
                if (buildScene.path == scenePath && buildScene.enabled)
                    return true;
            }

            return false;
        }
    }
}
