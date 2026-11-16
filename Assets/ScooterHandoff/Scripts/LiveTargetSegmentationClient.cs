using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Meta.XR;
using UnityEngine;
using UnityEngine.Networking;

namespace ScooterHandoff
{
    /// <summary>
    /// Captures Quest passthrough frames, requests automatic active-target masks from an
    /// external Grounded-SAM2-compatible service, and projects accepted masks into world-space
    /// surfaces using MRUK environment depth. It never asks the participant to draw a prompt.
    /// </summary>
    public sealed class LiveTargetSegmentationClient : MonoBehaviour
    {
        public TaskGraphRunner runner;
        [Tooltip("Scene registry containing researcher-calibrated SpatialTargetAnchor centers for active targets.")]
        public ActiveTargetCueController targetCueController;
        public PassthroughCameraAccess cameraAccess;
        public EnvironmentRaycastManager environmentRaycastManager;
        public Transform worldOverlayRoot;
        [Tooltip("HTTPS URL for the lab GPU inference service. Blank disables frame upload and SAM inference.")]
        public string inferenceEndpoint = "";
        [Tooltip("Optional bearer token shared with the private GPU service.")]
        public string serviceToken = "";
        [Range(0.2f, 2f)] public float inferenceIntervalSeconds = 0.5f;
        [Range(30, 90)] public int jpegQuality = 70;
        [Range(0.1f, 0.95f)] public float minimumDetectionScore = 0.35f;
        [Range(0.01f, 0.80f)] public float maximumMaskAreaFraction = 0.35f;
        public Material surfaceMaterial;
        public Color surfaceColor = new Color(0.05f, 0.95f, 0.82f, 0.78f);

        public string Status { get; private set; } = "Waiting for Quest camera";

        private readonly Dictionary<string, DepthProjectedMaskMesh> surfaces = new Dictionary<string, DepthProjectedMaskMesh>();
        private readonly Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "folding_latch", "folding latch at the steering stem" },
            { "recessed_release_pin", "small recessed release pin in the handlebar" },
            { "rounded_tip_pusher", "small rounded-tip pusher tool" },
            { "folding_handlebar", "handlebar / steering stem" },
            { "seat_post_clamp", "seat-post clamp" },
            { "seat_post", "saddle seat post" },
            { "white_safety_line", "white safety line on the seat post" }
        };
        private Texture2D cpuFrame;
        private float nextCaptureTime;
        private bool requestInFlight;
        private string lastActionId;
        private bool warnedNoEndpoint;
        private bool cameraPermissionRequested;

        [Serializable] private class TargetPrompt { public string id; public string label; public bool hasPoint; public float pointX; public float pointY; }
        [Serializable] private class FrameRequest
        {
            public string frameId, capturedAtUtc, taskId, actionId, phase;
            public int imageWidth, imageHeight;
            public string imageJpegBase64;
            public TargetPrompt[] targets;
        }
        [Serializable] private class FrameResponse { public string frameId; public TargetMask[] targets; }
        [Serializable] private class TargetMask
        {
            public string targetId;
            public float score;
            public int maskWidth, maskHeight;
            public string maskBase64;
        }

        private void OnEnable()
        {
            if (targetCueController == null) targetCueController = FindObjectOfType<ActiveTargetCueController>();
            if (runner != null) runner.StateChanged += OnTaskStateChanged;
            RefreshSurfaces();
        }

        private void OnDisable()
        {
            if (runner != null) runner.StateChanged -= OnTaskStateChanged;
            StopAllCoroutines();
            requestInFlight = false;
        }

        private void OnDestroy()
        {
            if (cpuFrame != null) Destroy(cpuFrame);
        }

        private void Update()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!cameraPermissionRequested)
            {
                cameraPermissionRequested = true;
                UnityEngine.Android.Permission.RequestUserPermission("horizonos.permission.HEADSET_CAMERA");
            }
