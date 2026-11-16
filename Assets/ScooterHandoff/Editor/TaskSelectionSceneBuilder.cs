#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ScooterHandoff;

public static class TaskSelectionSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/task_selection.unity";
    private static readonly string[] TaskScenes =
    {
        ScenePath,
        "Assets/Scenes/folding_latch_Study.unity",
        "Assets/Scenes/saddle_assembly_Study.unity"
    };

    [MenuItem("Scooter Handoff/Create Quest Task Selection Scene")]
    public static void CreateTaskSelectionScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        System.IO.Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var camera = Object.FindFirstObjectByType<Camera>();
        if (camera != null)
        {
            camera.name = "Main Camera";
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0f, 1.6f, 0f);
            camera.transform.rotation = Quaternion.identity;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.035f, 0.045f);
        }
        new GameObject("Quest Task Selection").AddComponent<TaskSelectionMenu>();
        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = TaskScenes.Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
        EditorBuildSettings.scenes = scenes;
        AssetDatabase.SaveAssets();
        Debug.Log("Created Quest task chooser. Regenerate the two study scenes from Scooter Handoff > Create Desktop Pilot Scene before building so their target IDs match the updated task graphs.");
    }
}
#endif
