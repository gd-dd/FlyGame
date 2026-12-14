// 主动支撑与转向。读取支点法线、平台点速度和角速度，先承重，再让平移和转身共用抓地力。
// 返回：更新本步各力和转向力矩，AlignToGravity 返回扶正力矩。实际施力由主控制器统一完成。
// 位置导读：第 19 行 SolveContact，第 41 行 SupportDemand，第 60 行 DriveAcceleration，第 82 行 ShareTraction，第 98 行 TurnDemand，第 121 行 PlatformInverseInertia，第 136 行 AlignToGravity。
using UnityEngine;

namespace FlyGame.Characters
{
    public sealed partial class PlayerController
    {
        public Vector3 TargetVelocity { get; private set; }
        public Vector3 TargetAcceleration { get; private set; }
        public Vector3 NormalForce { get; private set; }
        public Vector3 TangentForce { get; private set; }
        public float TargetHeight { get; private set; }
        public float NormalDemand { get; private set; }
        public float TractionLimit { get; private set; }
        public float TurnTorque { get; private set; }

        private void SolveContact()
        {
            NormalForce = TangentForce = TargetAcceleration = Vector3.zero;
            NormalDemand = TractionLimit = TurnTorque = 0f;
            TargetVelocity = State == MotionState.Unbalanced ? Vector3.zero : movement * DesiredSpeed;
            if (SelectedIndex < 0)
                return;

            GroundProbe point = ground.Contact;
            Vector3 normal = point.Normal;
            Vector3 relative = Velocity - GroundVelocity;
            NormalDemand = SupportDemand(point, relative, ground.Acceleration);
            float load = Mathf.Clamp(NormalDemand, 0f, ForceLimit);
            NormalForce = load * normal;

            float spare = Mathf.Sqrt(Mathf.Max(0f, ForceLimit * ForceLimit - load * load));
            TractionLimit = Mathf.Min(friction * load, spare);
            TargetAcceleration = DriveAcceleration(normal, relative) + ground.Acceleration;
            Vector3 traction = Mass * Vector3.ProjectOnPlane(TargetAcceleration - Gravity, normal);
            ShareTraction(traction, ground.Platform);
        }

        private float SupportDemand(GroundProbe point, Vector3 relative, Vector3 surfaceAcceleration)
        {
            if (jump == JumpPhase.Crouching)
                return 0f;
            if (jump == JumpPhase.Pushing)
                return ForceLimit;

            Vector3 normal = point.Normal;
            float height = Vector3.Dot(Origin - point.End, normal);
            float slope = Vector3.Dot(Up, normal);
            // 把同一根射线伸到腿长极限，得到法线方向的可达高度，斜支撑不向上追逐越界目标。
            float attainable = legLength * height / Mathf.Max(point.Distance, Mathf.Epsilon);
            TargetHeight = Mathf.Min(TargetHeight, attainable / slope);
            float weight = Mass * Vector3.Dot(surfaceAcceleration - Gravity, normal);
            float correction = Stiffness * (TargetHeight * slope - height);
            float damper = -Damping * Vector3.Dot(relative, normal);
            return weight + correction + damper;
        }

        private Vector3 DriveAcceleration(Vector3 normal, Vector3 relative)
        {
            Vector3 alongSurface = Vector3.ProjectOnPlane(relative, normal);
            if (Centering)
            {
                // 水平误差沿重力投到坡面。在原支点上方时为零，随触点一起移动。
                Vector3 offset = CenterTarget - Origin;
                Vector3 error = offset - Up * (Vector3.Dot(offset, normal) / Vector3.Dot(Up, normal));
                TargetVelocity = error / speedTime;
                return (TargetVelocity - 2f * alongSurface) / speedTime;
            }

            TargetVelocity = Vector3.ProjectOnPlane(TargetVelocity, normal).normalized * TargetVelocity.magnitude;
            // 沿目标方向调速，横向按转向响应消除侧滑。松开输入时侧向轴自然为零。
            Vector3 lateral = Vector3.Project(alongSurface, Vector3.Cross(normal, TargetVelocity));
            Vector3 forward = alongSurface - lateral;
            return (TargetVelocity - forward) / Mathf.Max(speedTime, Time.fixedDeltaTime) - lateral / TurnStep;
        }