#endif
            if (runner == null || cameraAccess == null || !PassthroughCameraAccess.IsSupported || !cameraAccess.IsPlaying)
            {
                Status = "Waiting for Quest passthrough camera permission";
                return;
            }
            if (string.IsNullOrWhiteSpace(inferenceEndpoint))
            {
                Status = "Camera ready; GPU inference endpoint is not configured";
                if (!warnedNoEndpoint)
                {
                    Debug.LogWarning("No SAM 2 endpoint configured. This app is not segmenting yet and does not upload camera frames.", this);
                    warnedNoEndpoint = true;
                }
                return;
            }
            if (requestInFlight || Time.unscaledTime < nextCaptureTime || !cameraAccess.IsUpdatedThisFrame ||
                runner.CurrentAction == null || runner.CurrentPhase == GuidancePhase.Complete) return;

            nextCaptureTime = Time.unscaledTime + inferenceIntervalSeconds;
            StartCoroutine(CaptureInferAndProject());
        }

        private void OnTaskStateChanged()
        {
            RefreshSurfaces();
            string actionId = runner == null || runner.CurrentAction == null ? "" : runner.CurrentAction.actionId;
            if (actionId != lastActionId)
            {
                lastActionId = actionId;
                nextCaptureTime = 0f;
            }
        }

        private void RefreshSurfaces()
        {
            if (runner == null) return;
            HashSet<string> activeIds = new HashSet<string>(runner.GetActiveTargetIds());
            foreach (KeyValuePair<string, DepthProjectedMaskMesh> item in surfaces)
            {
                bool active = activeIds.Contains(item.Key) && runner.CurrentPhase != GuidancePhase.Complete;
                item.Value.gameObject.SetActive(active);
                if (!active) item.Value.ClearSurface();
            }
        }

        private IEnumerator CaptureInferAndProject()
        {
            requestInFlight = true;
            TaskAction capturedAction = runner.CurrentAction;
            string[] activeIds = runner.GetActiveTargetIds();
            Vector2Int size = cameraAccess.CurrentResolution;
            if (capturedAction == null || activeIds.Length == 0 || size.x < 2 || size.y < 2)
            {
                requestInFlight = false;
                yield break;
            }

            // Copy MRUK's borrowed CPU camera buffer before encoding it; do not retain or mutate it.
            var cameraPixels = cameraAccess.GetColors();
            if (!cameraPixels.IsCreated || cameraPixels.Length != size.x * size.y)
            {
                Status = "Waiting for a valid Quest camera frame";
                requestInFlight = false;
                yield break;
            }
            if (cpuFrame == null || cpuFrame.width != size.x || cpuFrame.height != size.y)
            {
                if (cpuFrame != null) Destroy(cpuFrame);
                cpuFrame = new Texture2D(size.x, size.y, TextureFormat.RGBA32, false);
            }
            var pixels = new UnityEngine.Color32[cameraPixels.Length];
            cameraPixels.CopyTo(pixels);
            cpuFrame.SetPixels32(pixels);
            cpuFrame.Apply(false, false);
            string frameId = Guid.NewGuid().ToString("N");
            Pose cameraPose = cameraAccess.GetCameraPose();
            if (targetCueController == null) targetCueController = FindObjectOfType<ActiveTargetCueController>();
            var prompts = new TargetPrompt[activeIds.Length];
            for (int i = 0; i < activeIds.Length; i++)
            {
                string label;
                if (!labels.TryGetValue(activeIds[i], out label)) label = activeIds[i].Replace('_', ' ');
                SpatialTargetAnchor anchor = FindAnchor(activeIds[i]);
                if (anchor == null)
                {
                    Status = "Calibrate the active target's 3D center before segmentation: " + activeIds[i];
                    requestInFlight = false;
                    yield break;
                }

                // Meta PCA projects a world position into its current camera viewport.
                // The service uses image coordinates with the origin at the upper-left.
                Vector3 viewport = cameraAccess.WorldToViewportPoint(anchor.WorldCenter);
                if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f ||
                    viewport.y < 0f || viewport.y > 1f)
                {
                    Status = "Active target anchor is outside the camera view: " + activeIds[i];
                    requestInFlight = false;
                    yield break;
                }
                prompts[i] = new TargetPrompt
                {
                    id = activeIds[i],
                    label = label,
                    hasPoint = true,
                    pointX = viewport.x,
                    pointY = 1f - viewport.y
                };
            }
            TaskPlan plan = runner.taskPlanAsset == null ? null : runner.taskPlanAsset.Load();
            var bodyObject = new FrameRequest
            {
                frameId = frameId,
                capturedAtUtc = cameraAccess.Timestamp.ToUniversalTime().ToString("o"),
                taskId = plan == null ? "" : plan.taskId,
                actionId = capturedAction.actionId,
                phase = runner.CurrentPhase.ToString(),
                imageWidth = size.x,
                imageHeight = size.y,
                imageJpegBase64 = Convert.ToBase64String(cpuFrame.EncodeToJPG(jpegQuality)),
                targets = prompts
            };
            Status = "Detecting and segmenting only the active step targets";

            using (var request = new UnityWebRequest(inferenceEndpoint, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(bodyObject)));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrWhiteSpace(serviceToken))
                    request.SetRequestHeader("Authorization", "Bearer " + serviceToken);
                request.timeout = 10;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Status = "GPU inference service unavailable: " + request.error;
                    Debug.LogWarning(Status, this);
                    requestInFlight = false;
                    yield break;
                }

                FrameResponse response = null;
                try { response = JsonUtility.FromJson<FrameResponse>(request.downloadHandler.text); }
                catch (Exception exception) { Debug.LogWarning("Could not parse segmentation response: " + exception.Message, this); }
                if (response == null || response.frameId != frameId || runner.CurrentAction == null ||
                    runner.CurrentAction.actionId != capturedAction.actionId)
                {
                    Status = "Ignored an invalid or stale segmentation result";
                    requestInFlight = false;
                    yield break;
                }

                int updated = 0;
                var acceptedTargetIds = new HashSet<string>();
                if (response.targets != null)
                for (int i = 0; i < response.targets.Length; i++)
                {
                    TargetMask target = response.targets[i];
                    if (target == null || target.score < minimumDetectionScore || !runner.IsActiveTarget(target.targetId) ||
                        target.maskWidth < 2 || target.maskHeight < 2 || string.IsNullOrEmpty(target.maskBase64)) continue;
                    byte[] mask;
                    try { mask = Convert.FromBase64String(target.maskBase64); }
                    catch (FormatException) { continue; }
                    if ((long)target.maskWidth * target.maskHeight != mask.Length) continue;

                    int foregroundPixels = 0;
                    for (int pixel = 0; pixel < mask.Length; pixel++)
                        if (mask[pixel] != 0) foregroundPixels++;
                    float areaFraction = (float)foregroundPixels / mask.Length;
                    if (areaFraction <= 0f || areaFraction > maximumMaskAreaFraction) continue;

                    DepthProjectedMaskMesh mesh = GetOrCreateSurface(target.targetId);
                    bool projected = mesh.UpdateSurfaceFromEnvironmentRaycasts(mask, target.maskWidth,
                        target.maskHeight, cameraAccess, environmentRaycastManager, cameraPose);
                    if (!projected) continue;
                    runner.ReportTargetSeen(target.targetId);
                    acceptedTargetIds.Add(target.targetId);
                    updated++;
                }

                // Never leave a previous frame's target surface displayed after the model
                // loses the current target or returns a mask that fails the area guard.
                for (int i = 0; i < activeIds.Length; i++)
                    if (!acceptedTargetIds.Contains(activeIds[i]) && surfaces.ContainsKey(activeIds[i]))
                        surfaces[activeIds[i]].ClearSurface();

                Status = updated > 0 ? "Spatially anchored 3D target surfaces refreshed" : "Searching for calibrated active targets";
                RefreshSurfaces();
            }
            requestInFlight = false;
        }

        private SpatialTargetAnchor FindAnchor(string targetId)
        {
            if (targetCueController == null || targetCueController.registeredTargets == null) return null;
            for (int i = 0; i < targetCueController.registeredTargets.Length; i++)
            {
                SpatialTargetAnchor candidate = targetCueController.registeredTargets[i];
                if (candidate != null && candidate.targetId == targetId) return candidate;
            }
            return null;
        }

        private DepthProjectedMaskMesh GetOrCreateSurface(string targetId)
        {
            DepthProjectedMaskMesh result;
            if (surfaces.TryGetValue(targetId, out result)) return result;
            var target = new GameObject("Active 3D SAM Surface - " + targetId);
            target.transform.SetParent(worldOverlayRoot != null ? worldOverlayRoot : transform, false);
            target.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            target.AddComponent<MeshFilter>();
            MeshRenderer renderer = target.AddComponent<MeshRenderer>();
            result = target.AddComponent<DepthProjectedMaskMesh>();
            result.pixelStride = 8;
            result.maxNeighborDepthGapMeters = 0.035f;
            renderer.sharedMaterial = surfaceMaterial != null ? surfaceMaterial : CreateSurfaceMaterial();
            target.SetActive(false);
            surfaces.Add(targetId, result);
            return result;
        }

        private Material CreateSurfaceMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) return null;
            var material = new Material(shader) { name = "Active target depth surface" };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", surfaceColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", surfaceColor);
            return material;
        }
    }
}
