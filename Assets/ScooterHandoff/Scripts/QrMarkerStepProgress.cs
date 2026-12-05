using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.Android;

namespace ScooterHandoff
{
    /// <summary>Advances the current instruction when its printed marker is viewed.</summary>
    public sealed class QrMarkerStepProgress : MonoBehaviour
    {
        public TaskGraphRunner runner;
        public bool enableQrTracking = true;

        private readonly List<MRUKTrackable> trackables = new List<MRUKTrackable>();
        private readonly Dictionary<string, List<MRUKTrackable>> byPayload = new Dictionary<string, List<MRUKTrackable>>();
        private readonly List<MRUKTrackable> scratch = new List<MRUKTrackable>();
        private MRUK subscribedMruk;
        private string activeActionId;
        private bool pinDecodedDuringStep;
        private float conditionSince = -1f;
        private bool runnerSubscribed;
        private bool trackerRecoveryStarted;
        private bool trackerRetryAttempted;
        private bool trackerRetryInProgress;
        private bool trackerStartupFailed;
        public string StatusMessage { get; private set; } = "QR tracker is starting…";

        private void OnEnable()
        {
            SubscribeRunner();
        }

        private void Start()
        {
            if (runner == null)
            {
                Debug.LogError("QrMarkerStepProgress needs a TaskGraphRunner.", this);
                enabled = false;
                return;
            }

            SubscribeRunner();
            // MRUK is configured to load device scene data on startup and owns
            // the Scene Data permission flow. Do not issue a second concurrent
            // request here: Unity may silently drop it and MRUK can miss its
            // permission callback.
            TryAttachToMruk();
            UpdateStatusMessage();
            OnRunnerStateChanged();
        }

        private void OnDisable()
        {
            if (runnerSubscribed && runner != null) runner.StateChanged -= OnRunnerStateChanged;
            runnerSubscribed = false;
            if (subscribedMruk != null)
            {
                subscribedMruk.SceneSettings.TrackableAdded.RemoveListener(OnTrackableAdded);
                subscribedMruk.SceneSettings.TrackableRemoved.RemoveListener(OnTrackableRemoved);
            }
            StopAllCoroutines();
            trackerRecoveryStarted = false;
            trackerRetryAttempted = false;
            trackerRetryInProgress = false;
            trackerStartupFailed = false;
        }

        private void SubscribeRunner()
        {
            if (runner == null || runnerSubscribed) return;
            runner.StateChanged += OnRunnerStateChanged;
            runnerSubscribed = true;
        }

        private void Update()
        {
            if (StudySessionState.SelectedCondition != StudyCondition.ComputerControlled) return;
            if (subscribedMruk == null) TryAttachToMruk();
            if (subscribedMruk == null) return;
            RefreshTrackables();
            UpdateStatusMessage();
            TaskAction action = runner.CurrentAction;
            if (action == null || runner.CurrentPhase != GuidancePhase.Work || runner.IsReviewingCompletedAction ||
                action.targetIds == null || action.targetIds.Length == 0) return;
            string payload = action.targetIds[0];
            if (payload == "folding_latch" || payload == "recessed_release_pin")
            {
                if (payload == "recessed_release_pin" && pinDecodedDuringStep)
                {
                    pinDecodedDuringStep = false;
                    runner.ReportValidatedCompletion(CompletionEvidence.ValidatedSensor, "Decoded QR: " + payload);
                    return;
                }
                if (byPayload.TryGetValue(payload, out var matches))
                    foreach (var marker in matches)
                        if (marker.IsTracked)
                        {
                            runner.ReportValidatedCompletion(CompletionEvidence.ValidatedSensor, "Detected QR: " + payload);
                            break;
                        }
                return;
            }
            var camera = Camera.main;
            bool looking = false;
            if (camera != null && byPayload.TryGetValue(payload, out var markers))
                foreach (var marker in markers)
                    if (marker.IsTracked && Vector3.Angle(camera.transform.forward,
                        marker.transform.position - camera.transform.position) < 20f) looking = true;
            if (!looking) { conditionSince = -1f; return; }
            if (conditionSince < 0f) conditionSince = Time.unscaledTime;
            if (Time.unscaledTime - conditionSince >= 0.65f)
                runner.ReportValidatedCompletion(CompletionEvidence.ValidatedSensor, "Looked at QR: " + payload);
        }

        private void TryAttachToMruk()
        {
            if (MRUK.Instance == null) return;
            subscribedMruk = MRUK.Instance;
            subscribedMruk.SceneSettings.TrackableAdded.AddListener(OnTrackableAdded);
            subscribedMruk.SceneSettings.TrackableRemoved.AddListener(OnTrackableRemoved);

            if (enableQrTracking)
            {
                var configuration = subscribedMruk.SceneSettings.TrackerConfiguration;
                configuration.QRCodeTrackingEnabled = true;
                subscribedMruk.SceneSettings.TrackerConfiguration = configuration;
                Debug.Log($"[Scooter QR] Requested QR tracking. Supported={subscribedMruk.QRCodeTrackingSupported}; ScenePermission={Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission)}.", this);
                if (!trackerRecoveryStarted)
                {
                    trackerRecoveryStarted = true;
                    StartCoroutine(MonitorQrTrackerStartup());
                }
            }
            RefreshTrackables();
        }

