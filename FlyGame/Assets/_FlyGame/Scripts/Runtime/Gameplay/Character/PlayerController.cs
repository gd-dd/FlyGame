// 球形核心总控制器。读取输入、场景重力、碰撞和刚体数据，每个固定步只结算一次运动。
// 计算顺序为读取物理量、更新控制度、选择支点、求解受力、施力和发布状态。
// 返回：属性提供同一物理步的采样与受力结果。副作用：关闭内置重力，向核心及动态地面施力。
// 位置导读：第 104 行 OnEnable，第 122 行 FixedUpdate，第 131 行 ReadMotion，第 155 行 ApplyForces。
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    [AddComponentMenu("FlyGame/角色/球形核心控制器")]
    public sealed partial class PlayerController : MonoBehaviour
    {
        [Header("身体与支撑")]
        [SerializeField, InspectorName("设计质量（千克）"), Min(0.01f)]
        [Tooltip("决定空载质量与支撑刚度。负重单独计入刚体质量。")]
        private float designMass = 70f;

        [SerializeField, InspectorName("额外负重（千克）"), Min(0)]
        [Tooltip("只增加实际质量，腿部力量和刚度保持原值。")]
        private float payload;

        [SerializeField, InspectorName("最大腿长（米）"), Min(0.01f)]
        [Tooltip("从球心量到实际触点的最大直线距离，所有斜射线也使用这个长度。")]
        private float legLength = 1f;

        [SerializeField, InspectorName("静止核心高度（米）"), Min(0)]
        [Tooltip("沿重力方向量到脚下的站高，应大于球半径，可等于最大腿长。")]
        private float standingHeight = 1f;

        [SerializeField, InspectorName("最大支撑合力（牛顿）"), Min(0)]
        [Tooltip("所有主动支撑共享的力量上限。优先抵消下落，再分配剩余牵引力。")]
        private float strength = 2100f;

        [SerializeField, InspectorName("脚底摩擦系数"), Min(0)]
        [Tooltip("可用牵引力与实际压力的最大比值。零表示完全打滑。")]
        private float friction = 1f;

        [SerializeField, InspectorName("有效脚底半径（米）"), Min(0)]
        [Tooltip("转向力矩等于用于转身的抓地力乘以此半径。平移和转身共享抓地力，设为零会失去转向和随平台旋转的能力。")]
        private float footRadius = 0.2f;

        [Header("响应与转向")]
        [SerializeField, InspectorName("高度响应时间（秒）"), Min(0.001f)]
        [Tooltip("越小越硬。刚度由设计质量除以时间的平方求得，阻尼按临界阻尼计算。")]
        private float heightTime = 0.1f;

        [SerializeField, InspectorName("速度响应时间（秒）"), Min(0.001f)]
        [Tooltip("控制沿目标方向加减速、松开方向键后制动，以及向斜支点回正的速度。")]
        private float speedTime = 0.1f;

        [SerializeField, InspectorName("转向响应时间（秒）"), Min(0.001f)]
        [Tooltip("控制转身收尾、消除侧滑和重力扶正。越小越跟手，大角度转身还受抓地力、脚底半径和转动惯量限制。")]
        private float turnTime = 0.08f;

        [SerializeField, InspectorName("空中回正力矩（牛·米）"), Min(0)]
        [Tooltip("腾空时主动对齐重力反方向。设为零保留空中的旋转惯性。")]
        private float airTorque = 45f;

        [Header("地面采样")]
        [SerializeField, InspectorName("可支撑的物理层")]
        [Tooltip("只查询这些层中的实体表面。忽略触发器和自身。")]
        private LayerMask groundLayers = Physics.DefaultRaycastLayers;

        [SerializeField, InspectorName("每圈射线数量"), Min(1)]
        [Tooltip("默认两圈各八根，另有一根沿重力方向的中心射线。")]
        private int raysPerRing = 8;

        [SerializeField, InspectorName("内圈夹角（度）"), Range(0, 90)]
        [Tooltip("内圈射线与重力方向的夹角。小角度适合窄缝。")]
        private float innerAngle = 10f;

        [SerializeField, InspectorName("外圈夹角（度）"), Range(0, 90)]
        [Tooltip("外圈射线与重力方向的夹角。大角度能探得更远，垂直可达高度更低。")]
        private float outerAngle = 30f;

        private Rigidbody body;
        private SphereCollider core;
        private readonly GroundSampler ground = new GroundSampler();
        private Vector3 previousVelocity;
        private Vector3 previousSpin;

        public Vector3 Up { get; private set; } = Vector3.up;
        public Vector3 Gravity { get; private set; }
        public Vector3 Origin { get; private set; }
        public Vector3 Velocity { get; private set; }
        public Vector3 Acceleration { get; private set; }
        public Vector3 AngularVelocity { get; private set; }
        public Vector3 AngularAcceleration { get; private set; }
        public Vector3 GroundVelocity => ground.Velocity;
        public GroundProbe[] Probes => ground.Probes;
        public int ProbeCount => Probes.Length;
        public int SelectedIndex => ground.Selected;
        public bool Centering => ground.Centering;
        public Vector3 CenterTarget => ground.Target;
        public float Mass => body.mass;
        public float ForceLimit => strength * Balance;
        public float Stiffness => designMass / (heightTime * heightTime);
        public float Damping => 2f * designMass / heightTime;
        public bool HasSupport => NormalForce.sqrMagnitude > 0f;
        private float Radius => core.radius * Mathf.Abs(transform.lossyScale.x);
        private float RestHeight => Mathf.Clamp(standingHeight, Radius, legLength);

        private void OnEnable()
        {
            body = GetComponent<Rigidbody>();
            core = GetComponent<SphereCollider>();
            body.useGravity = false;
            body.mass = designMass + payload;
            previousVelocity = body.velocity;
            previousSpin = body.angularVelocity;
            ground.Clear();
            ReadMotion();
        }

        private void OnDisable()
        {
            ClearInput();
            ground.Clear();
        }

        private void FixedUpdate()
        {
            ReadMotion();
            UpdateBalance();
            SampleGround();
            StepState();
            ApplyForces();
        }

        private void ReadMotion()
        {
            if (body.mass != designMass + payload)
                body.mass = designMass + payload;

            Origin = body.worldCenterOfMass;
            Gravity = GravityField.AccelerationAt(Origin, gameObject.scene);
            if (Gravity.sqrMagnitude > 0f)
                Up = Gravity.normalized * -1f;

            Velocity = body.velocity;
            AngularVelocity = body.angularVelocity;
            Acceleration = (Velocity - previousVelocity) / Time.fixedDeltaTime;
            AngularAcceleration = (AngularVelocity - previousSpin) / Time.fixedDeltaTime;
            previousVelocity = Velocity;
            previousSpin = AngularVelocity;
        }

        private void SampleGround()
        {
            bool canCenter = movement == Vector3.zero && !jumpHeld && jump == JumpPhase.None && !needsRecovery && Balance > 0f;
            ground.Sample(body, Up, legLength, groundLayers, raysPerRing, innerAngle, outerAngle, canCenter);
        }

        private void ApplyForces()
        {
            Vector3 support = NormalForce + TangentForce;
            body.AddForce(Mass * Gravity + support);
            Vector3 turn = Up * TurnTorque;
            body.AddTorque(AlignToGravity() + turn);
            if (!HasSupport)
                return;

            Rigidbody platform = ground.Platform;
            if (platform != null && !platform.isKinematic)
            {
                platform.AddForceAtPosition(-support, ground.Contact.End);
                platform.AddTorque(-turn);
            }
        }
    }
}
