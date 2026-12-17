using System.IO;
using System.Linq;
using HyraxDefender.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HyraxDefender.EditorTools
{
    /// <summary>
    /// Makes the game's scenes and puts them in the build, in order:
    /// MainMenu, Instructions, Options, Level_Easy, Level_Medium, Level_Hard, GameOver.
    /// The three level scenes are copies of Level.unity, each set to its own stage.
    /// Menu: Tools > Hyrax Defender > Set Up Scenes (also runs before every build).
    /// </summary>
    public static class SceneSetup
    {
        const string Folder = "Assets/Scenes";

        [MenuItem("Tools/Hyrax Defender/Set Up Scenes")]
        public static void Run()
        {
            string start = EditorSceneManager.GetActiveScene().path;
            MakeDebugLineMaterial();
            var scenes = new[] { $"{Folder}/MainMenu.unity" }
                .Append(MakeScreen<InstructionsScreen>(Session.InstructionsScene))
                .Append(MakeScreen<OptionsScreen>(Session.OptionsScene))
                .Concat(Progression.Order.Select(MakeLevel))
                .Append(MakeScreen<GameOverScreen>(Session.GameOverScene));
            EditorBuildSettings.scenes = scenes.Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
            if (!string.IsNullOrEmpty(start) && !Application.isBatchMode)
                EditorSceneManager.OpenScene(start);
        }

        static string MakeLevel(StageDef stage)
        {
            string path = $"{Folder}/{Session.LevelScene(stage)}.unity";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CopyAsset($"{Folder}/Level.unity", path); // fresh copy, so edits to Level.unity carry over
            var scene = EditorSceneManager.OpenScene(path);
            var level = Object.FindFirstObjectByType<Level>();
            var settings = new SerializedObject(level);
            settings.FindProperty("stageId").stringValue = stage.Id;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
            return path;
        }

        static string MakeScreen<T>(string name) where T : MonoBehaviour
        {
            string path = $"{Folder}/{name}.unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject(name, typeof(T)); // builds its camera, backdrop (with its sun) and UI at runtime
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        /// <summary>Vertex-coloured lines for the AI debug view (kept in Resources so the build has it).</summary>
        static void MakeDebugLineMaterial()
        {
            const string path = "Assets/Resources/Materials/DebugLines.mat";
            Shader shader = Shader.Find("HyraxDefender/DebugLines");
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = shader;
                EditorUtility.SetDirty(existing);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.CreateAsset(new Material(shader), path);
        }
    }
}