        private void OnTrackableAdded(MRUKTrackable trackable)
        {
            AddTrackable(trackable);
            if (trackable != null && trackable.TrackableType == OVRAnchor.TrackableType.QRCode)
            {
                var action = runner.CurrentAction;
                if (trackable.MarkerPayloadString == "recessed_release_pin" &&
                    runner.CurrentPhase == GuidancePhase.Work && action?.targetIds != null &&
                    action.targetIds.Length > 0 && action.targetIds[0] == trackable.MarkerPayloadString)
                    pinDecodedDuringStep = true;
                Debug.Log($"[Scooter QR] Detected payload '{trackable.MarkerPayloadString}'.", this);
            }
        }

        private void OnTrackableRemoved(MRUKTrackable trackable)
        {
            if (trackable != null) trackables.Remove(trackable);
        }

        private void AddTrackable(MRUKTrackable trackable)
        {
            if (trackable == null || trackable.TrackableType != OVRAnchor.TrackableType.QRCode) return;
            if (!trackables.Contains(trackable)) trackables.Add(trackable);
        }

        private void RefreshTrackables()
        {
            byPayload.Clear();
            subscribedMruk.GetTrackables(scratch);
            for (int i = 0; i < scratch.Count; i++) AddTrackable(scratch[i]);

            for (int i = trackables.Count - 1; i >= 0; i--)
            {
                MRUKTrackable trackable = trackables[i];
                if (trackable == null)
                {
                    trackables.RemoveAt(i);
                    continue;
                }
                if (trackable.TrackableType != OVRAnchor.TrackableType.QRCode ||
                    string.IsNullOrWhiteSpace(trackable.MarkerPayloadString)) continue;

                if (!byPayload.TryGetValue(trackable.MarkerPayloadString, out List<MRUKTrackable> matches))
                {
                    matches = new List<MRUKTrackable>();
                    byPayload.Add(trackable.MarkerPayloadString, matches);
                }
                matches.Add(trackable);
            }
        }

        private void UpdateStatusMessage()
        {
            if (subscribedMruk == null)
            {
                StatusMessage = "QR waiting";
                return;
            }

            if (!Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
            {
                StatusMessage = "Allow Scene Data";
                return;
            }

            if (!subscribedMruk.QRCodeTrackingSupported)
            {
                StatusMessage = "QR unsupported";
                return;
            }

            if (trackerRetryInProgress)
            {
                StatusMessage = "QR retrying";
                return;
            }

            bool trackerActive = subscribedMruk.TrackerConfiguration.QRCodeTrackingEnabled;
            if (trackerActive) trackerStartupFailed = false;
            if (trackerStartupFailed)
            {
                StatusMessage = "QR unavailable";
                return;
            }

            if (!trackerActive)
            {
                StatusMessage = "QR starting";
                return;
            }

            var action = runner.CurrentAction;
            StatusMessage = action == null || runner.IsReviewingCompletedAction ? "" :
                "Look toward the " + action.targetIds[0].Replace('_', ' ') + " tag.";
        }

        private IEnumerator MonitorQrTrackerStartup()
        {
            // Leave MRUK's first asynchronous request alone. If it completes
            // without activating QR tracking, reset MRUK's tracker state once.
            // MRUK caches a failed requested configuration, so toggling only the
            // requested QR flag does not guarantee another native request.
            yield return new WaitForSecondsRealtime(30f);
            if (subscribedMruk == null || subscribedMruk.TrackerConfiguration.QRCodeTrackingEnabled)
                yield break;

            if (!trackerRetryAttempted && subscribedMruk.QRCodeTrackingSupported &&
                Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
            {
                trackerRetryAttempted = true;
                trackerRetryInProgress = true;
                MRUK trackerToRestart = subscribedMruk;
                Debug.LogWarning("[Scooter QR] Initial tracker request did not activate. Performing one controlled MRUK tracker restart.", this);

                // MRUK's OnDisable resets both its actual tracker state and its
                // last-request cache. Re-enabling then reapplies SceneSettings.
                trackerToRestart.enabled = false;
                yield return null;
                if (trackerToRestart == null) yield break;
                trackerToRestart.enabled = true;
                yield return new WaitForSecondsRealtime(30f);
                trackerRetryInProgress = false;
                if (subscribedMruk != null && subscribedMruk.TrackerConfiguration.QRCodeTrackingEnabled)
                {
                    trackerStartupFailed = false;
                    Debug.Log("[Scooter QR] QR tracker activated after the controlled retry.", this);
                    yield break;
                }
            }

            trackerRetryInProgress = false;
            trackerStartupFailed = true;
            Debug.LogError($"[Scooter QR] MRUK did not activate QR tracking after one retry. Supported={subscribedMruk != null && subscribedMruk.QRCodeTrackingSupported}; ScenePermission={Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission)}; Requested={subscribedMruk != null && subscribedMruk.SceneSettings.TrackerConfiguration.QRCodeTrackingEnabled}; Active={subscribedMruk != null && subscribedMruk.TrackerConfiguration.QRCodeTrackingEnabled}.", this);
        }

        private void OnRunnerStateChanged()
        {
            TaskAction action = runner == null ? null : runner.CurrentAction;
            string nextActionId = action == null ? null : action.actionId;
            if (nextActionId == activeActionId) return;
            activeActionId = nextActionId;
            pinDecodedDuringStep = false;
            conditionSince = -1f;
        }
    }
}
