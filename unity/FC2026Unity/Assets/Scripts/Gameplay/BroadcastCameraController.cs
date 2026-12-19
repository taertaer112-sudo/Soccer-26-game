using FC2026.Core;
using UnityEngine;

namespace FC2026.Gameplay
{
    public enum MatchCameraMode
    {
        Broadcast = 0,
        Tactical = 1,
        Touchline = 2
    }

    /// <summary>
    /// Multi-mode match camera (Broadcast / Tactical / Touchline) with smooth transitions,
    /// predictive ball/player framing, and goal celebration focus.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BroadcastCameraController : MonoBehaviour
    {
        private const string CameraModePrefKey = "fml.camera.mode";

        [SerializeField] private Vector3 broadcastOffset = new Vector3(0f, 22.5f, -30f);
        [SerializeField] private float positionSmooth = 4.5f;
        [SerializeField] private float rotationSmooth = 7f;
        [SerializeField] private float minFieldOfView = 40f;
        [SerializeField] private float maxFieldOfView = 54f;
        [SerializeField] private float ballLeadTime = 0.32f;
        [SerializeField] private float maximumLeadDistance = 7f;

        private Transform ball;
        private Transform controlledPlayer;
        private Transform cinematicTarget;
        private Camera broadcastCamera;
        private Vector3 previousBallPosition;
        private Vector3 smoothedBallVelocity;
        private float cinematicUntil;
        private MatchCameraMode currentMode = MatchCameraMode.Broadcast;

        public MatchCameraMode CurrentMode => currentMode;

        public string CurrentModeLabel => currentMode switch
        {
            MatchCameraMode.Tactical => "TACTICAL",
            MatchCameraMode.Touchline => "TOUCHLINE",
            _ => "BROADCAST"
        };

        public void Configure(Transform ballTarget, Transform playerTarget)
        {
            ball = ballTarget;
            controlledPlayer = playerTarget;
            previousBallPosition = ballTarget != null ? ballTarget.position : Vector3.zero;
            smoothedBallVelocity = Vector3.zero;
        }

        public void SetControlledPlayer(Transform playerTarget)
        {
            controlledPlayer = playerTarget;
        }

        public void SetCameraMode(MatchCameraMode mode, bool persist = true)
        {
            currentMode = mode;
            if (persist)
            {
                PlayerPrefs.SetInt(CameraModePrefKey, (int)mode);
                PlayerPrefs.Save();
            }
        }

        public MatchCameraMode CycleCameraMode()
        {
            var next = (MatchCameraMode)(((int)currentMode + 1) % 3);
            SetCameraMode(next, true);
            return next;
        }

        public void RefreshQualitySettings()
        {
            if (broadcastCamera != null)
                MatchGraphicsQuality.ConfigureMatchCamera(broadcastCamera);
        }

        public void FocusCelebration(Transform scorer, float seconds = 2.4f)
        {
            if (scorer == null)
                return;

            cinematicTarget = scorer;
            cinematicUntil = Time.time + Mathf.Max(1.2f, seconds);
        }

        private void Awake()
        {
            broadcastCamera = GetComponent<Camera>();
            broadcastCamera.fieldOfView = 49f;
            broadcastCamera.nearClipPlane = 0.15f;
            broadcastCamera.farClipPlane = 380f;
            currentMode = (MatchCameraMode)Mathf.Clamp(PlayerPrefs.GetInt(CameraModePrefKey, 0), 0, 2);
            MatchGraphicsQuality.ConfigureMatchCamera(broadcastCamera);
        }

        private void LateUpdate()
        {
            if (ball == null)
                return;

            var deltaTime = Time.deltaTime;
            if (deltaTime > 0f)
            {
                var measuredVelocity = (ball.position - previousBallPosition) / deltaTime;
                smoothedBallVelocity = Vector3.Lerp(
                    smoothedBallVelocity,
                    measuredVelocity,
                    1f - Mathf.Exp(-5f * deltaTime));
            }
            previousBallPosition = ball.position;

            if (cinematicTarget != null && Time.time < cinematicUntil)
            {
                UpdateCelebrationCamera();
                return;
            }

            if (Time.time >= cinematicUntil)
                cinematicTarget = null;

            var focus = ball.position;
            if (controlledPlayer != null)
                focus = Vector3.Lerp(ball.position, controlledPlayer.position, 0.24f);

            var lead = Vector3.ClampMagnitude(smoothedBallVelocity * ballLeadTime, maximumLeadDistance);
            lead.y = Mathf.Clamp(lead.y, -1.5f, 2.5f);
            focus += lead;

            var playerBallSeparation = controlledPlayer == null
                ? 0f
                : Vector3.Distance(ball.position, controlledPlayer.position);
            var ballSpeed = smoothedBallVelocity.magnitude;
            var dynamicHeight = Mathf.Clamp((playerBallSeparation - 12f) * 0.08f, 0f, 3f) +
                                Mathf.Clamp(ballSpeed * 0.08f, 0f, 2f);

            GetModeParameters(out var offset, out var xTrack, out var zTrack, out var minFov, out var maxFov, out var posLerp, out var rotLerp);

            var desired = new Vector3(
                Mathf.Clamp(focus.x * xTrack, -26f, 26f),
                offset.y + dynamicHeight,
                Mathf.Clamp(focus.z * zTrack + offset.z, -64f, 38f));

            transform.position = Vector3.Lerp(
                transform.position, desired, 1f - Mathf.Exp(-posLerp * deltaTime));

            var lookPoint = new Vector3(
                focus.x * 0.62f,
                currentMode == MatchCameraMode.Touchline ? 1.1f : 0.9f,
                focus.z * 0.92f + (currentMode == MatchCameraMode.Tactical ? 4f : 7f));
            var desiredRotation = Quaternion.LookRotation(lookPoint - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(
                transform.rotation, desiredRotation, 1f - Mathf.Exp(-rotLerp * deltaTime));

            var distanceZoom = Mathf.Lerp(minFov, maxFov,
                Mathf.InverseLerp(2f, 30f, playerBallSeparation));
            var paceZoom = Mathf.Clamp(ballSpeed * 0.12f, 0f, 3f);
            var targetFov = Mathf.Clamp(distanceZoom + paceZoom, minFov, maxFov);
            broadcastCamera.fieldOfView = Mathf.Lerp(
                broadcastCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-3.5f * deltaTime));
        }

        private void GetModeParameters(
            out Vector3 offset,
            out float xTrack,
            out float zTrack,
            out float minFov,
            out float maxFov,
            out float posSmooth,
            out float rotSmooth)
        {
            switch (currentMode)
            {
                case MatchCameraMode.Tactical:
                    offset = new Vector3(0f, 34f, -24f);
                    xTrack = 0.40f;
                    zTrack = 0.56f;
                    minFov = 46f;
                    maxFov = 58f;
                    posSmooth = positionSmooth * 0.9f;
                    rotSmooth = rotationSmooth * 0.95f;
                    break;
                case MatchCameraMode.Touchline:
                    offset = new Vector3(0f, 11.2f, -20.5f);
                    xTrack = 0.78f;
                    zTrack = 0.72f;
                    minFov = 36f;
                    maxFov = 47f;
                    posSmooth = positionSmooth * 1.15f;
                    rotSmooth = rotationSmooth * 1.1f;
                    break;
                default:
                    offset = broadcastOffset;
                    xTrack = 0.55f;
                    zTrack = 0.46f;
                    minFov = minFieldOfView;
                    maxFov = maxFieldOfView;
                    posSmooth = positionSmooth;
                    rotSmooth = rotationSmooth;
                    break;
            }
        }

        private void UpdateCelebrationCamera()
        {
            var deltaTime = Time.deltaTime;
            var forward = cinematicTarget.forward;
            var side = cinematicTarget.right;
            var desired = cinematicTarget.position - forward * 5.2f + side * 2.2f + Vector3.up * 2.3f;
            transform.position = Vector3.Lerp(
                transform.position, desired, 1f - Mathf.Exp(-7.5f * deltaTime));

            var lookPoint = cinematicTarget.position + Vector3.up * 1.35f;
            var desiredRotation = Quaternion.LookRotation(lookPoint - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(
                transform.rotation, desiredRotation, 1f - Mathf.Exp(-10f * deltaTime));
            broadcastCamera.fieldOfView = Mathf.Lerp(
                broadcastCamera.fieldOfView, 33f, 1f - Mathf.Exp(-7f * deltaTime));
        }
    }
}
