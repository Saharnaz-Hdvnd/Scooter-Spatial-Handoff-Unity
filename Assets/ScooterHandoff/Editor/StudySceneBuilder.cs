#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ScooterHandoff;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class StudySceneBuilder
{
    private const string FenderPlanPath = "Assets/ScooterHandoff/TaskData/FrontFenderHeadlight.json";
    private const string FoldingLatchPlanPath = "Assets/ScooterHandoff/TaskData/FoldingLatch.json";
    private const string SaddlePlanPath = "Assets/ScooterHandoff/TaskData/SaddleAssembly.json";
    private const string FrameMaterialPath = "Assets/ScooterHandoff/Materials/ActiveCue.mat";

    [MenuItem("Scooter Handoff/Create Desktop Pilot Scene/Fender and Headlight")]
    private static void CreateFenderScene()
    {
        BuildFenderPilotScene();
    }

    public static void BuildFenderPilotScene()
    {
        CreateScene(FenderPlanPath);
    }

    [MenuItem("Scooter Handoff/Create Desktop Pilot Scene/Folding Latch")]
    private static void CreateFoldingLatchScene()
    {
        BuildFoldingLatchPilotScene();
    }

    public static void BuildFoldingLatchPilotScene()
    {
        CreateScene(FoldingLatchPlanPath);
    }

    [MenuItem("Scooter Handoff/Create Desktop Pilot Scene/Saddle Assembly")]
    private static void CreateSaddleScene()
    {
        BuildSaddleAssemblyPilotScene();
    }

    public static void BuildSaddleAssemblyPilotScene()
    {
        CreateScene(SaddlePlanPath);
    }

    public static void BuildCoreStudyScenes()
    {
        BuildFoldingLatchPilotScene();
        BuildSaddleAssemblyPilotScene();
    }

    private static void CreateScene(string planPath)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        TextAsset planJson = AssetDatabase.LoadAssetAtPath<TextAsset>(planPath);
        if (planJson == null)
        {
            Debug.LogError("Task JSON not found at " + planPath);
            return;
        }

        TaskPlan plan = JsonUtility.FromJson<TaskPlan>(planJson.text);
        if (plan == null || plan.actions == null)
        {
            Debug.LogError("Could not parse task JSON: " + planPath);
            return;
        }

        System.IO.Directory.CreateDirectory("Assets/Scenes");
        AssetDatabase.Refresh();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Camera camera = Object.FindFirstObjectByType<Camera>();
        if (camera != null)
        {
            camera.transform.position = new Vector3(0f, 1.55f, -3.2f);
            camera.transform.rotation = Quaternion.Euler(8f, 0f, 0f);
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        GameObject scooterPresentation = new GameObject("Segmented Scooter Presentation");
        GameObject scooter = ScooterSegmentationPreviewBuilder.CreateSegmentedScooter(
            scooterPresentation.transform,
            new Vector3(0f, 0f, 1.55f),
            Quaternion.identity,
            camera);
        scooterPresentation.AddComponent<QuestDraggablePlacement>().scooterModel = scooter != null ? scooter.transform : null;

        GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cube);
        table.name = "Desktop Pilot Table";
        table.transform.position = new Vector3(0f, 0.72f, 0f);
        table.transform.localScale = new Vector3(1.4f, 0.08f, 0.85f);

        GameObject manager = new GameObject("Task Manager");
        TaskPlanAsset planAsset = manager.AddComponent<TaskPlanAsset>();
        planAsset.taskPlanJson = planJson;
        TaskGraphRunner runner = manager.AddComponent<TaskGraphRunner>();
        runner.taskPlanAsset = planAsset;
        runner.condition = StudyCondition.UserControlled;
        StudyEventLogger logger = manager.AddComponent<StudyEventLogger>();
        logger.participantCode = "PILOT";
        logger.conditionLabel = runner.condition.ToString();
        runner.eventLogger = logger;
        manager.AddComponent<DesktopStudyInput>();

        GameObject handProxy = new GameObject("Desktop Hand Proxy");
        handProxy.transform.position = new Vector3(0f, 1.0f, -0.2f);
        HandTargetProximitySensor handSensor = manager.AddComponent<HandTargetProximitySensor>();
        handSensor.runner = runner;
        handSensor.handPosition = handProxy.transform;

        GameObject panel = new GameObject("Room-Anchored Guidance Card");
        panel.transform.position = new Vector3(0f, 1.55f, -1.7f);
        GameObject backing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        backing.name = "Guidance Card Backing";
        backing.transform.SetParent(panel.transform, false);
        backing.transform.localPosition = new Vector3(0f, -0.04f, 0.035f);
        backing.transform.localScale = new Vector3(0.92f, 0.40f, 0.025f);
        Renderer backingRenderer = backing.GetComponent<Renderer>();
        Shader glassShader = Shader.Find("Unlit/Transparent");
        if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
        backingRenderer.material = new Material(glassShader);
        backingRenderer.material.color = new Color(0.82f, 0.92f, 0.91f, 0.78f);
        Collider backingCollider = backing.GetComponent<Collider>();
        if (backingCollider != null) Object.DestroyImmediate(backingCollider);
        TextMesh instruction = CreateText(panel.transform, "Instruction", "", 0.016f,
            new Vector3(0f, -0.04f, 0.065f));
        instruction.color = new Color(0.04f, 0.16f, 0.17f);
        TextMesh status = CreateText(panel.transform, "Status", "", 0.008f,
            new Vector3(0f, -0.165f, 0.065f));
        status.color = new Color(0.02f, 0.48f, 0.41f);
        TextMesh controls = CreateText(panel.transform, "Quest Controls", "",
            0.010f, new Vector3(0f, -0.19f, 0.055f));
        controls.color = new Color(0.12f, 0.24f, 0.24f);
        GuidancePanelView panelView = panel.AddComponent<GuidancePanelView>();
        panelView.runner = runner;
        panelView.instructionText = instruction;
        panelView.statusText = status;
        panelView.controlsText = controls;
        panel.AddComponent<WorldAnchoredInstructionPanel>();
        panel.AddComponent<QuestDraggablePlacement>();

        string[] targetIds = plan.actions
            .Where(a => a != null && a.targetIds != null)
            .SelectMany(a => a.targetIds)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToArray();

        List<SpatialTargetAnchor> targets = new List<SpatialTargetAnchor>();
        int columns = 5;
        for (int i = 0; i < targetIds.Length; i++)
        {
            string id = targetIds[i];
            float size = IsSmallTarget(id) ? 0.055f : 0.12f;
            float x = (i % columns - (columns - 1) * 0.5f) * 0.22f;
            float z = (i / columns) * 0.24f;
            Vector3 position = new Vector3(x, 0.78f + size * 0.5f, z);

            GameObject targetObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            targetObject.name = "Target_" + id;
            targetObject.transform.position = position;
            targetObject.transform.localScale = new Vector3(size, size, size);

            SpatialTargetAnchor anchor = targetObject.AddComponent<SpatialTargetAnchor>();
            anchor.targetId = id;
            anchor.displayName = MakeLabel(id);
            anchor.targetCollider = targetObject.GetComponent<Collider>();
            anchor.targetRenderer = targetObject.GetComponent<Renderer>();

            GameObject cue = new GameObject("Active Cue");
            cue.transform.SetParent(targetObject.transform, false);
            cue.transform.localPosition = Vector3.zero;
            cue.transform.localRotation = Quaternion.identity;
            cue.transform.localScale = Vector3.one * (1.18f / size);
            BuildBoxFrame(cue.transform, size, Color.cyan, GetFrameMaterial());
            TextMesh label = CreateText(cue.transform, "Target Label", anchor.displayName,
                0.025f, new Vector3(0f, size * 0.9f, 0f));
            label.gameObject.AddComponent<FaceMainCamera>();
            anchor.cueRoot = cue;
            anchor.label = label;
            anchor.SetCueActive(false);
            targets.Add(anchor);
        }

        ActiveTargetCueController cues = manager.AddComponent<ActiveTargetCueController>();
        cues.runner = runner;
        cues.registeredTargets = targets.ToArray();
        HeadPoseTargetAcquisition acquisition = manager.AddComponent<HeadPoseTargetAcquisition>();
        acquisition.runner = runner;
        acquisition.headPose = camera != null ? camera.transform : null;
        acquisition.registeredTargets = targets.ToArray();

        string scenePath = "Assets/Scenes/" + plan.taskId + "_Study.unity";
        EditorSceneManager.SaveScene(scene, scenePath);
        List<EditorBuildSettingsScene> buildScenes = EditorBuildSettings.scenes.ToList();
        if (!buildScenes.Exists(item => item.path == scenePath))
            buildScenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = buildScenes.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("Created desktop pilot scene for " + plan.taskName + " at " + scenePath);
    }

    private static bool IsSmallTarget(string id)
    {
        string value = id.ToLowerInvariant();
        return value.Contains("screw") || value.Contains("nut") || value.Contains("washer") ||
               value.Contains("hole") || value.Contains("mount") || value.Contains("sleeve");
    }

    private static string MakeLabel(string id)
    {
        return string.Join(" ", id.Split('_')).ToUpperInvariant();
    }

    private static TextMesh CreateText(Transform parent, string name, string value,
        float characterSize, Vector3 localPosition)
    {
        GameObject textObject = new GameObject(name);
        textObject.transform.SetParent(parent, false);
        textObject.transform.localPosition = localPosition;
        textObject.transform.localScale = Vector3.one;
        TextMesh text = textObject.AddComponent<TextMesh>();
        text.text = value;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.characterSize = characterSize;
        text.fontSize = 48;
        // Panels and camera-facing target labels turn toward the viewer; flip the
        // local X axis so the glyphs remain readable instead of mirrored.
        textObject.transform.localScale = new Vector3(-1f, 1f, 1f);
        text.color = new Color(0.04f, 0.16f, 0.17f);
        return text;
    }

    private static Material GetFrameMaterial()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(FrameMaterialPath);
        if (material != null) return material;
        System.IO.Directory.CreateDirectory("Assets/ScooterHandoff/Materials");
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        material = new Material(shader);
        material.color = Color.cyan;
        AssetDatabase.CreateAsset(material, FrameMaterialPath);
        AssetDatabase.SaveAssets();
        return material;
    }

    private static void BuildBoxFrame(Transform parent, float size, Color color, Material material)
    {
        material.color = color;
        float half = size * 0.52f;
        Vector3[] corners = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corners[i] = new Vector3((i & 1) == 0 ? -half : half,
                (i & 2) == 0 ? -half : half, (i & 4) == 0 ? -half : half);

        for (int i = 0; i < 8; i++)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                int other = i ^ (1 << axis);
                if (i >= other) continue;
                GameObject edgeObject = new GameObject("Frame Edge");
                edgeObject.transform.SetParent(parent, false);
                LineRenderer line = edgeObject.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.positionCount = 2;
                line.SetPosition(0, corners[i]);
                line.SetPosition(1, corners[other]);
                line.startWidth = 0.004f;
                line.endWidth = 0.004f;
                line.material = material;
                line.startColor = color;
                line.endColor = color;
            }
        }
    }
}
#endif