        // 匀减速到零时平均速度为初速的一半。一次物理步最多消除当前的误差。
        private float TurnStep => Mathf.Max(turnTime * 0.5f, Time.fixedDeltaTime);

        private void ShareTraction(Vector3 traction, Rigidbody platform)
        {
            TangentForce = Vector3.ClampMagnitude(traction, TractionLimit);
            if (TractionLimit <= 0f || footRadius <= 0f)
                return;

            // 用脚底半径把转矩折算成抓地力。两项都满载时等分平方预算，单项可用满额度。
            float moveRatio = TangentForce.magnitude / TractionLimit;
            float turnLimit = TractionLimit * footRadius / Mathf.Sqrt(1f + moveRatio * moveRatio);
            TurnTorque = Mathf.Clamp(TurnDemand(platform, turnLimit), -turnLimit, turnLimit);

            float turnForce = TurnTorque / footRadius;
            float remaining = Mathf.Sqrt(Mathf.Max(0f, TractionLimit * TractionLimit - turnForce * turnForce));
            TangentForce = Vector3.ClampMagnitude(TangentForce, remaining);
        }

        private float TurnDemand(Rigidbody platform, float turnLimit)
        {
            float inertia = body.inertiaTensor.x;
            float spin = Vector3.Dot(AngularVelocity, Up);
            // 松开方向键或锁向横移时随地面转。即使站在转盘中心，点速度为零，角速度仍然存在。
            if (State != MotionState.Ground || Strafing || movement == Vector3.zero)
            {
                float groundSpin = platform == null ? 0f : Vector3.Dot(platform.angularVelocity, Up);
                float inverseInertia = 1f / inertia + PlatformInverseInertia(platform);
                return (groundSpin - spin) / (inverseInertia * Time.fixedDeltaTime);
            }

            Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Up);
            float angle = Vector3.SignedAngle(forward, movement, Up) * Mathf.Deg2Rad;
            // 按剩余角度和可用角减速度反推刹车速度，计入当前物理步的转角。
            float maxAcceleration = turnLimit / inertia;
            float halfStep = 0.5f * maxAcceleration * Time.fixedDeltaTime;
            float brakingSpeed = Mathf.Sqrt(halfStep * halfStep + 2f * maxAcceleration * Mathf.Abs(angle)) - halfStep;
            float speed = Mathf.Min(brakingSpeed, body.maxAngularVelocity);
            float target = Mathf.Clamp(angle / TurnStep, -speed, speed);
            return inertia * (target - spin) / Time.fixedDeltaTime;
        }

        private float PlatformInverseInertia(Rigidbody platform)
        {
            if (platform == null || platform.isKinematic)
                return 0f;

            // 自由转盘会受到反向力矩。把上轴投到它的惯性主轴，算出单位力矩带来的角加速度。
            Vector3 axis = Quaternion.Inverse(platform.rotation * platform.inertiaTensorRotation) * Up;
            Vector3 inertia = platform.inertiaTensor;
            float inverse = 0f;
            for (int i = 0; i < 3; i++)
                if (inertia[i] > 0f)
                    inverse += axis[i] * axis[i] / inertia[i];
            return inverse;
        }

        private Vector3 AlignToGravity()
        {
            Vector3 axis = body.rotation * Vector3.up;
            Vector3 tiltAxis = Vector3.Cross(axis, Up).normalized;
            if (tiltAxis == Vector3.zero)
                tiltAxis = body.rotation * Vector3.forward;

            float tilt = Vector3.Angle(axis, Up) * Mathf.Deg2Rad;
            Vector3 leanSpin = Vector3.ProjectOnPlane(AngularVelocity, Up);
            float inertia = body.inertiaTensor.x; // 球体绕球心各轴的转动惯量相同。
            Vector3 align = inertia * (tiltAxis * (tilt / turnTime) - 2f * leanSpin) / turnTime;
            float limit = HasSupport ? NormalForce.magnitude * footRadius : airTorque * Balance;
            return Vector3.ClampMagnitude(align, limit);
        }
    }
}
