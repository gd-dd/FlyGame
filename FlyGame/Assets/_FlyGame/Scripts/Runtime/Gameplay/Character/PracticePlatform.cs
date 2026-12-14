// 测试角色随地面平移、旋转与滑动的运动平台。
// 输入：初始位姿、世界平移及旋转轴、振幅、速度和物理步长。计算：推进往返相位和旋转角度。
// 返回：Configure 与移动入口均无返回值，把当前步的平台位置和转角交给刚体。
// 副作用：配置运动学刚体、重力与插值；每个物理步调用 MovePosition 和 MoveRotation。
// 位置导读：第 41 行 Configure，第 50 行 Awake，第 60 行 FixedUpdate，第 67 行 MoveAlongPath，第 78 行 TurnAroundAxis。
using UnityEngine;

namespace FlyGame.Characters
{
    [AddComponentMenu("FlyGame/角色/试玩运动平台")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PracticePlatform : MonoBehaviour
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
            MoveAlongPath(step);
            TurnAroundAxis(step);
        }

        private void MoveAlongPath(float step)
        {
            if (!(translationAmplitude > 0f && translationSpeed > 0f && translationAxis.sqrMagnitude > 0f))
                return;

            translationPhase = Mathf.Repeat(translationPhase + translationSpeed * step, 4f * translationAmplitude);
            float offset = Mathf.PingPong(translationPhase + translationAmplitude, 2f * translationAmplitude)
                - translationAmplitude;
            body.MovePosition(initialPosition + translationAxis.normalized * offset);
        }

        private void TurnAroundAxis(float step)
        {
            if (!(rotationSpeed != 0f && rotationAxis.sqrMagnitude > 0f))
                return;

            rotationAngle = Mathf.Repeat(rotationAngle + rotationSpeed * step, 360f);
            body.MoveRotation(Quaternion.AngleAxis(rotationAngle, rotationAxis.normalized) * initialRotation);
        }
    }
}
