#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ScooterHandoff;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.Meta;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using Unity.XR.CoreUtils;
using UnityEngine.XR.ARFoundation;
using UnityEngine.SceneManagement;
using Meta.XR;

public static class QuestBuildSetup
{
    private const string OutputPath = "Builds/Quest/ScooterHandoffStudy.apk";
    private const string TaskSelectionScene = "Assets/Scenes/task_selection.unity";
    private static readonly string[] StudyScenes =
    {
        "Assets/Scenes/folding_latch_Study.unity",
        "Assets/Scenes/saddle_assembly_Study.unity"
    };

    [MenuItem("Scooter Handoff/Quest/Configure, Build and Deploy")]
    public static void ConfigureBuildAndDeploy()
    {
        TaskSelectionSceneBuilder.CreateTaskSelectionScene();
        ConfigureProject();
        ConfigureScenes();
        ConfigureTaskSelectionScene();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new System.Exception("Unity could not switch this project to Android.");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { TaskSelectionScene }.Concat(StudyScenes).ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        });

        if (report.summary.result != BuildResult.Succeeded)
            throw new System.Exception("Quest APK build failed: " + report.summary.result + ". Check Editor.log for details.");

        Debug.Log("Quest APK built at " + System.IO.Path.GetFullPath(OutputPath) + " (" + report.summary.totalSize + " bytes). Install it with the Quest connected over USB.");
    }

    private static void ConfigureProject()
    {
        // Passthrough Camera Access is required for live Quest RGB frames. PCA also
        // requires passthrough support in Meta's project manifest configuration.
        var metaProjectConfig = OVRProjectConfig.CachedProjectConfig;
        if (metaProjectConfig == null)
            throw new System.Exception("Meta Quest project configuration is unavailable.");
        metaProjectConfig.isPassthroughCameraAccessEnabled = true;
        if (metaProjectConfig.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.None)
            metaProjectConfig.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
        EditorUtility.SetDirty(metaProjectConfig);

        PlayerSettings.productName = "Scooter Spatial Handoff Study";
        PlayerSettings.companyName = "Saharnaz Hdvnd";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.saharnaz.scooterhandoffstudy");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        EditorUserBuildSettings.buildAppBundle = false;

        var xrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        var perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(xrSettingsPath);
        if (perTarget == null)
        {
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perTarget, xrSettingsPath);
        }
        EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perTarget, true);
        if (!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
            perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

        var androidGeneral = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
        androidGeneral.InitManagerOnStart = true;
        var manager = perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        var loader = AssetDatabase.LoadAssetAtPath<OpenXRLoader>("Assets/XR/Loaders/OpenXRLoader.asset");
        if (loader == null)
        {
            loader = ScriptableObject.CreateInstance<OpenXRLoader>();
            loader.name = "OpenXRLoader";
            AssetDatabase.CreateAsset(loader, "Assets/XR/Loaders/OpenXRLoader.asset");
        }
        if (!manager.TrySetLoaders(new List<XRLoader> { loader }))
            throw new System.Exception("Could not assign the OpenXR loader for Android.");
        manager.automaticLoading = true;
        manager.automaticRunning = true;

        var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (openXr == null) throw new System.Exception("Android OpenXR settings asset is missing.");
        EnableFeature<MetaXRFeature>(openXr);
        EnableFeature<MetaQuestFeature>(openXr);
        EnableFeature<OculusTouchControllerProfile>(openXr);
        EnableFeature<HandInteractionProfile>(openXr);
        EnableFeature<ARCameraFeature>(openXr);
        EnableFeature<ARSessionFeature>(openXr);
        openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        EditorUtility.SetDirty(openXr);
        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(androidGeneral);
        EditorUtility.SetDirty(perTarget);
        AssetDatabase.SaveAssets();
    }

    private static void EnableFeature<T>(OpenXRSettings settings) where T : OpenXRFeature
    {
        var feature = settings.GetFeature<T>();
        if (feature == null) throw new System.Exception("OpenXR feature not found: " + typeof(T).Name);
        feature.enabled = true;
        EditorUtility.SetDirty(feature);
    }


    private static void ConfigureTaskSelectionScene()
    {
        var scene = EditorSceneManager.OpenScene(TaskSelectionScene, OpenSceneMode.Single);
        var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true))
            .FirstOrDefault(cam => cam.CompareTag("MainCamera"));
        if (camera == null) throw new System.Exception("Task selection scene has no Main Camera.");
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        Transform rig = camera.transform.parent;
        if (rig == null || rig.GetComponent<XROrigin>() == null)
        {
            rig = new GameObject("XR Origin").transform;
            rig.position = Vector3.zero;
            camera.transform.SetParent(rig, false);
            camera.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            camera.transform.localRotation = Quaternion.identity;
            var origin = rig.gameObject.AddComponent<XROrigin>();
            origin.Camera = camera;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 0f;
        }
        var pose = camera.GetComponent<TrackedPoseDriver>();
        if (pose == null) pose = camera.gameObject.AddComponent<TrackedPoseDriver>();
        pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        pose.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        pose.positionInput = new InputActionProperty(new InputAction("HMD Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
        pose.rotationInput = new InputActionProperty(new InputAction("HMD Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
        if (camera.GetComponent<ARCameraManager>() == null) camera.gameObject.AddComponent<ARCameraManager>();
        if (camera.GetComponent<ARCameraBackground>() == null) camera.gameObject.AddComponent<ARCameraBackground>();
        if (scene.GetRootGameObjects().All(go => go.GetComponent<ARSession>() == null)) new GameObject("AR Session").AddComponent<ARSession>();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void ConfigureScenes()
    {
        foreach (var path in StudyScenes)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var camera = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                .FirstOrDefault(cam => cam.CompareTag("MainCamera"));
            if (camera == null) throw new System.Exception("No Main Camera in " + path);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);

            var managerObject = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "Task Manager");
            if (managerObject == null) throw new System.Exception("Task Manager missing in " + path);
            var runner = managerObject.GetComponent<TaskGraphRunner>();
            runner.condition = StudyCondition.UserControlled;
            var sensor = managerObject.GetComponent<HandTargetProximitySensor>();
            var oldInput = managerObject.GetComponent<DesktopStudyInput>();
            if (oldInput != null) oldInput.enabled = false;

            Transform rig = camera.transform.parent;
            if (rig == null || rig.GetComponent<XROrigin>() == null)
            {
                Vector3 originalWorldPosition = camera.transform.position;
                rig = new GameObject("XR Origin").transform;
                rig.position = new Vector3(0f, 0f, originalWorldPosition.z);
                camera.transform.SetParent(rig, true);
                camera.transform.localPosition = Vector3.zero;
                camera.transform.localRotation = Quaternion.identity;
                var origin = rig.gameObject.AddComponent<XROrigin>();
                origin.Camera = camera;
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.CameraYOffset = 0f;
            }
            else
            {
                var origin = rig.GetComponent<XROrigin>();
                origin.Camera = camera;
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.CameraYOffset = 0f;
            }

            var pose = camera.GetComponent<TrackedPoseDriver>();
            if (pose == null) pose = camera.gameObject.AddComponent<TrackedPoseDriver>();
            pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            pose.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            pose.positionInput = new InputActionProperty(new InputAction("HMD Position", InputActionType.Value,
                "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            pose.rotationInput = new InputActionProperty(new InputAction("HMD Rotation", InputActionType.Value,
                "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));

            if (camera.GetComponent<ARCameraManager>() == null) camera.gameObject.AddComponent<ARCameraManager>();
            if (camera.GetComponent<ARCameraBackground>() == null) camera.gameObject.AddComponent<ARCameraBackground>();
            if (scene.GetRootGameObjects().All(go => go.GetComponent<ARSession>() == null))
                new GameObject("AR Session").AddComponent<ARSession>();

            ConfigureAutomaticVision(scene, camera, managerObject, runner);

            Transform handProxy = managerObject.transform.Find("Quest Right Controller Proxy");
            if (handProxy == null)
            {
                var proxyObject = new GameObject("Quest Right Controller Proxy");
                handProxy = proxyObject.transform;
                handProxy.SetParent(managerObject.transform, false);
            }
            sensor.runner = runner;
            sensor.handPosition = handProxy;
            var questInput = managerObject.GetComponent<QuestControllerStudyInput>();
            if (questInput == null) questInput = managerObject.AddComponent<QuestControllerStudyInput>();
            questInput.runner = runner;
            questInput.proximitySensor = sensor;
            questInput.xrOrigin = rig;
            questInput.handProxy = handProxy;

            var panelView = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GuidancePanelView>(true)).FirstOrDefault();
            if (panelView != null && panelView.controlsText != null)
                panelView.controlsText.text = "QUEST CONTROLS\nA: Complete / Next when ready\nB: Back / Recover\nX: Pin guidance\nY: Safety notes (show or hide)\nGrip: pickup candidate\nTask completion: A returns to task chooser";

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }

    private static void ConfigureAutomaticVision(Scene scene, Camera camera, GameObject managerObject, TaskGraphRunner runner)
    {
        var cameraAccess = camera.GetComponent<PassthroughCameraAccess>();
        if (cameraAccess == null) cameraAccess = camera.gameObject.AddComponent<PassthroughCameraAccess>();
        cameraAccess.RequestedResolution = new Vector2Int(640, 480);

        var raycast = managerObject.GetComponent<EnvironmentRaycastManager>();
        if (raycast == null) raycast = managerObject.AddComponent<EnvironmentRaycastManager>();
        raycast.enabled = true;

        var vision = managerObject.GetComponent<LiveTargetSegmentationClient>();
        if (vision == null) vision = managerObject.AddComponent<LiveTargetSegmentationClient>();
        vision.runner = runner;
        vision.cameraAccess = cameraAccess;
        vision.environmentRaycastManager = raycast;
        vision.maximumMaskAreaFraction = 0.35f;
        var targetCueController = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<ActiveTargetCueController>(true))
            .FirstOrDefault();
        vision.targetCueController = targetCueController;
        vision.inferenceEndpoint = System.Environment.GetEnvironmentVariable("SCOOTER_SAM2_ENDPOINT") ?? "";

        // Quest builds must use live detections, not desktop placeholder cubes or gaze-only readiness.
        var gazeAcquisition = managerObject.GetComponent<HeadPoseTargetAcquisition>();
        if (gazeAcquisition != null) gazeAcquisition.enabled = false;
        foreach (var cueController in scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<ActiveTargetCueController>(true)))
            cueController.enabled = false;
        foreach (var target in scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<SpatialTargetAnchor>(true)))
            target.SetCueActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
    }
}
#endif
