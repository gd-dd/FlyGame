using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(-10)]
    [AddComponentMenu("FlyGame/角色/第三人称相机")]
    public sealed class PlayerThirdPersonCamera : MonoBehaviour
    {
        [SerializeField, InspectorName("跟随玩家")]
        [Tooltip("镜头环绕的角色。使用盆骨作为注视基准，角色暂无盆骨时使用角色根节点。")]
        private Player target;

        [Header("跟随与环绕")]
        [SerializeField, InspectorName("注视高度偏移（米）")]
        [Tooltip("相对角色注视基准的竖直偏移。正值抬高画面中心，负值降低。")]
        private float focusHeight = 0.45f;

        [SerializeField, InspectorName("跟随距离（米）")]
        [Tooltip("无遮挡时相机与注视点的距离。0 表示将相机放在注视点。")]
        private float followDistance = 4.2f;

        [SerializeField, InspectorName("注视平滑时间（秒）")]
        [Tooltip("角色移动后注视点追上目标的平滑时间。越大跟随越缓，0 表示立即跟随。")]
        private float focusSmoothTime = 0.09f;

        [SerializeField, InspectorName("鼠标灵敏度（度/输入单位）")]
        [Tooltip("鼠标轴每单位输入带来的转角。越大转镜越快，负值反转两个轴的方向。")]
        private float lookSensitivity = 4f;

        [SerializeField, InspectorName("初始俯角（度）")]
        [Tooltip("开始跟随角色时的俯角。0 水平注视，正值从上方俯视。")]
        private float initialPitch = 16f;

        [SerializeField, InspectorName("最小俯角（度）")]
        [Tooltip("环绕时允许的俯角下限。负值允许从下方仰视角色。")]
        private float minPitch = -90f;

        [SerializeField, InspectorName("最大俯角（度）")]
        [Tooltip("环绕时允许的俯角上限。值越大，镜头越能从高处俯视。")]
        private float maxPitch = 90f;

        [Header("快速转镜侧倾")]
        [SerializeField, InspectorName("最大侧倾角（度）")]
        [Tooltip("快速左右转镜时画面达到的最大侧倾角。填 0 关闭侧倾。")]
        private float maxRoll = 2.5f;

        [SerializeField, InspectorName("开始侧倾转速（度/秒）")]
        [Tooltip("左右转镜超过这个转速时开始侧倾。低于最大侧倾转速时，侧倾随转速逐步增大。")]
        private float rollStartSpeed = 96f;

        [SerializeField, InspectorName("最大侧倾转速（度/秒）")]
        [Tooltip("左右转镜达到这个转速时，侧倾达到最大角度。")]
        private float fullRollSpeed = 480f;

        [SerializeField, InspectorName("侧倾平滑时间（秒）")]
        [Tooltip("侧倾追上目标角度和回正的平滑时间。越大变化越缓，0 表示立即到位。")]
        private float rollSmoothTime = 0.12f;

        [Header("遮挡")]
        [SerializeField, InspectorName("遮挡层")]
        [Tooltip("相机遮挡探测会检测这些物理层。所跟随角色自身的碰撞体会被忽略。")]
        private LayerMask obstacleLayers = Physics.DefaultRaycastLayers;

        [SerializeField, InspectorName("遮挡探测半径（米）")]
        [Tooltip("从注视点朝镜头方向扫掠的球体半径。填 0 关闭遮挡探测。")]
        private float obstacleRadius = 0.25f;

        [SerializeField, InspectorName("遮挡退让间距（米）")]
        [Tooltip("扫掠探到遮挡时，相机在命中距离的基础上再向注视点靠近的距离。")]
        private float obstaclePadding = 0.04f;

        [SerializeField, InspectorName("遮挡恢复速度（米/秒）")]
        [Tooltip("遮挡消失后，相机向外回到跟随距离的速度。设为 0 时立即恢复。")]
        private float distanceRecoverySpeed = 12f;

        [SerializeField, InspectorName("显示镜头遮挡探测")]
        [Tooltip("运行时选中镜头，在场景视图显示球形扫掠、最近遮挡和忽略的自身命中。")]
        private bool showObstacleProbe;

        private readonly RaycastHit[] obstacleHits = new RaycastHit[16];
        private PlayerBipedController controller;
        private Vector3 focus;
        private float distance;
        private Vector3 orbitUp = Vector3.up;
        private Vector3 orbitForward = Vector3.forward;
        private float pitch;
        private float roll;
        private bool ownsCursor;

#if UNITY_EDITOR
        private Vector3 obstacleProbeOrigin;
        private Vector3 obstacleProbeEnd;
        private float obstacleProbeRadius;
        private RaycastHit obstacleProbeBlocker;
        private RaycastHit obstacleProbeSelfHit;
#endif

        public Vector3 PlanarForward => orbitForward;
        public Vector3 PlanarRight => Vector3.Cross(orbitUp, orbitForward);
        public Vector3 ViewForward => OrbitRotation * Vector3.forward;
        public bool ConsumedCaptureClick { get; private set; }

        private Quaternion OrbitRotation => Quaternion.LookRotation(orbitForward, orbitUp)
            * Quaternion.AngleAxis(pitch, Vector3.right);

        public void Follow(Player player)
        {
            target = player;
            controller = target != null ? target.GetComponent<PlayerBipedController>() : null;
            if (target == null)
            {
                SetCursorCaptured(false);
                return;
            }

            orbitUp = ReadUp();
            orbitForward = PlanarHeading(target.transform.forward, orbitUp);
            focus = GetFocus();
            distance = Mathf.Max(0f, followDistance);
            pitch = ClampPitch(initialPitch);
            roll = 0f;
            UpdatePose(0f);

            if (Application.isPlaying && isActiveAndEnabled && Application.isFocused)
                SetCursorCaptured(true);
        }

        private void OnEnable()
        {
            if (target != null)
                Follow(target);
        }

        private void OnDisable() => SetCursorCaptured(false);

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
                SetCursorCaptured(false);
        }

        private void Update()
        {
            ConsumedCaptureClick = false;
            if (target == null)
            {
                SetCursorCaptured(false);
                return;
            }

            UpdateOrbitFrame();

            if (Input.GetKeyDown(KeyCode.Escape))
                SetCursorCaptured(false);
            else if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0) && Application.isFocused)
            {
                SetCursorCaptured(true);
                ConsumedCaptureClick = true;
            }

            float deltaTime = Time.unscaledDeltaTime;
            float yawDelta = 0f;
            if (ownsCursor && Cursor.lockState == CursorLockMode.Locked)
            {
                yawDelta = Input.GetAxisRaw("Mouse X") * lookSensitivity;
                ApplyOrbitInput(yawDelta, -Input.GetAxisRaw("Mouse Y") * lookSensitivity);
            }

            float yawSpeed = yawDelta / Mathf.Max(0.0001f, deltaTime);
            float rollAmount = Mathf.InverseLerp(rollStartSpeed, fullRollSpeed, Mathf.Abs(yawSpeed));
            float targetRoll = -Mathf.Sign(yawSpeed) * maxRoll * rollAmount;
            roll = Mathf.Lerp(roll, targetRoll, BlendFactor(rollSmoothTime, deltaTime));
        }

        private void ApplyOrbitInput(float yawDelta, float pitchDelta)
        {
            if (yawDelta != 0f)
                orbitForward = PlanarHeading(Quaternion.AngleAxis(yawDelta, orbitUp) * orbitForward, orbitUp);
            pitch = ClampPitch(pitch + pitchDelta);
        }

        private void LateUpdate()
        {
            if (target == null)
                return;

            float deltaTime = Time.unscaledDeltaTime;
            focus = Vector3.Lerp(focus, GetFocus(), BlendFactor(focusSmoothTime, deltaTime));
            UpdatePose(deltaTime);
        }

        private Vector3 GetFocus()
        {
            Transform focusTransform = target.Body != null ? target.Body.transform : target.transform;
            return focusTransform.position + orbitUp * focusHeight;
        }

        private Vector3 ReadUp() => controller != null ? controller.Up : Vector3.up;

        private void UpdateOrbitFrame()
        {
            Vector3 up = ReadUp();
            if (up == orbitUp)
                return;

            // Preserve the orbit's azimuth as the stand plane rotates. A full flip keeps the old heading tangent.
            Vector3 heading = Vector3.Dot(orbitUp, up) > -0.999f
                ? Quaternion.FromToRotation(orbitUp, up) * orbitForward : orbitForward;
            orbitForward = PlanarHeading(heading, up);
            orbitUp = up;
        }

        private static Vector3 PlanarHeading(Vector3 heading, Vector3 up)
        {
            Vector3 planar = Vector3.ProjectOnPlane(heading, up).normalized;
            if (planar != Vector3.zero)
                return planar;

            Vector3 fallback = Mathf.Abs(Vector3.Dot(up, Vector3.forward)) < 0.9f ? Vector3.forward : Vector3.right;
            return Vector3.ProjectOnPlane(fallback, up).normalized;
        }

        private void UpdatePose(float deltaTime)
        {
            Quaternion orbit = OrbitRotation;
            Vector3 direction = orbit * Vector3.back;
            float availableDistance = GetAvailableDistance(direction);
            distance = distanceRecoverySpeed > 0f
                ? Mathf.Min(availableDistance, distance + distanceRecoverySpeed * deltaTime)
                : availableDistance;
            transform.SetPositionAndRotation(focus + direction * distance,
                orbit * Quaternion.AngleAxis(roll, Vector3.forward));
        }

        private float GetAvailableDistance(Vector3 direction)
        {
            float requestedDistance = Mathf.Max(0f, followDistance);
            if (obstacleRadius <= 0f || obstacleLayers.value == 0)
            {
#if UNITY_EDITOR
                obstacleProbeRadius = 0f;
#endif
                return requestedDistance;
            }

            RaycastHit[] hits = obstacleHits;
            int count = Physics.SphereCastNonAlloc(focus, obstacleRadius, direction, hits, requestedDistance,
                obstacleLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(focus, obstacleRadius, direction, requestedDistance, obstacleLayers,
                    QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            float availableDistance = requestedDistance;
#if UNITY_EDITOR
            if (showObstacleProbe)
            {
                obstacleProbeOrigin = focus;
                obstacleProbeEnd = focus + direction * requestedDistance;
                obstacleProbeRadius = obstacleRadius;
                obstacleProbeBlocker = default;
                obstacleProbeSelfHit = default;
            }
#endif
            for (int i = 0; i < count; ++i)
            {
                RaycastHit hit = hits[i];
                if (hit.collider != null && !hit.collider.transform.IsChildOf(target.transform))
                {
                    availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, hit.distance - obstaclePadding));
#if UNITY_EDITOR
                    if (showObstacleProbe && (obstacleProbeBlocker.collider == null || hit.distance < obstacleProbeBlocker.distance))
                        obstacleProbeBlocker = hit;
#endif
                }
#if UNITY_EDITOR
                else if (showObstacleProbe && hit.collider != null
                    && (obstacleProbeSelfHit.collider == null || hit.distance < obstacleProbeSelfHit.distance))
                {
                    obstacleProbeSelfHit = hit;
                }
#endif
            }

            return availableDistance;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || target == null || !showObstacleProbe
                || obstacleProbeRadius <= 0f)
                return;

            Vector3 axis = (obstacleProbeEnd - obstacleProbeOrigin).normalized;
            Vector3 side = PlanarRight * obstacleProbeRadius;
            Vector3 top = Vector3.Cross(side, axis);
            Color previousColor = Gizmos.color;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(obstacleProbeOrigin, obstacleProbeEnd);
            Gizmos.DrawWireSphere(obstacleProbeOrigin, obstacleProbeRadius);
            Gizmos.DrawWireSphere(obstacleProbeEnd, obstacleProbeRadius);
            Gizmos.DrawLine(obstacleProbeOrigin + side, obstacleProbeEnd + side);
            Gizmos.DrawLine(obstacleProbeOrigin - side, obstacleProbeEnd - side);
            Gizmos.DrawLine(obstacleProbeOrigin + top, obstacleProbeEnd + top);
            Gizmos.DrawLine(obstacleProbeOrigin - top, obstacleProbeEnd - top);

            if (obstacleProbeBlocker.collider != null)
            {
                Gizmos.color = new Color(1f, 0.45f, 0.1f);
                Gizmos.DrawWireSphere(obstacleProbeOrigin + axis * obstacleProbeBlocker.distance, obstacleProbeRadius);
                DrawObstacleProbeContact(obstacleProbeBlocker);
            }

            if (obstacleProbeSelfHit.collider != null)
            {
                Gizmos.color = Color.gray;
                DrawObstacleProbeContact(obstacleProbeSelfHit);
            }

            Gizmos.color = previousColor;
        }

        private void DrawObstacleProbeContact(RaycastHit hit)
        {
            // SphereCastAll can report an initial overlap without a contact point.
            Vector3 point = hit.distance > 0f ? hit.point : obstacleProbeOrigin;
            Gizmos.DrawSphere(point, obstacleProbeRadius * 0.12f);
            Gizmos.DrawLine(point, point + hit.normal * obstacleProbeRadius);
        }
#endif

        private void SetCursorCaptured(bool capture)
        {
            if (!capture && !ownsCursor)
                return;

            ownsCursor = capture;
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        private float ClampPitch(float value) => Mathf.Clamp(value, Mathf.Min(minPitch, maxPitch),
            Mathf.Max(minPitch, maxPitch));

        private static float BlendFactor(float smoothTime, float deltaTime) =>
            smoothTime > 0f ? 1f - Mathf.Exp(-deltaTime / smoothTime) : 1f;
    }
}
