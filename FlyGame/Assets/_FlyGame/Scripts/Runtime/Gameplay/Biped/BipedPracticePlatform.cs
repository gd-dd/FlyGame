using UnityEngine;

namespace FlyGame.Characters
{
    [AddComponentMenu("FlyGame/角色/试玩运动平台")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class BipedPracticePlatform : MonoBehaviour
    {
        [SerializeField, InspectorName("平移方向")]
        [Tooltip("平台沿此世界坐标方向往返。只使用方向，零向量关闭平移。")]
        private Vector3 translationAxis = Vector3.forward;

        [SerializeField, InspectorName("平移振幅（米）")]
        [Tooltip("单侧端点距初始位置的最大距离。两端间距为此值的两倍。")]
        private float translationAmplitude = 2f;

        [SerializeField, InspectorName("平移速度（米/秒）")]
        [Tooltip("平台在两端往返时的线速度。填 0 可停用平移。")]
        private float translationSpeed = 0.7f;

        [SerializeField, InspectorName("旋转轴")]
        [Tooltip("平台绕此世界坐标轴旋转。只使用轴向，零向量关闭旋转。")]
        private Vector3 rotationAxis = Vector3.up;

        [SerializeField, InspectorName("旋转速度（度/秒）")]
        [Tooltip("平台绕旋转轴每秒转过的角度。负值反转方向，0 停止旋转。")]
        private float rotationSpeed;

        private Rigidbody body;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private float translationPhase;
        private float rotationAngle;

        public void Configure(Vector3 moveAxis, float amplitude, float moveSpeed, Vector3 turnAxis, float turnSpeed)
        {
            translationAxis = moveAxis;
            translationAmplitude = Mathf.Max(0f, amplitude);
            translationSpeed = Mathf.Max(0f, moveSpeed);
            rotationAxis = turnAxis;
            rotationSpeed = turnSpeed;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            initialPosition = body.position;
            initialRotation = body.rotation;
        }

        private void FixedUpdate()
        {
            float step = Time.fixedDeltaTime;
            if (translationAmplitude > 0f && translationSpeed > 0f && translationAxis.sqrMagnitude > 0f)
            {
                translationPhase = Mathf.Repeat(translationPhase + translationSpeed * step, 4f * translationAmplitude);
                float offset = Mathf.PingPong(translationPhase + translationAmplitude, 2f * translationAmplitude)
                    - translationAmplitude;
                body.MovePosition(initialPosition + translationAxis.normalized * offset);
            }

            if (rotationSpeed != 0f && rotationAxis.sqrMagnitude > 0f)
            {
                rotationAngle = Mathf.Repeat(rotationAngle + rotationSpeed * step, 360f);
                body.MoveRotation(Quaternion.AngleAxis(rotationAngle, rotationAxis.normalized) * initialRotation);
            }
        }
    }
}
