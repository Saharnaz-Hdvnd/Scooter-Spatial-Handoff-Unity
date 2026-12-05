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
using UnityEngine.XR.Hands.OpenXR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.ARFoundation;
using UnityEngine.SceneManagement;
using Meta.XR;
using Meta.XR.MRUtilityKit;

public static class QuestBuildSetup
{
    private const string OutputPath = "Builds/Quest/ScooterHandoffStudy.apk";
    private const string ConditionSelectionScene = "Assets/Scenes/condition_selection.unity";
    private const string TaskSelectionScene = "Assets/Scenes/task_selection.unity";
    private const string MrukPrefabPath = "Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab";
    private const string OvrCameraRigPrefabPath = "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";
    private static readonly string[] StudyScenes =
    {
        "Assets/Scenes/folding_latch_Study.unity",
        "Assets/Scenes/saddle_assembly_Study.unity"
    };

    [MenuItem("Scooter Handoff/Quest/Configure, Build and Deploy")]
    public static void ConfigureBuildAndDeploy()
    {
        ConditionSelectionSceneBuilder.CreateConditionSelectionScene();
        TaskSelectionSceneBuilder.CreateTaskSelectionScene();
        StudySceneBuilder.BuildCoreStudyScenes();
        ConfigureProject();
        ConfigureScenes();
        ConfigureEntryScene(ConditionSelectionScene);
        ConfigureEntryScene(TaskSelectionScene);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ConditionSelectionScene, true),
            new EditorBuildSettingsScene(TaskSelectionScene, true),
            new EditorBuildSettingsScene(StudyScenes[0], true),
            new EditorBuildSettingsScene(StudyScenes[1], true)
        };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(OutputPath));

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            throw new System.Exception("Unity could not switch this project to Android.");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ConditionSelectionScene, TaskSelectionScene }.Concat(StudyScenes).ToArray(),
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
        // The app uses compositor passthrough only; it does not read RGB camera frames.
        var metaProjectConfig = OVRProjectConfig.CachedProjectConfig;
        if (metaProjectConfig == null)
            throw new System.Exception("Meta Quest project configuration is unavailable.");
        metaProjectConfig.isPassthroughCameraAccessEnabled = false;
        metaProjectConfig.insightPassthroughEnabled = true;
        metaProjectConfig.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
        metaProjectConfig.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        metaProjectConfig.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
        if (metaProjectConfig.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.None)
            metaProjectConfig.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
        EditorUtility.SetDirty(metaProjectConfig);

        PlayerSettings.productName = "Scooter Spatial Handoff Computer Control Prototype";
        PlayerSettings.companyName = "Saharnaz Hdvnd";
        // Keep this prototype install separate from the existing working APK.
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.saharnaz.scooterhandoffcomputercontrol");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.bundleVersionCode = 5;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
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
        EnableFeature<HandTracking>(openXr);
        EnableFeature<MetaHandTrackingAim>(openXr);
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


    private static void ConfigureEntryScene(string scenePath)
    {
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true))
            .FirstOrDefault(cam => cam.CompareTag("MainCamera"));
        if (camera == null) throw new System.Exception("Entry scene has no Main Camera: " + scenePath);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        Transform rig = camera.transform.parent;
        if (rig == null || rig.GetComponent<XROrigin>() == null)
        {
            rig = new GameObject("XR Origin").transform;
            rig.position = Vector3.zero;
            camera.transform.SetParent(rig, false);
            camera.transform.localPosition = Vector3.zero;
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
        camera.transform.localPosition = Vector3.zero;
        if (scene.GetRootGameObjects().All(go => go.GetComponent<ARSession>() == null)) new GameObject("AR Session").AddComponent<ARSession>();
        EnsurePassthrough(scene);
        var rayObject = scene.GetRootGameObjects().FirstOrDefault(go => go.GetComponent<QuestRayInteractor>() != null);
        if (rayObject == null) rayObject = new GameObject("Quest Ray Interactor");
        var rayInteractor = rayObject.GetComponent<QuestRayInteractor>();
        if (rayInteractor == null) rayInteractor = rayObject.AddComponent<QuestRayInteractor>();
        rayInteractor.xrOrigin = camera.transform.parent;
        var rayInteractors = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<QuestRayInteractor>(true)).ToArray();
        foreach (var duplicate in rayInteractors)
            if (duplicate != null && duplicate != rayInteractor) UnityEngine.Object.DestroyImmediate(duplicate);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void EnsurePassthrough(Scene scene)
    {
        OVRManager[] managers = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<OVRManager>(true)).ToArray();
        OVRManager manager = managers.FirstOrDefault(candidate => candidate.GetComponentInParent<OVRCameraRig>() != null)
            ?? managers.FirstOrDefault();
        if (manager == null) manager = new GameObject("OVR Manager").AddComponent<OVRManager>();
        foreach (OVRManager duplicate in managers)
            if (duplicate != null && duplicate != manager) UnityEngine.Object.DestroyImmediate(duplicate);
        manager.isInsightPassthroughEnabled = true;

        OVRPassthroughLayer layer = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<OVRPassthroughLayer>(true)).FirstOrDefault();
        if (layer == null) layer = new GameObject("OVR Passthrough Underlay").AddComponent<OVRPassthroughLayer>();
        layer.hidden = false;
        layer.enabled = true;
        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(layer);
    }

    private static MRUK EnsureQrTracker(Scene scene)
    {
        MRUK mruk = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<MRUK>(true)).FirstOrDefault();
        if (mruk == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MrukPrefabPath);
            if (prefab == null)
                throw new System.Exception("MRUK prefab not found at " + MrukPrefabPath);
            GameObject instance = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            if (instance == null)
                throw new System.Exception("Could not add MRUK prefab to " + scene.name);
            mruk = instance.GetComponentInChildren<MRUK>(true);
        }

        if (mruk == null || mruk.SceneSettings == null)
            throw new System.Exception("MRUK scene settings are missing in " + scene.name);

        var trackerConfiguration = mruk.SceneSettings.TrackerConfiguration;
        trackerConfiguration.QRCodeTrackingEnabled = true;
        mruk.SceneSettings.TrackerConfiguration = trackerConfiguration;
        EditorUtility.SetDirty(mruk);
        return mruk;
    }

    private static OVRCameraRig EnsureMetaCameraRig(Scene scene)
    {
        OVRCameraRig cameraRig = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<OVRCameraRig>(true)).FirstOrDefault();
        if (cameraRig == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OvrCameraRigPrefabPath);
            if (prefab == null)
                throw new System.Exception("Meta Camera Rig prefab not found at " + OvrCameraRigPrefabPath);
            GameObject instance = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            if (instance == null)
                throw new System.Exception("Could not add Meta Camera Rig to " + scene.name);
            cameraRig = instance.GetComponentInChildren<OVRCameraRig>(true);
        }

        if (cameraRig == null)
            throw new System.Exception("Meta Camera Rig component is missing in " + scene.name);

        // The study scene renders through its Unity XR Origin. MRUK also expects
        // Meta's Camera Rig in the scene for tracking-space and anchor support,
        // but its duplicate eye cameras must never render or become Camera.main.
        cameraRig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        cameraRig.disableEyeAnchorCameras = true;
        foreach (var camera in cameraRig.GetComponentsInChildren<Camera>(true))
        {
            camera.enabled = false;
            camera.tag = "Untagged";
        }
        foreach (var listener in cameraRig.GetComponentsInChildren<AudioListener>(true))
            listener.enabled = false;

        EditorUtility.SetDirty(cameraRig);
        return cameraRig;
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
            var oldInput = managerObject.GetComponent<DesktopStudyInput>();
            if (oldInput != null) oldInput.enabled = false;

            Transform rig = camera.transform.parent;
            if (rig == null || rig.GetComponent<XROrigin>() == null)
            {
                Vector3 originalWorldPosition = camera.transform.position;
                rig = new GameObject("XR Origin").transform;
                rig.position = Vector3.zero;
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

            if (scene.GetRootGameObjects().All(go => go.GetComponent<ARSession>() == null))
                new GameObject("AR Session").AddComponent<ARSession>();
            EnsureMetaCameraRig(scene);
            EnsurePassthrough(scene);

            EnsureQrTracker(scene);

            QrMarkerStepProgress markerProgress = managerObject.GetComponent<QrMarkerStepProgress>();
            if (markerProgress == null) markerProgress = managerObject.AddComponent<QrMarkerStepProgress>();
            markerProgress.runner = runner;

            ComputerControlTaskMenuShortcut taskMenuShortcut = managerObject.GetComponent<ComputerControlTaskMenuShortcut>();
            if (taskMenuShortcut == null) taskMenuShortcut = managerObject.AddComponent<ComputerControlTaskMenuShortcut>();
            taskMenuShortcut.runner = runner;

            ConfigureOfflineGuidance(scene, managerObject, runner);

            var rayInteractors = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<QuestRayInteractor>(true)).ToArray();
            var rayInteractor = managerObject.GetComponent<QuestRayInteractor>();
            if (rayInteractor == null) rayInteractor = managerObject.AddComponent<QuestRayInteractor>();
            foreach (var duplicate in rayInteractors)
                if (duplicate != null && duplicate != rayInteractor) UnityEngine.Object.DestroyImmediate(duplicate);
            rayInteractor.xrOrigin = rig;

            var panelView = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GuidancePanelView>(true)).FirstOrDefault();
            if (panelView != null)
            {
                panelView.qrMarkerProgress = markerProgress;
                if (panelView.controlsText != null)
                    panelView.controlsText.text = "";
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }

    private static void ConfigureOfflineGuidance(Scene scene, GameObject managerObject, TaskGraphRunner runner)
    {
        // Keep passthrough presentation available, but do not request or upload camera frames
        // for SAM. The guidance flow is entirely local and participant-controlled.
        var vision = managerObject.GetComponent<LiveTargetSegmentationClient>();
        if (vision != null)
        {
            vision.inferenceEndpoint = "";
            vision.enabled = false;
        }
        var gazeAcquisition = managerObject.GetComponent<HeadPoseTargetAcquisition>();
        if (gazeAcquisition != null) gazeAcquisition.enabled = false;
        var handSensor = managerObject.GetComponent<HandTargetProximitySensor>();
        if (handSensor != null) handSensor.enabled = false;
        foreach (var cueController in scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<ActiveTargetCueController>(true)))
            cueController.enabled = false;
        // Offline guidance uses no target outlines or visible pointer beams. Options
        // remain selectable by hidden pointer hit-testing with trigger/pinch input.
        foreach (var line in scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<LineRenderer>(true)))
            line.enabled = false;
        foreach (var target in scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<SpatialTargetAnchor>(true)))
        {
            target.SetCueActive(false);
            if (target.targetRenderer != null) target.targetRenderer.enabled = false;
            if (target.targetCollider != null) target.targetCollider.enabled = false;
        }
        GameObject desktopTable = scene.GetRootGameObjects().FirstOrDefault(go => go.name == "Desktop Pilot Table");
        if (desktopTable != null) desktopTable.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
    }
}
#endif
