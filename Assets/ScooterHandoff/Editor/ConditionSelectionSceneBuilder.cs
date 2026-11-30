#if UNITY_EDITOR
using ScooterHandoff;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ConditionSelectionSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/condition_selection.unity";

    [MenuItem("Scooter Handoff/Create Quest Condition Selection Scene")]
    public static void CreateConditionSelectionScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        System.IO.Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var camera = Object.FindFirstObjectByType<Camera>();
        if (camera != null)
        {
            camera.name = "Main Camera";
            camera.tag = "MainCamera";
            camera.transform.position = Vector3.zero;
            camera.transform.rotation = Quaternion.identity;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        }
        new GameObject("Condition Selection").AddComponent<ConditionSelectionMenu>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("Created Quest handoff condition selection scene: " + ScenePath);
    }
}
#endif
