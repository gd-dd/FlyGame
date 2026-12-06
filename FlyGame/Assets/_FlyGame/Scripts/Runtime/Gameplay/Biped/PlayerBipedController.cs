using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    public enum BipedMotion
    {
        [InspectorName("站立")] Standing,
        [InspectorName("行走")] Walking,
        [InspectorName("奔跑")] Running,
        [InspectorName("维稳")] Stabilizing,
        [InspectorName("空中")] Airborne,
        [InspectorName("布娃娃")] Ragdoll
    }

    public enum BipedSupportLevel
    {
        Unloading,
        SingleFoot,
        Recovery
    }

    [AddComponentMenu("FlyGame/角色/双足控制")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Player), typeof(BipedPose))]
    [DefaultExecutionOrder(20)]
    public sealed partial class PlayerBipedController : MonoBehaviour
    {
        private sealed class Foot
        {
            internal BipedGround.Contact Ground;
            internal bool Available;
            internal bool Planted;
            internal bool Initialized;
            internal bool HasCandidate;
            internal Vector3 Hip;
            internal Vector3 HipDisplacement;
            internal Vector3 HipVelocity;
            internal Vector3 LocalHipDisplacement;
            internal Vector3 Sole;
            internal Vector3 SupportHeading;
            internal Vector3 PlantHeading;
            internal Quaternion RenderRotation = Quaternion.identity;
            internal float YawSpeed;
            internal Vector3 AngularVelocity;
            internal Vector3 RollOffset;
            internal Vector3 RollVelocity;
            internal Vector3 Normal = Vector3.up;
            internal Vector3 SwingVelocity;
            internal float LiftOffRetreatSpeed;
            internal Vector3 LiftOffOffset;
            internal Vector3 GroundVelocity;
            internal Vector3 Candidate;
            internal float Reach;
            internal float Mass;
            internal Vector3 SupportForce;
        }

        private struct GroundFrame
        {
            internal bool Valid;
            internal Vector3 Point;
            internal Vector3 Normal;
            internal Vector3 Velocity;
            internal Vector3 BalancePoint;
            internal float TargetClearance;
            internal float Error;
            internal float LandingReserve;
            internal float RecoveryDepth;
        }

        [SerializeField, InspectorName("双足参数"), Tooltip("按运动、落脚、支撑和跳跃等用途展开调节。修改预制体可保存玩家的默认值。")]
        private BipedSettings settings = new BipedSettings();

        private Foot[] feet = { new Foot(), new Foot() };
        private float[] supportCapacities = new float[2];
        private float[] supportShares = new float[2];
        private readonly BipedGround ground = new BipedGround();
        private readonly Dictionary<Rigidbody, bool> ragdollGravity = new Dictionary<Rigidbody, bool>();
        private readonly List<Rigidbody> departedGravityBodies = new List<Rigidbody>();
        private Player player;
        private BipedPose pose;
        private BodyLimb currentBody;
        private Rigidbody body;
        private RigidbodyConstraints originalConstraints;
        private CollisionDetectionMode originalCollisionMode;
        private RigidbodyInterpolation originalInterpolation;
        private float originalMass;
        private float originalAngularSpeed;
        private float originalLinearDrag;
        private bool originalUseGravity;
        private bool originalAutomaticCenterOfMass;
        private Vector3 originalCenterOfMass;
        private int topology;
        private Vector3 previousVelocity;
        private Vector3 fore = Vector3.forward;
        private Vector3 input;
        private bool walking;
        private bool sprint;
        private bool jumpHeld;
        private Vector3 impactImpulse;
        private float jumpPressedAt;
        private float jumpQueuedUntil = -1f;
        private float jumpPower;
        private float lastSupport = -100f;
        private Vector3 lastSurfaceVelocity;
        private float stunUntil;
        private bool recoveryRequested;
        private float stillness;
        private Vector3 upperLookDirection;
        private bool upperLookActive;
        private int stanceSide = -1;
        private GroundFrame groundFrame;

        public BipedMotion Motion { get; private set; }
        public Rigidbody PelvisBody => body;
        public Vector3 PelvisPosition => body != null ? body.position : transform.position;
        public Vector3 CenterOfMass => body != null ? body.worldCenterOfMass : transform.position;
        public Vector3 TargetBalancePoint => body != null && groundFrame.Valid && !player.IsRagdoll
            ? groundFrame.BalancePoint : PelvisPosition;
        public Vector3 TargetBalanceDirection => (TargetBalancePoint - PelvisPosition).normalized;
        public Vector3 PelvisVelocity => body != null ? body.velocity : Vector3.zero;
        public Vector3 PelvisAcceleration { get; private set; }
        public Vector3 GravityAcceleration { get; private set; }
        public Vector3 Up { get; private set; } = Vector3.up;
        public Vector3 PelvisAngularVelocity => body != null ? body.angularVelocity : Vector3.zero;
        public Quaternion PelvisOrientation => body != null ? body.rotation : transform.rotation;
        public float ImpactAcceleration { get; private set; }
        public Vector3 GroundRelativeVelocity { get; private set; }
        public Vector3 TargetGroundVelocity { get; private set; }
        public Vector3 TargetGroundAcceleration { get; private set; }
        public Quaternion TargetPelvisOrientation { get; private set; }
        public float FootLockSpeed { get; private set; }
        public float TargetPelvisHeight { get; private set; }
        public BipedSupportLevel SupportLevel { get; private set; }
        public bool IsBraking => GroundRelativeVelocity.magnitude > GroundSpeedTolerance
            && Vector3.Dot(GroundRelativeVelocity.normalized, TargetGroundVelocity - GroundRelativeVelocity)
                < -GroundSpeedTolerance;
        public bool IsJumping { get; private set; }
        public bool IsStrafing { get; private set; }
        public bool CanRecover => player != null && player.IsRagdoll && Time.time >= stunUntil;
        public bool IsRecovering => recoveryRequested;
        public bool IsSprinting => Motion == BipedMotion.Running && FootLockSpeed > (settings.RunSpeed + settings.SprintSpeed) * 0.5f;
        public int SupportCount
        {
            get
            {
                int count = 0;
                foreach (Foot foot in feet)
                    if (foot.Planted)
                        count++;
                return count;
            }
        }
        public float JumpCharge
        {
            get
            {
                if (!jumpHeld)
                    return 0f;
                return settings.JumpChargeTime > 0f ? Mathf.Clamp01((Time.time - jumpPressedAt) / settings.JumpChargeTime) : 1f;
            }
        }

        private float ReachSlack => Mathf.Max(0f, settings.LegExtensionSlack);
        private float ContactSkin => Mathf.Max(0f, settings.FootContactSkin);
        private float GroundSpeedTolerance => Mathf.Max(0f, settings.GroundSpeedTolerance);
        private float MaximumSupportSlope => settings.MaximumLean >= 90f ? float.PositiveInfinity
            : Mathf.Tan(Mathf.Max(0f, settings.MaximumLean) * Mathf.Deg2Rad);

        public bool TryGetFootPose(int side, out Vector3 hip, out Vector3 sole, out bool planted)
        {
            hip = default;
            sole = default;
            planted = false;
            if (side < 0 || side >= feet.Length || pose == null || !pose.TryGetPresentedSole(side, out hip, out sole))
                return false;
            planted = feet[side].Planted;
            return true;
        }

        private void Awake()
        {
            player = GetComponent<Player>();
            pose = GetComponent<BipedPose>();
            UpdateGravityFrame();
        }

        private void UpdateGravityFrame()
        {
            GravityAcceleration = BipedGravityField.AccelerationAt(PelvisPosition, gameObject.scene);
            if (GravityAcceleration.sqrMagnitude > 0.000001f)
            {
                Vector3 nextUp = -GravityAcceleration.normalized;
                if (Vector3.Dot(nextUp, Up) < 0.999999f)
                {
                    Up = nextUp;
                    fore = FlatForward(fore);
                    TargetPelvisOrientation = Quaternion.LookRotation(FlatForward(TargetPelvisOrientation * Vector3.forward), Up);
                    float slopeCosine = Mathf.Cos(Mathf.Clamp(settings.MaximumSlope, 0f, 89f) * Mathf.Deg2Rad);
                    for (int side = 0; side < feet.Length; side++)
                        if (feet[side].Planted && Vector3.Dot(feet[side].Normal, Up) < slopeCosine)
                            Release(side);
                    lastSurfaceVelocity = Vector3.zero;
                }
            }
            ground.Up = Up;
        }

        private void OnEnable()
        {
            player.SetLocomotionActive(true);
            BindBody();
            Vector3 heading = body != null ? fore : FlatForward(transform.forward);
            TargetPelvisOrientation = Quaternion.LookRotation(heading, Up);
        }

        private void OnDisable()
        {
            if (player == null)
                return;
            if (!player.IsRagdoll)
                pose.ResetBodyPresentation();
            ReleaseHandContacts();
            UnbindBody();
            RestoreRagdollGravity();
            player.SetLocomotionActive(false);
        }

        public void SetInput(Vector3 worldMove, bool walk, bool fast, bool jump, bool strafe = false)
        {
            IsStrafing = strafe;
            Vector3 planarInput = Vector3.ProjectOnPlane(worldMove, Up);
            float deadZone = Mathf.Clamp01(settings.InputDeadZonePercent * 0.01f);
            float strength = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(deadZone, 1f, planarInput.magnitude));
            input = planarInput.normalized * strength;
            if (strength > 0f && !IsStrafing)
                TargetPelvisOrientation = Quaternion.LookRotation(planarInput, Up);
            walking = walk;
            sprint = fast;
            if (jump && !jumpHeld)
                jumpPressedAt = Time.time;
            if (!jump && jumpHeld)
            {
                jumpPower = JumpCharge;
                jumpQueuedUntil = Time.time + Mathf.Max(0f, settings.JumpBuffer);
            }

            jumpHeld = jump;
        }

        public void RequestRecovery()
        {
            if (CanRecover && !recoveryRequested)
                recoveryRequested = BeginHandRecovery();
        }

        public void ClearInput()
        {
            input = Vector3.zero;
            sprint = false;
            IsStrafing = false;
            jumpHeld = false;
            jumpQueuedUntil = -1f;
            SetHandInput(false, false, Vector3.zero, false);
        }

        private void BindBody()
        {
            UnbindBody();
            stanceSide = -1;
            groundFrame = default;
            currentBody = player.Body;
            if (currentBody == null)
                return;
            body = currentBody.Body;
            originalMass = body.mass;
            originalConstraints = body.constraints;
            originalCollisionMode = body.collisionDetectionMode;
            originalInterpolation = body.interpolation;
            originalAngularSpeed = body.maxAngularVelocity;
            originalLinearDrag = body.drag;
            originalUseGravity = body.useGravity;
            originalAutomaticCenterOfMass = body.automaticCenterOfMass;
            originalCenterOfMass = body.centerOfMass;
            currentBody.Impact += ReceiveImpact;
            previousVelocity = body.velocity;
            lastSurfaceVelocity = Vector3.zero;
            fore = FlatForward(body.rotation * Vector3.forward);
            topology = 0;
            RefreshPose();
            if (!player.IsRagdoll)
                ConfigureActiveBody();
        }

        private void ConfigureActiveBody()
        {
            body.constraints = originalConstraints & ~RigidbodyConstraints.FreezeRotation;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = Mathf.Max(1f, settings.MaximumYawSpeed * Mathf.Deg2Rad);
            body.mass = Mathf.Max(0.1f, pose.ConnectedMass);
            body.drag = 0f;
        }

        private void RestoreBody()
        {
            if (body == null)
                return;
            body.mass = originalMass;
            body.constraints = originalConstraints;
            body.interpolation = originalInterpolation;
            body.collisionDetectionMode = originalCollisionMode;
            body.maxAngularVelocity = originalAngularSpeed;
            body.drag = originalLinearDrag;
            body.useGravity = originalUseGravity;
            if (originalAutomaticCenterOfMass)
                body.ResetCenterOfMass();
            else
                body.centerOfMass = originalCenterOfMass;
        }

        private void UnbindBody()
        {
            if (currentBody != null)
                currentBody.Impact -= ReceiveImpact;
            RestoreBody();
            currentBody = null;
            body = null;
        }

        private void RefreshPose()
        {
            int signature = player.Limbs.Count;
            foreach (Limb limb in player.Limbs)
            {
                unchecked
                {
                    signature = signature * 31 + limb.GetInstanceID();
                    signature = signature * 31 + (limb.ConnectedLimb != null ? limb.ConnectedLimb.GetInstanceID() : 0);
                    signature = signature * 31 + (player.IsConnected(limb) ? 1 : 0);
                }
            }
            if (signature == topology && pose.ConnectedMass > 0f)
                return;
            topology = signature;
            pose.Bind(player);
            int slots = Mathf.Max(2, pose.LegSlotCount);
            if (feet.Length != slots)
            {
                ReleaseAll();
                feet = new Foot[slots];
                for (int side = 0; side < feet.Length; side++)
                    feet[side] = new Foot();
                supportCapacities = new float[slots];
                supportShares = new float[slots];
            }
        }

        private void FixedUpdate()
        {
            BeginDebugPhysicsStep();
            if (player.Body != currentBody)
                BindBody();
            if (body == null)
                return;
            UpdateGravityFrame();
            float dt = Time.fixedDeltaTime;
            if (player.IsRagdoll)
            {
                if (Motion != BipedMotion.Ragdoll)
                {
                    RestoreBody();
                    ReleaseAll();
                    pose.ResetBodyPresentation();
                    EnableFreeRagdoll();
                }
                Motion = BipedMotion.Ragdoll;
                ApplyRagdollGravity();
                if (recoveryRequested)
                {
                    if (!HasRecoveryArms())
                        recoveryRequested = false;
                    else if (UpdateHandRecovery(dt))
                        CompleteRecovery();
                }
                return;
            }
            if (Motion == BipedMotion.Ragdoll)
            {
                RestoreRagdollGravity();
                previousVelocity = body.velocity;
                ConfigureActiveBody();
            }
            float sampleTime = Mathf.Max(Time.fixedDeltaTime, settings.ImpactSampleWindow);
            ImpactAcceleration = impactImpulse.magnitude / (Mathf.Max(0.1f, body.mass) * sampleTime);
            impactImpulse = Vector3.zero;
            if (ImpactAcceleration > 0f && ImpactAcceleration >= settings.ImpactAccelerationThreshold)
            {
                EnterRagdoll();
                return;
            }

            RefreshPose();
            // 本步受力和落脚共享上一轮固定步姿态解算出的质心。
            float mass = Mathf.Max(0.1f, pose.ConnectedMass);
            if (body.mass != mass)
                body.mass = mass;
            body.centerOfMass = pose.LocalCenterOfMass;
            body.AddForce(GravityAcceleration, ForceMode.Acceleration);
            Vector3 velocity = body.velocity;
            PelvisAcceleration = Vector3.Lerp(PelvisAcceleration, (velocity - previousVelocity) / dt,
                Blend(dt, settings.AccelerationFilter));
            previousVelocity = velocity;
            fore = FlatForward(body.rotation * Vector3.forward);

            int available = ReadFeet(dt);
            if (SupportCount > 0)
                lastSurfaceVelocity = AverageGroundVelocity();
            Vector3 relativeVelocity = velocity - lastSurfaceVelocity;
            GroundRelativeVelocity = Vector3.ProjectOnPlane(relativeVelocity, Up);
            float stabilitySpeedSquared = GroundSpeedTolerance * GroundSpeedTolerance;
            Vector3 desiredVelocity = Vector3.ProjectOnPlane(input, Up) * settings.RequestedSpeed(walking, sprint, available);
            float quietSpeed = Mathf.Max(0.001f, GroundSpeedTolerance);
            TargetGroundVelocity = desiredVelocity * Mathf.SmoothStep(0f, 1f, desiredVelocity.magnitude / quietSpeed);
            bool quietStanding = TargetGroundVelocity.sqrMagnitude <= stabilitySpeedSquared
                && GroundRelativeVelocity.sqrMagnitude <= stabilitySpeedSquared;
            float driveAcceleration = Mathf.Max(0f, settings.DriveAcceleration);
            float response = settings.VelocityResponse > 0f ? settings.VelocityResponse : dt;
            Vector3 accelerationRequest = Vector3.ClampMagnitude((TargetGroundVelocity - GroundRelativeVelocity)
                / response, driveAcceleration);
            TargetGroundAcceleration = Vector3.Lerp(TargetGroundAcceleration, accelerationRequest,
                Blend(dt, settings.AccelerationFilter));
            float movement = Mathf.Max(GroundRelativeVelocity.magnitude, TargetGroundVelocity.magnitude);
            movement = Mathf.Max(movement, TargetGroundAcceleration.magnitude * response);
            float contactSpeed = Mathf.Sqrt(2f * GravityAcceleration.magnitude * Mathf.Max(ContactSkin, ReachSlack));
            float transitionSpeed = Mathf.Max(0.001f, Mathf.Max(GroundSpeedTolerance, contactSpeed));
            stillness = (1f - Mathf.SmoothStep(0f, 1f, (movement - GroundSpeedTolerance) / transitionSpeed))
                * (1f - JumpCharge);
            if (IsJumping || jumpQueuedUntil >= Time.time)
                stillness = 0f;
            FootLockSpeed = GroundRelativeVelocity.magnitude;
            if (SupportCount > 0)
            {
                float totalSpeed = 0f;
                foreach (Foot foot in feet)
                {
                    if (foot.Planted)
                        totalSpeed += Vector3.ProjectOnPlane(velocity - foot.GroundVelocity, foot.Normal).magnitude;
                }
                FootLockSpeed = totalSpeed / SupportCount;
            }

            groundFrame = MeasureGroundFrame(dt);
            float normalForce = RequestSupport(dt, available);
            if (UpdateSupport(dt))
            {
                groundFrame = MeasureGroundFrame(dt);
                normalForce = RequestSupport(dt, available);
            }
            UpdateStanceSide(dt);
            float remainingSupport = SupportTime();
            float pelvisLandingTime = PredictPelvisLandingTime(remainingSupport);
            int nextSide = NextFoot();
            int landedSide = StepFreeFoot(nextSide, dt, remainingSupport, pelvisLandingTime, true) ? nextSide : -1;
            for (int side = 0; side < feet.Length; side++)
            {
                if (side != nextSide && StepFreeFoot(side, dt, remainingSupport, pelvisLandingTime, stanceSide < 0, landedSide >= 0)
                    && landedSide < 0)
                    landedSide = side;
            }
            if (landedSide >= 0)
                stanceSide = landedSide;

            if (SupportCount > 0)
            {
                lastSupport = Time.time;
                IsJumping = false;
            }
            if (available > 0)
                TryJump();

            int supports = SupportCount;
            bool preparing = false;
            foreach (Foot foot in feet)
                preparing |= foot.HasCandidate;
            bool travelling = FootLockSpeed > GroundSpeedTolerance && !IsBraking;
            Motion = quietStanding && supports > 0 && !IsJumping ? BipedMotion.Standing
                : supports == 0 && (!preparing || !travelling || IsJumping)
                ? BipedMotion.Airborne
                : !travelling ? BipedMotion.Stabilizing
                : FootLockSpeed <= (settings.WalkSpeed + settings.RunSpeed) * 0.5f ? BipedMotion.Walking : BipedMotion.Running;
            if (supports > 0)
                ApplySupport(normalForce, dt);
            else
                ApplyAir(velocity);
            if (player.IsRagdoll)
                return;

            ApplyCoreAlignment(dt);
            ApplyYaw(dt);
            ApplyPresentation(dt);
        }

        private int ReadFeet(float dt)
        {
            int count = 0;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                foot.Available = pose.TryGetLeg(side, out foot.Hip, out foot.Reach, out foot.Mass);
                if (!foot.Available)
                {
                    Release(side);
                    foot.Initialized = false;
                    foot.HasCandidate = false;
                    continue;
                }

                count++;
                Vector3 hipDisplacement = pose.HipDisplacement(side);
                Vector3 localHipDisplacement = Quaternion.Inverse(body.rotation) * hipDisplacement;
                foot.HipVelocity = body.GetPointVelocity(foot.Hip);
                if (foot.Initialized)
                    foot.HipVelocity += body.rotation * ((localHipDisplacement - foot.LocalHipDisplacement) / dt);
                foot.HipDisplacement = hipDisplacement;
                foot.LocalHipDisplacement = localHipDisplacement;
                if (!foot.Initialized)
                {
                    foot.Sole = pose.NominalFootPosition(side);
                    foot.SwingVelocity = foot.HipVelocity;
                    foot.LiftOffRetreatSpeed = 0f;
                    foot.LiftOffOffset = Vector3.zero;
                    foot.AngularVelocity = Vector3.zero;
                    foot.RenderRotation = FootRotation(Up);
                    foot.Initialized = true;
                }
                if (!foot.Planted)
                    continue;
                if (!foot.Ground.IsValid)
                {
                    Release(side);
                    continue;
                }
                foot.Ground.Sample(out Vector3 point, out foot.Normal, out Vector3 reportedVelocity);
                Vector3 measured = (point - foot.Sole) / dt;
                foot.GroundVelocity = reportedVelocity.sqrMagnitude > 0.0001f ? reportedVelocity : measured;
                foot.Sole = point;
                if ((foot.Hip - foot.Sole).sqrMagnitude > foot.Reach * foot.Reach)
                    Release(side);
            }

            return count;
        }

        private Vector3 AverageGroundVelocity()
        {
            Vector3 total = Vector3.zero;
            foreach (Foot foot in feet)
            {
                if (foot.Planted)
                    total += foot.GroundVelocity;
            }
            return SupportCount == 0 ? Vector3.zero : total / SupportCount;
        }

        private bool UpdateSupport(float dt)
        {
            if (SupportCount < 2 || SupportLevel == BipedSupportLevel.Recovery)
                return false;

            int release = -1;
            float leastMargin = float.PositiveInfinity;
            float maxStrain = 0f;
            bool allTrailing = true;
            int trailingFoot = -1;
            float trailingMargin = float.PositiveInfinity;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (!foot.Planted)
                    continue;
                float tolerance = Mathf.Lerp(settings.PlacementTolerance,
                    Mathf.Max(settings.PlacementTolerance, pose.FootContactLever(side)), stillness);
                float vertical = Vector3.Dot(foot.Hip - foot.Sole, foot.Normal);
                float travel = Mathf.Sqrt(Mathf.Max(0f, foot.Reach * foot.Reach - vertical * vertical));
                float error = Vector3.ProjectOnPlane(FootGoal(side) - foot.Sole, foot.Normal).magnitude;
                float strain = error - Mathf.Max(tolerance, travel);
                Vector3 groundTravel = Vector3.ProjectOnPlane(foot.HipVelocity - foot.GroundVelocity, foot.Normal);
                bool trailing = Vector3.Dot(foot.Hip - foot.Sole, groundTravel) > 0f;
                allTrailing &= trailing;

                float acceleration = settings.LegForce(side) / Mathf.Max(0.1f, foot.Mass);
                float preparation = TimeToCover(error, 0f, acceleration);
                float margin = ContactSupportTime(foot) - preparation * (1f - stillness);
                if (strain > 0f && (release < 0 || margin < leastMargin || (margin == leastMargin && strain > maxStrain)))
                {
                    release = side;
                    leastMargin = margin;
                    maxStrain = strain;
                }
                if (trailing && margin < trailingMargin)
                {
                    trailingFoot = side;
                    trailingMargin = margin;
                }
            }

            if (release < 0 && allTrailing && trailingMargin <= dt)
                release = trailingFoot;
            if (release < 0)
                return false;

            Release(release);
            return true;
        }

        private void UpdateStanceSide(float dt)
        {
            if (SupportCount == 0 || (stanceSide >= 0 && feet[stanceSide].Planted))
                return;

            float bestCapacity = -1f;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (!foot.Planted)
                    continue;
                float capacity = LegNormalCapacity(side, foot.Normal) * SupportShare(side, dt);
                if (capacity > bestCapacity)
                {
                    bestCapacity = capacity;
                    stanceSide = side;
                }
            }
        }

        private int NextFoot()
        {
            int best = -1;
            float closest = float.PositiveInfinity;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (!foot.Available || foot.Planted || side == stanceSide)
                    continue;
                float distance = (FootGoal(side) - foot.Sole).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    best = side;
                }
            }
            if (best >= 0)
                return best;
            return stanceSide >= 0 ? stanceSide : 0;
        }

        private Vector3 FootGoal(int side, Vector3 predictedTravel = default)
        {
            Foot foot = feet[side];
            Vector3 nominal = pose.NominalFootPosition(side) + foot.HipDisplacement;
            Vector3 lateral = Vector3.Cross(Up, fore).normalized;
            float hipWidth = Vector3.Dot(foot.Hip - body.position, lateral);
            float soleWidth = Vector3.Dot(nominal - body.position, lateral);
            float clearance = 0.5f * pose.FootContactLever(side);
            float targetWidth = Mathf.Sign(hipWidth) * Mathf.Max(Mathf.Abs(soleWidth), Mathf.Abs(hipWidth) + clearance);
            Vector3 balance = Vector3.ProjectOnPlane(TargetBalancePoint - body.position, Up);
            Vector3 standingGoal = nominal + balance + lateral * (targetWidth - soleWidth);
            float reach = foot.Reach * settings.StanceReachRatio;
            if (reach <= 0f)
                return Vector3.Lerp(nominal + balance, standingGoal, stillness);

            float response = 0.5f * Mathf.Sqrt(foot.Reach / Mathf.Max(1f, GravityAcceleration.magnitude));
            Vector3 lead = GroundRelativeVelocity * response;
            lead /= Mathf.Sqrt(1f + lead.sqrMagnitude / (reach * reach));
            Vector3 leadDirection = lead.normalized;
            lead -= leadDirection * Mathf.Clamp(Vector3.Dot(leadDirection, predictedTravel), 0f, lead.magnitude);
            Vector3 travel = (GroundRelativeVelocity + TargetGroundAcceleration * response).normalized;
            if (groundFrame.Valid)
            {
                // 行进前摆沿用可达行程。对前摆作让步的只有加速度投影，姿态造成的质心偏移仍保留。
                Vector3 projectedDrive = Vector3.ProjectOnPlane(TargetBalancePoint - CenterOfMass, Up);
                balance -= travel * Mathf.Min(0f, Vector3.Dot(projectedDrive, travel));
            }
            return Vector3.Lerp(nominal + Vector3.ClampMagnitude(lead + balance, reach), standingGoal, stillness);
        }

        private Vector3 ProjectBalancePoint(Vector3 point, Vector3 normal)
        {
            float gravity = GravityAcceleration.magnitude;
            Vector3 slope = Vector3.ClampMagnitude(-TargetGroundAcceleration
                * (settings.AccelerationSupportScale / Mathf.Max(1f, gravity)), MaximumSupportSlope);
            Vector3 down = slope - Up;
            float approach = -Vector3.Dot(down, normal);
            if (approach < Vector3.Dot(Up, normal) * 0.5f)
            {
                down = -Up;
                approach = Vector3.Dot(Up, normal);
            }
            Vector3 center = CenterOfMass;
            return center + down * (Vector3.Dot(center - point, normal) / Mathf.Max(0.001f, approach));
        }

        private GroundFrame MeasureGroundFrame(float dt)
        {
            Vector3 point = Vector3.zero;
            Vector3 normal = Vector3.zero;
            Vector3 surfaceVelocity = lastSurfaceVelocity;
            if (SupportCount > 0)
            {
                foreach (Foot foot in feet)
                {
                    if (!foot.Planted)
                        continue;
                    point += foot.Sole;
                    normal += foot.Normal;
                }
                point /= SupportCount;
                normal.Normalize();
            }
            else if (ground.TryFindAlong(transform, settings, body.position, -Up, settings.ProbeDistance,
                BipedGround.ProbeKind.SupportPlane, out BipedGround.Contact contact, out point, out normal))
            {
                contact.Sample(out _, out _, out surfaceVelocity);
            }
            else
            {
                TargetPelvisHeight = Vector3.Dot(body.position, Up);
                return new GroundFrame { Normal = Up, Velocity = surfaceVelocity };
            }

            float standing = Mathf.Max(ReachSlack, pose.StandingBodyClearance - ReachSlack);
            float depthPerSpeed = Mathf.Max(0f, settings.SpeedCrouchPerSpeed);
            float speedDepthLimit = Mathf.Max(0f, settings.MaximumSpeedCrouchDepth);
            float runDepth = Mathf.Min(speedDepthLimit, Mathf.Max(0f, settings.RunSpeed) * depthPerSpeed);
            float linearSpeedDepth = GroundRelativeVelocity.magnitude * depthPerSpeed;
            float extraDepth = Mathf.Max(0f, linearSpeedDepth - runDepth);
            float depthRoom = speedDepthLimit - runDepth;
            float motionDepth = Mathf.Min(linearSpeedDepth, runDepth)
                + depthRoom * extraDepth / Mathf.Max(0.001f, depthRoom + extraDepth);
            motionDepth += TargetGroundAcceleration.magnitude * Mathf.Max(0f, settings.AccelerationCrouchPerAcceleration);
            motionDepth *= 1f - stillness;
            float fold = 0f;
            float fullFold = 0f;
            for (int side = 0; side < feet.Length; side++)
            {
                if (!feet[side].Available)
                    continue;
                fold = Mathf.Max(fold, pose.CrouchDepth(side));
                fullFold = Mathf.Max(fullFold, pose.FullFoldDepth(side));
            }
            motionDepth = Mathf.Min(motionDepth, fold);
            float jumpDepth = Mathf.Clamp(settings.JumpCrouchDepth, 0f, fullFold);
            float depth = Mathf.Min(Mathf.Max(fold, jumpDepth), motionDepth + jumpDepth * JumpCharge);
            float upAlignment = Mathf.Max(0.001f, Vector3.Dot(Up, normal));
            float targetClearance = (standing - depth) * upAlignment;
            float error = targetClearance - Vector3.Dot(body.position - point, normal);
            TargetPelvisHeight = Vector3.Dot(body.position, Up) + error / upAlignment;

            float gravity = Mathf.Max(0f, -Vector3.Dot(GravityAcceleration, normal));
            float characteristicSpeed = Mathf.Sqrt(gravity * standing);
            float speed = Vector3.ProjectOnPlane(body.velocity - surfaceVelocity, normal).magnitude;
            float reserve = Mathf.Max(ContactSkin, Mathf.Min(fold * upAlignment,
                gravity / Mathf.Max(settings.HeightGain, 1f) * speed / Mathf.Max(0.01f, speed + characteristicSpeed)));
            float standingReserve = Mathf.Max(ReachSlack * upAlignment, gravity * dt * dt);
            reserve = Mathf.Lerp(Mathf.Max(reserve, gravity * dt * dt), standingReserve, stillness);
            float movingLimit = (standing - Mathf.Max(fold, jumpDepth)) * upAlignment;
            float standingLimit = targetClearance - Mathf.Max(2f * standingReserve, settings.PlacementTolerance * upAlignment);
            float lowestClearance = Mathf.Lerp(movingLimit, standingLimit, stillness);
            return new GroundFrame
            {
                Valid = true, Point = point, Normal = normal, Velocity = surfaceVelocity,
                BalancePoint = ProjectBalancePoint(point, normal),
                TargetClearance = targetClearance, Error = error, LandingReserve = reserve,
                RecoveryDepth = Mathf.Max(reserve, targetClearance - reserve - lowestClearance)
            };
        }

        private float SupportTime()
        {
            float longest = 0f;
            foreach (Foot foot in feet)
            {
                if (foot.Planted)
                    longest = Mathf.Max(longest, ContactSupportTime(foot));
            }
            return longest;
        }

        private float ContactSupportTime(Foot foot)
        {
            Vector3 offset = foot.Hip - foot.Sole;
            Vector3 velocity = foot.HipVelocity - foot.GroundVelocity;
            float speedSquared = velocity.sqrMagnitude;
            if (speedSquared < 0.0001f)
                return float.PositiveInfinity;
            float along = Vector3.Dot(velocity, offset);
            float room = Mathf.Max(0f, foot.Reach * foot.Reach - offset.sqrMagnitude);
            return (Mathf.Sqrt(along * along + speedSquared * room) - along) / speedSquared;
        }

        private float LandingNeed(int side, float time, float supportTime, out bool descending)
        {
            float speed = Vector3.Dot(body.velocity - groundFrame.Velocity, groundFrame.Normal);
            float displacement = PredictNormalDisplacement(speed, time, supportTime, out float nextSpeed);
            float gravity = Mathf.Max(0f, -Vector3.Dot(GravityAcceleration, groundFrame.Normal));
            descending = nextSpeed < 0f;
            float capacity = LegNormalCapacity(side, groundFrame.Normal);
            float rising = Mathf.Max(0f, nextSpeed);
            float rise = rising * rising / Mathf.Max(0.01f, 2f * gravity);
            return groundFrame.Error - displacement + BrakingDistance(-nextSpeed, capacity, gravity) - rise;
        }

        private float LandingUrgency(float need, float reserve, out float recovery)
        {
            recovery = groundFrame.Valid ? Mathf.SmoothStep(0f, 1f,
                (need - reserve) / Mathf.Max(0.001f, groundFrame.RecoveryDepth)) : 0f;
            if (!groundFrame.Valid)
                return 0f;

            float normal = 1f - Mathf.Exp(-Mathf.Max(0f, need) / reserve);
            return Mathf.Lerp(normal, 1f, recovery);
        }

        private float PredictPelvisLandingTime(float remainingSupport)
        {
            if (!groundFrame.Valid)
                return 0f;

            Vector3 normal = groundFrame.Normal;
            float gravity = -Vector3.Dot(GravityAcceleration, normal);
            if (gravity <= 0f)
                return 0f;

            float speed = Vector3.Dot(body.velocity - groundFrame.Velocity, normal);
            float acceleration = Vector3.Dot(PelvisAcceleration, normal);
            // 地面锁点能维持更久时，以由站高和重力决定的时间尺度限制匀加速外推。
            float supported = Mathf.Min(remainingSupport, Mathf.Sqrt(2f * pose.StandingBodyClearance / gravity));
            float riseLimit = Mathf.Sqrt(2f * gravity * Mathf.Max(0f, groundFrame.Error));
            float releaseSpeed = Mathf.Min(speed + acceleration * supported, Mathf.Max(speed, riseLimit));
            float clearance = groundFrame.LandingReserve - groundFrame.Error + (speed + releaseSpeed) * 0.5f * supported;
            // 低位上升时，仍有回落到释放高度的时间。已在下降则交由当前制动需求加快摆脚。
            float fallSpeed = Mathf.Sqrt(releaseSpeed * releaseSpeed + 2f * gravity * Mathf.Max(0f, clearance));
            return supported + (releaseSpeed + fallSpeed) / gravity;
        }

        private float PredictNormalDisplacement(float speed, float time, float supportTime, out float nextSpeed)
        {
            float supported = Mathf.Min(time, supportTime);
            float free = time - supported;
            float acceleration = Vector3.Dot(PelvisAcceleration, groundFrame.Normal);
            float gravity = Mathf.Max(0f, -Vector3.Dot(GravityAcceleration, groundFrame.Normal));
            // Measured acceleration describes the supported part. After reach runs out, use free fall.
            float takeoffSpeed = speed + acceleration * supported;
            nextSpeed = takeoffSpeed - gravity * free;
            return speed * supported + 0.5f * acceleration * supported * supported
                + takeoffSpeed * free - 0.5f * gravity * free * free;
        }

        private bool StepFreeFoot(int side, float dt, float remainingSupport, float pelvisLandingTime, bool nextFoot,
            bool landedThisStep = false)
        {
            Foot foot = feet[side];
            if (!foot.Available)
                return false;

            Vector3 hipVelocity = foot.HipVelocity;
            Vector3 relativeHipVelocity = hipVelocity - groundFrame.Velocity;
            Vector3 planeNormal = groundFrame.Normal;
            float maxAcceleration = settings.LegForce(side) / Mathf.Max(0.1f, foot.Mass);
            float rate = Mathf.Sqrt(maxAcceleration / Mathf.Max(settings.PlacementTolerance, foot.Reach));
            Vector3 preferred = FootGoal(side);
            Vector3 remaining = Vector3.ProjectOnPlane(preferred - foot.Sole, planeNormal);
            Vector3 footVelocity = foot.Planted ? foot.GroundVelocity + foot.RollVelocity : foot.SwingVelocity;
            Vector3 relativeFootVelocity = footVelocity - groundFrame.Velocity;
            float closingSpeed = Vector3.Dot(relativeFootVelocity, remaining.normalized);
            float timeToPlace = TimeToCover(remaining.magnitude, closingSpeed, maxAcceleration);
            float swingResponse = rate > 0f ? Mathf.Max(dt, 1f / rate) : dt;
            float swingTime = Mathf.Clamp(timeToPlace, dt, swingResponse);
            // 较长的摆动需要预先加速和减速，位置采样仍用较短的外推跨度。
            float preparation = Mathf.Clamp(timeToPlace, dt, 2f * swingResponse);
            float need = LandingNeed(side, preparation, remainingSupport, out _);
            float currentNeed = LandingNeed(side, dt, remainingSupport, out bool descending);
            float reserve = Mathf.Max(0.001f, groundFrame.LandingReserve);
            float landingBand = Mathf.Max(reserve, groundFrame.LandingReserve + groundFrame.RecoveryDepth);
            float settling = groundFrame.Valid ? stillness * (1f - Mathf.SmoothStep(0f, 1f,
                Mathf.Abs(groundFrame.Error) / landingBand)) : 0f;
            float urgency = LandingUrgency(need, reserve, out _);
            float catchUrgency = LandingUrgency(currentNeed, reserve, out float recoveryUrgency);
            urgency = Mathf.Lerp(urgency, 1f, settling);
            catchUrgency = Mathf.Lerp(catchUrgency, 1f, settling);
            float landingTime = swingTime;
            float approach = -Vector3.Dot(relativeFootVelocity, planeNormal);
            if (groundFrame.Valid)
            {
                float clearance = Mathf.Max(0f, Vector3.Dot(foot.Sole - groundFrame.Point, planeNormal) - ContactSkin);
                if (approach * swingTime > clearance)
                    landingTime = Mathf.Max(dt, clearance / approach);
            }
            // 以本次摆动剩下的行程和盆骨回落共同估计接触时间。
            float horizon = Mathf.Min(swingResponse, Mathf.Max(landingTime, Mathf.Min(pelvisLandingTime, preparation)));
            float previewTime = Mathf.Max(dt, horizon / (1f + rate * horizon));
            float trackingWeight = previewTime / horizon;
            Vector3 measured = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(PelvisAcceleration, planeNormal),
                Mathf.Max(0f, settings.DriveAcceleration));
            Vector3 wanted = Vector3.ProjectOnPlane(TargetGroundAcceleration, planeNormal);
            Vector3 acceleration = Vector3.Lerp(measured, wanted, previewTime / (previewTime + Mathf.Max(dt, settings.VelocityResponse)));
            Vector3 travel = Vector3.ProjectOnPlane(relativeHipVelocity, planeNormal);
            Vector3 shift = travel * previewTime + 0.5f * acceleration * previewTime * previewTime;
            float normalSpeed = Vector3.Dot(relativeHipVelocity, planeNormal);
            float normalDisplacement = PredictNormalDisplacement(normalSpeed, previewTime, remainingSupport, out _);
            Vector3 predictedHip = foot.Hip + shift + planeNormal * normalDisplacement;
            // 扣掉已由摆脚实际跟踪的前伸，可达边界以预计触地的髋位计算。
            preferred = FootGoal(side, shift * trackingWeight) + shift;

            float reach = Mathf.Max(settings.PlacementTolerance, foot.Reach - ReachSlack);
            if (groundFrame.Valid)
            {
                float hipAtTarget = groundFrame.TargetClearance + Vector3.Dot(foot.Hip - body.position, planeNormal);
                float hipAtPrediction = hipAtTarget - groundFrame.Error + normalDisplacement;
                float hipClearance = Mathf.Max(0f, Mathf.Lerp(hipAtTarget, hipAtPrediction, recoveryUrgency));
                float strideReach = Mathf.Sqrt(Mathf.Max(0f, reach * reach - hipClearance * hipClearance));
                Vector3 stride = Vector3.ProjectOnPlane(preferred - predictedHip, planeNormal);
                preferred += Vector3.ClampMagnitude(stride, strideReach) - stride;
            }
            bool transferAvailable = true;
            if (!foot.Planted)
                for (int other = 0; other < feet.Length; other++)
                    if (other != side && SupportShare(other, dt) >= 1f)
                        transferAvailable = false;
            bool CanLandOn(Vector3 point, Vector3 normal, Vector3 surfaceVelocity, out bool canApproach)
            {
                Vector3 travelOnContact = Vector3.ProjectOnPlane(hipVelocity - surfaceVelocity, normal);
                bool returningForward = Vector3.Dot(point - foot.Hip, travelOnContact) > 0f
                    && Vector3.Dot(foot.SwingVelocity - hipVelocity, travelOnContact) > 0f;
                canApproach = nextFoot || returningForward;
                bool wantsContact = descending && currentNeed >= reserve;
                return SupportLevel == BipedSupportLevel.Recovery
                    || (!landedThisStep && (settling > 0f || (canApproach && transferAvailable && wantsContact)));
            }

            foot.HasCandidate = ground.TryFindLanding(transform, settings, predictedHip, reach, preferred,
                out BipedGround.Contact goalContact, out foot.Candidate, out Vector3 normal);
            Vector3 target = foot.HasCandidate ? foot.Candidate : preferred;
            Vector3 gaitTarget = target;
            Vector3 surfaceVelocity = groundFrame.Velocity;
            float arrivalBlend = 0f;
            if (foot.HasCandidate)
            {
                goalContact.Sample(out _, out _, out surfaceVelocity);
                if (!foot.Planted)
                {
                    bool needsGroundNow = CanLandOn(foot.Sole, normal, surfaceVelocity, out bool canApproach);
                    float approachUrgency = canApproach && !landedThisStep ? Mathf.Max(urgency, catchUrgency) : recoveryUrgency;
                    arrivalBlend = FollowLandingApproach(foot, dt, approachUrgency * (1f - stillness), needsGroundNow,
                        reach, ref goalContact, ref target, ref normal, ref surfaceVelocity);
                }
            }
            RecordDebugFootGoal(side, preferred);
            RecordDebugLanding(side, predictedHip, preferred, urgency,
                groundFrame.Valid ? TargetPelvisHeight + Vector3.Dot(shift, Up) - reserve / Mathf.Max(0.001f, Vector3.Dot(Up, planeNormal)) : float.NaN);
            if (foot.Planted)
                return false;
            foot.Normal = normal;

            Vector3 offset = gaitTarget - foot.Hip;
            Vector3 landingDirection = Vector3.ProjectOnPlane(offset, normal).normalized;
            float behind = Mathf.Max(0f, Vector3.Dot(foot.Hip - foot.Sole, landingDirection));
            float fold = Mathf.Min(pose.CrouchDepth(side), behind) * (1f - urgency);
            if (!nextFoot)
                fold = Mathf.Lerp(fold, pose.CrouchDepth(side), 1f - urgency);
            float extension = Mathf.Max(settings.PlacementTolerance, reach - fold);
            Vector3 equilibrium = foot.Hip + Vector3.ClampMagnitude(offset, extension);
            Vector3 anchorVelocity = hipVelocity;
            Vector3 approachOffset = Vector3.zero;
            float approachWeight = 0f;
            if (foot.HasCandidate)
            {
                Vector3 predictedTravel = Vector3.ProjectOnPlane(travel + acceleration * previewTime, normal);
                Vector3 soleTravel = Vector3.ProjectOnPlane(foot.SwingVelocity - surfaceVelocity, normal);
                float follow = Mathf.Lerp(trackingWeight, 1f, catchUrgency);
                Vector3 tangentialFeed = Vector3.Lerp(soleTravel, predictedTravel, follow);
                Vector3 feedDirection = tangentialFeed.normalized;
                float room = Vector3.Dot(gaitTarget - foot.Sole, feedDirection);
                float excessSpeed = Mathf.Max(0f, tangentialFeed.magnitude - Mathf.Max(0f, room) / landingTime);
                float braking = arrivalBlend * catchUrgency * (rate * dt / (1f + rate * dt));
                anchorVelocity = surfaceVelocity + tangentialFeed - feedDirection * (excessSpeed * braking);
                if (nextFoot)
                {
                    Vector3 remainingToContact = gaitTarget - foot.Sole;
                    Vector3 tangentialGap = Vector3.ProjectOnPlane(remainingToContact, normal);
                    float closingOnContact = Vector3.Dot(soleTravel - predictedTravel, tangentialGap.normalized);
                    float contactTime = TimeToCover(tangentialGap.magnitude, closingOnContact, maxAcceleration);
                    float soleClearance = Mathf.Max(0f, -Vector3.Dot(remainingToContact, normal) - ContactSkin);
                    anchorVelocity -= normal * (urgency * soleClearance / Mathf.Max(landingTime, contactTime));
                    if (soleClearance > 0f && recoveryUrgency < 1f)
                    {
                        float soleNormalSpeed = Vector3.Dot(foot.SwingVelocity - surfaceVelocity, normal);
                        float gravity = Mathf.Max(0.01f, -Vector3.Dot(GravityAcceleration, normal));
                        float descentTime = TimeToCover(soleClearance, -soleNormalSpeed, gravity);
                        float arrivalTime = Mathf.Max(pelvisLandingTime, descentTime);
                        approachWeight = Mathf.SmoothStep(0f, 1f, (arrivalTime - contactTime) / swingResponse)
                            * (1f - recoveryUrgency) * (1f - settling);
                        Vector3 releasedOffset = body.rotation * foot.LiftOffOffset;
                        Vector3 approachSpan = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(offset - releasedOffset, normal), reach);
                        float hipClearance = Mathf.Max(0.001f, -Vector3.Dot(offset, normal));
                        // 只有能提前到位时才分摊行程。落高的平方根使切向目标随下落一直移动到触点。
                        float remainingApproach = Mathf.Sqrt(Mathf.Clamp01(soleClearance / hipClearance));
                        float nextApproach = Mathf.Sqrt(Mathf.Clamp01((soleClearance + soleNormalSpeed * dt) / hipClearance));
                        approachSpan *= approachWeight;
                        approachOffset = approachSpan * remainingApproach;
                        anchorVelocity += approachSpan * ((remainingApproach - nextApproach) / dt);
                    }
                }
            }
            float length = offset.magnitude;
            if (length > extension)
            {
                anchorVelocity = hipVelocity
                    + Vector3.ProjectOnPlane(anchorVelocity - hipVelocity, offset / length) * (extension / length);
            }

            float step = rate * dt;
            Vector3 gapToEquilibrium = equilibrium - foot.Sole;
            Vector3 tangentialGapToEquilibrium = Vector3.ProjectOnPlane(gapToEquilibrium, normal);
            Vector3 approachGap = tangentialGapToEquilibrium - approachOffset;
            float responseTime = (2f + step) / Mathf.Max(0.01f, rate);
            float predictedShare = pelvisLandingTime / (responseTime + pelvisLandingTime);
            float travelTime = responseTime + pelvisLandingTime * predictedShare * (1f - catchUrgency) * (1f - approachWeight);
            // 按盆骨预测的剩余时间分摊切向行程，在落脚紧迫时恢复腿原有的响应。
            Vector3 closingVelocity = (gapToEquilibrium - tangentialGapToEquilibrium) / responseTime
                + approachGap / travelTime;
            Vector3 spring = (closingVelocity + anchorVelocity - foot.SwingVelocity)
                * (rate * (2f + step) / ((1f + step) * (1f + step)));
            Vector3 planarVelocity = Vector3.ProjectOnPlane(GroundRelativeVelocity, normal);
            Vector3 direction = planarVelocity.normalized;
            float backwards = Mathf.Clamp(Vector3.Dot(hipVelocity - foot.SwingVelocity, direction),
                0f, foot.LiftOffRetreatSpeed);
            float inertia = Mathf.Max(0f, settings.SwingInertiaTime) * rate * backwards
                / Mathf.Max(0.01f, Mathf.Max(settings.WalkSpeed, planarVelocity.magnitude));
            Vector3 towardHip = foot.Hip - foot.Sole;
            float hipHeight = Vector3.Dot(towardHip, normal);
            float availableStride = Mathf.Sqrt(Mathf.Max(0f, reach * reach - hipHeight * hipHeight));
            float trailing = Mathf.Clamp01(Vector3.Dot(towardHip, direction)
                / Mathf.Max(0.001f, availableStride));
            // 复用原本拉脚向前的力。后甩越快，越多的力沿腿朝髋传递，带出向上的分量。
            float hipPull = Mathf.Max(0f, Vector3.Dot(spring, direction)) * trailing * inertia / (1f + inertia);
            spring += (towardHip.normalized - direction) * hipPull;
            foot.SwingVelocity += (Vector3.ClampMagnitude(spring, maxAcceleration) + GravityAcceleration) * dt;
            Vector3 startSole = foot.Sole;
            foot.Sole += foot.SwingVelocity * dt;

            Vector3 leg = foot.Sole - foot.Hip;
            if (leg.sqrMagnitude > foot.Reach * foot.Reach)
            {
                if (TryFindGroundBeforeLegLimit(side, foot, startSole, dt, out BipedGround.Contact firstGround,
                        out Vector3 firstPoint, out Vector3 firstNormal, out Vector3 firstVelocity)
                    && CanLandOn(firstPoint, firstNormal, firstVelocity, out _))
                {
                    PlantFoot(foot, firstGround, firstPoint, firstNormal, firstVelocity);
                    return true;
                }

                Vector3 axis = leg.normalized;
                foot.Sole = foot.Hip + axis * foot.Reach;
                foot.SwingVelocity -= axis * Mathf.Max(0f, Vector3.Dot(foot.SwingVelocity - hipVelocity, axis));
            }

            if (!ground.TryFind(transform, settings, foot.Hip, foot.Sole, out BipedGround.Contact contact,
                out Vector3 point, out normal, preferTarget: true, sampleTargetPoint: true))
                return false;

            // 同一地形上，鞋底先检查摆动过程中算出的触点，再采用实际到达的表面。
            if (goalContact.Collider == contact.Collider)
            {
                Vector3 toCandidate = foot.Sole - target;
                if (Vector3.Dot(toCandidate, normal) <= ContactSkin
                    && Vector3.ProjectOnPlane(toCandidate, normal).sqrMagnitude
                        <= settings.PlacementTolerance * settings.PlacementTolerance
                    && pose.IsFootReachable(side, target, FootRotation(normal), settings.PlacementTolerance))
                {
                    goalContact.Sample(out Vector3 projectedPoint, out Vector3 projectedNormal, out _);
                    point -= projectedNormal * Vector3.Dot(point - projectedPoint, projectedNormal);
                    normal = projectedNormal;
                    contact = new BipedGround.Contact(goalContact.Collider, point, normal);
                }
            }
            contact.Sample(out _, out _, out surfaceVelocity);
            Vector3 separation = foot.Sole - point;
            float tolerance = settings.PlacementTolerance;
            float gap = Vector3.Dot(separation, normal);
            float soleSpeed = Vector3.Dot(foot.SwingVelocity - surfaceVelocity, normal);
            if (gap > ContactSkin
                || Vector3.ProjectOnPlane(separation, normal).sqrMagnitude > tolerance * tolerance
                || !pose.IsFootReachable(side, point, FootRotation(normal), tolerance))
                return false;

            bool canLand = CanLandOn(point, normal, surfaceVelocity, out _);
            if (!canLand || soleSpeed > 0f)
            {
                foot.Sole -= normal * Mathf.Min(0f, gap);
                foot.SwingVelocity -= normal * Mathf.Min(0f, soleSpeed);
                return false;
            }

            PlantFoot(foot, contact, point, normal, surfaceVelocity);
            return true;
        }

        private bool TryFindGroundBeforeLegLimit(int side, Foot foot, Vector3 start, float dt,
            out BipedGround.Contact contact, out Vector3 point, out Vector3 normal, out Vector3 surfaceVelocity)
        {
            contact = default;
            point = normal = surfaceVelocity = Vector3.zero;
            float reachSquared = foot.Reach * foot.Reach;
            if ((start - foot.Hip).sqrMagnitude > reachSquared
                || !ground.TryFind(transform, settings, foot.Hip, foot.Sole, out BipedGround.Contact surface,
                    out Vector3 planePoint, out Vector3 planeNormal, preferTarget: true, sampleTargetPoint: true))
                return false;

            surface.Sample(out _, out _, out Vector3 planeVelocity);
            if (!GroundCrossing(start, foot.SwingVelocity - planeVelocity, planePoint, planeNormal, dt, out float crossing))
                return false;

            // 只有鞋底越过地面接触层时仍在腿长球内，地面事件才早于伸长事件。
            Vector3 predictedSole = start + (foot.SwingVelocity - planeVelocity) * crossing;
            if (!ground.TryFind(transform, settings, foot.Hip, predictedSole, out contact,
                    out point, out normal, preferTarget: true, sampleTargetPoint: true)
                || contact.Collider != surface.Collider)
                return false;

            contact.Sample(out _, out _, out surfaceVelocity);
            Vector3 relativeVelocity = foot.SwingVelocity - surfaceVelocity;
            if (!GroundCrossing(start, relativeVelocity, point, normal, dt, out crossing))
                return false;

            Vector3 atCrossing = start + foot.SwingVelocity * crossing;
            Vector3 surfaceSeparation = start + relativeVelocity * crossing - point;
            float tolerance = settings.PlacementTolerance;
            return (atCrossing - foot.Hip).sqrMagnitude <= reachSquared
                && Vector3.ProjectOnPlane(surfaceSeparation, normal).sqrMagnitude <= tolerance * tolerance
                && pose.IsFootReachable(side, point, FootRotation(normal), tolerance);
        }

        private bool GroundCrossing(Vector3 start, Vector3 relativeVelocity, Vector3 point, Vector3 normal,
            float dt, out float time)
        {
            time = 0f;
            float closing = -Vector3.Dot(relativeVelocity, normal);
            if (closing <= 0f)
                return false;

            time = Mathf.Max(0f, Vector3.Dot(start - point, normal) - ContactSkin) / closing;
            return time <= dt;
        }

        private void PlantFoot(Foot foot, BipedGround.Contact contact, Vector3 point, Vector3 normal, Vector3 surfaceVelocity)
        {
            Quaternion flat = FootRotation(normal, foot.RenderRotation * Vector3.forward);
            foot.Ground = contact;
            foot.Normal = normal;
            foot.Sole = point;
            foot.GroundVelocity = surfaceVelocity;
            foot.RenderRotation = flat;
            foot.SupportHeading = contact.StoreDirection(flat * Vector3.forward);
            foot.PlantHeading = foot.SupportHeading;
            foot.YawSpeed = 0f;
            foot.RollOffset = Vector3.zero;
            foot.RollVelocity = Vector3.zero;
            foot.Planted = true;
        }

        private float FollowLandingApproach(Foot foot, float dt, float urgency, bool needsGroundNow, float reach,
            ref BipedGround.Contact contact, ref Vector3 point, ref Vector3 normal, ref Vector3 surfaceVelocity)
        {
            Vector3 motion = foot.SwingVelocity - surfaceVelocity;
            float descent = -Vector3.Dot(motion, normal);
            float gravity = Mathf.Max(0f, -Vector3.Dot(GravityAcceleration, normal));
            float clearance = Mathf.Max(0f, Vector3.Dot(foot.Sole - point, normal) - ContactSkin);
            float timeToSurface = gravity >= 0.01f ? TimeToCover(clearance, descent, gravity)
                : descent > 0f ? clearance / descent : float.PositiveInfinity;
            float blend = urgency * (1f - Mathf.SmoothStep(0f, 1f, (timeToSurface - dt) / (2f * dt)));
            if (blend <= 0f)
                return 0f;

            // 仿真在固定步末检测鞋底，用相同时间窗估计下降段能走过的切向距离。
            float sweepTime = needsGroundNow ? dt : Mathf.Max(2f * dt, timeToSurface);
            Vector3 soleAtContact = foot.Sole + motion * sweepTime;
            Vector3 hipAtContact = foot.Hip + (foot.HipVelocity - surfaceVelocity) * sweepTime;
            Vector3 projectedGoal = Vector3.Lerp(point, soleAtContact, blend);
            if (!ground.TryFindLanding(transform, settings, hipAtContact, reach, projectedGoal,
                out BipedGround.Contact projected, out Vector3 projectedPoint, out Vector3 projectedNormal))
                return 0f;

            contact = projected;
            foot.Candidate = point = projectedPoint;
            normal = projectedNormal;
            projected.Sample(out _, out _, out surfaceVelocity);
            return blend * dt / sweepTime;
        }

        private static float TimeToCover(float distance, float speed, float acceleration)
        {
            return (Mathf.Sqrt(speed * speed + 2f * acceleration * distance) - speed)
                / Mathf.Max(0.01f, acceleration);
        }

        private float RequestSupport(float dt, int availableLegs)
        {
            Vector3 normal = groundFrame.Normal;
            Vector3 relative = body.velocity - groundFrame.Velocity;
            float normalSpeed = Vector3.Dot(relative, normal);
            float gravity = Mathf.Max(0f, -Vector3.Dot(GravityAcceleration, normal));
            float rate = Mathf.Sqrt(Mathf.Max(0f, settings.HeightGain));
            float response = Mathf.Max(dt, 1f / Mathf.Max(0.01f, settings.NormalDamping));
            float error = groundFrame.Error;

            float strongestLeg = 0f;
            float stationaryCapacity = 0f;
            float contactSpan = 0f;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (!foot.Available)
                    continue;

                float capacity = LegNormalCapacity(side, normal) * (foot.Planted ? SupportShare(side, dt) : 1f);
                strongestLeg = Mathf.Max(strongestLeg, capacity);
                stationaryCapacity += capacity;

                float hipHeight = Mathf.Max(0f, groundFrame.TargetClearance - groundFrame.LandingReserve
                    + Vector3.Dot(foot.Hip - body.position, normal));
                float halfSpan = Mathf.Sqrt(Mathf.Max(0f, foot.Reach * foot.Reach - hipHeight * hipHeight));
                contactSpan = Mathf.Max(contactSpan, 2f * halfSpan);
            }

            // 可用支撑行程若不足以接住一次自由回落，逐渐把允许的回升高度收敛至正常触地带。
            float fallTime = Mathf.Sqrt(2f * groundFrame.LandingReserve / Mathf.Max(0.01f, gravity));
            float travelSpeed = Vector3.ProjectOnPlane(relative, normal).magnitude;
            float contactDuration = contactSpan / Mathf.Max(0.001f, travelSpeed);
            float recoveryShortage = Mathf.SmoothStep(0f, 1f,
                (fallTime - contactDuration) / Mathf.Max(dt, fallTime - response));
            float heightToBand = error - groundFrame.LandingReserve * recoveryShortage;
            float gravityStep = gravity * dt;
            float safeRiseSpeed = Mathf.Sqrt(gravityStep * gravityStep + 2f * gravity * Mathf.Max(0f, heightToBand)) - gravityStep;
            float desiredNormalSpeed = Mathf.Min(error * rate, safeRiseSpeed);
            float correction = (desiredNormalSpeed - normalSpeed) / (response + dt);
            correction = Mathf.Min(correction, (safeRiseSpeed - normalSpeed) / dt);
            float loadAcceleration = error <= 0f && normalSpeed > 0f ? 0f : Mathf.Max(0f, gravity + correction);

            // 站立承重以抵消重力为中心，按腿能施加的力和站立腿长限制高度响应。
            float length = Mathf.Max(0.001f, pose.StandingBodyClearance);
            float standingRate = Mathf.Min(rate, Mathf.Sqrt(stationaryCapacity / (body.mass * length)));
            float standingStep = 1f + standingRate * dt;
            float standingCorrection = standingRate * (standingRate * error - 2f * normalSpeed)
                / (standingStep * standingStep);
            loadAcceleration = Mathf.Lerp(loadAcceleration, Mathf.Max(0f, gravity + standingCorrection), stillness);

            float remainingDrop = Mathf.Max(ContactSkin, groundFrame.LandingReserve + groundFrame.RecoveryDepth - error);
            bool requiresRecovery = groundFrame.Valid && normalSpeed < 0f
                && BrakingDistance(-normalSpeed, strongestLeg, gravity) > remainingDrop;
            if (requiresRecovery)
            {
                // Catch the fall within the remaining bend, then the usual rise limit takes over.
                loadAcceleration = Mathf.Max(loadAcceleration,
                    gravity + normalSpeed * normalSpeed / Mathf.Max(0.01f, 2f * remainingDrop));
            }
            SupportLevel = requiresRecovery && availableLegs >= 2 ? BipedSupportLevel.Recovery
                : loadAcceleration < gravity ? BipedSupportLevel.Unloading : BipedSupportLevel.SingleFoot;
            return body.mass * loadAcceleration;
        }

        private float LegNormalCapacity(int side, Vector3 normal) =>
            settings.LegForce(side) / SupportDirection(normal).magnitude;

        private Vector3 SupportDirection(Vector3 normal)
        {
            float gravity = Mathf.Max(0.01f, -Vector3.Dot(GravityAcceleration, normal));
            return normal + Vector3.ClampMagnitude(TangentialDrive(normal) / gravity, Mathf.Max(0f, settings.GroundFriction));
        }

        private float BrakingDistance(float downwardSpeed, float normalCapacity, float gravity)
        {
            if (downwardSpeed <= 0f)
                return 0f;
            float arrest = normalCapacity / body.mass - gravity;
            return arrest > 0f ? downwardSpeed * downwardSpeed / (2f * arrest) : float.PositiveInfinity;
        }

        private float SupportShare(int side, float dt)
        {
            Foot foot = feet[side];
            if (!foot.Planted)
                return 0f;

            // 定点脚在腿长允许的这段物理步内承重，由几何余量决定该步的平均承重比例。
            return Mathf.Clamp01(ContactSupportTime(foot) / dt);
        }

        private void ApplySupport(float request, float dt)
        {
            float totalCapacity = 0f;
            int strongest = 0;
            for (int side = 0; side < feet.Length; side++)
            {
                float share = supportShares[side] = SupportShare(side, dt);
                float capacity = supportCapacities[side] = share * LegNormalCapacity(side, feet[side].Normal);
                totalCapacity += capacity;
                if (capacity > supportCapacities[strongest])
                    strongest = side;
            }
            float distribution = SupportLevel == BipedSupportLevel.Recovery ? 1f : stillness;
            float fraction = totalCapacity > 0f ? Mathf.Min(1f, request / totalCapacity) : 0f;
            int primary = stanceSide >= 0 && supportCapacities[stanceSide] > 0f ? stanceSide : strongest;
            Vector3 force = Vector3.zero;
            for (int side = 0; side < feet.Length; side++)
            {
                float singleLoad = side == primary ? Mathf.Min(request * supportShares[side], supportCapacities[side]) : 0f;
                float load = Mathf.Lerp(singleLoad, supportCapacities[side] * fraction, distribution);
                force += FootSupportForce(side, load);
            }
            body.AddForceAtPosition(force, body.position, ForceMode.Force);
        }

        private Vector3 FootSupportForce(int side, float normalLoad)
        {
            Foot foot = feet[side];
            foot.SupportForce = normalLoad > 0f ? SupportDirection(foot.Normal) * normalLoad : Vector3.zero;
            return foot.SupportForce;
        }

        private Vector3 TangentialDrive(Vector3 normal)
        {
            Vector3 acceleration = TargetGroundAcceleration;
            acceleration -= Up * (Vector3.Dot(acceleration, normal) / Mathf.Max(0.001f, Vector3.Dot(Up, normal)));
            return Vector3.ProjectOnPlane(acceleration - GravityAcceleration, normal);
        }

        private void ApplyAir(Vector3 velocity)
        {
            if (settings.TerminalSpeed <= 0f)
                return;
            float drag = velocity.sqrMagnitude / (settings.TerminalSpeed * settings.TerminalSpeed);
            body.AddForce(-velocity.normalized * (GravityAcceleration.magnitude * drag), ForceMode.Acceleration);
        }

        private void TryJump()
        {
            if (jumpQueuedUntil < Time.time || Time.time - lastSupport > Mathf.Max(0f, settings.JumpGrace)
                || IsJumping)
                return;

            float upwardSpeed = Mathf.Lerp(settings.JumpMediumSpeed, settings.JumpFullSpeed, jumpPower);
            body.AddForce(Up * Mathf.Max(0f, upwardSpeed - Vector3.Dot(body.velocity, Up)), ForceMode.VelocityChange);
            jumpQueuedUntil = -1f;
            lastSupport = -100f;
            ReleaseAll();
            IsJumping = true;
        }

        private void ApplyYaw(float dt)
        {
            float maximumYawSpeed = Mathf.Max(0f, settings.MaximumYawSpeed) * Mathf.Deg2Rad;
            body.maxAngularVelocity = Mathf.Max(1f, maximumYawSpeed);
            float tractionTorque = 0f;
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                if (foot.Planted)
                    tractionTorque += Vector3.Dot(foot.SupportForce, foot.Normal) * pose.FootContactLever(side);
            }
            if (tractionTorque <= 0f)
                return;

            Vector3 axisInertia = ApplyInertia(Up);
            float inertia = Mathf.Max(0.001f, Vector3.Dot(Up, axisInertia));
            float targetYawSpeed = 0f;
            if (!IsStrafing)
            {
                Vector3 targetHeading = TargetPelvisOrientation * Vector3.forward;
                float angle = Vector3.SignedAngle(fore, FlatForward(targetHeading), Up) * Mathf.Deg2Rad;
                float angularAcceleration = tractionTorque / inertia;
                // 制动预算包含下一物理步的转角，避免接近目标时来回超调。
                float speedPerStep = angularAcceleration * dt;
                float stoppingDistanceTerm = 2f * angularAcceleration * Mathf.Abs(angle);
                float stoppingSpeed = stoppingDistanceTerm / (Mathf.Sqrt(speedPerStep * speedPerStep + stoppingDistanceTerm) + speedPerStep);
                targetYawSpeed = Mathf.Sign(angle) * Mathf.Min(maximumYawSpeed, stoppingSpeed);
            }
            float torque = Mathf.Clamp((targetYawSpeed - Vector3.Dot(body.angularVelocity, Up)) * inertia / dt,
                -tractionTorque, tractionTorque);
            body.AddTorque(Up * torque, ForceMode.Force);
        }

        private void ApplyCoreAlignment(float dt)
        {
            float gravity = GravityAcceleration.magnitude;
            if (gravity <= 0.001f)
                return;
            float height = Mathf.Max(settings.PlacementTolerance, pose.StandingBodyClearance);
            float frequency = Mathf.Sqrt(gravity / Mathf.Max(0.01f, height));
            Vector3 tilt = AngularError(Quaternion.FromToRotation(body.rotation * Vector3.up, Up));
            Vector3 tiltSpeed = Vector3.ProjectOnPlane(body.angularVelocity, Up);
            Vector3 wanted = (tilt * (frequency * frequency) - tiltSpeed * (2f * frequency)) / (1f + dt * frequency);
            body.AddTorque(ApplyInertia(wanted), ForceMode.Force);
        }

        private Vector3 ApplyInertia(Vector3 worldAxis)
        {
            Quaternion principal = body.rotation * body.inertiaTensorRotation;
            return principal * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(principal) * worldAxis);
        }

        private void ApplyPresentation(float dt)
        {
            Quaternion left = PresentFoot(0, dt, out Vector3 leftSole);
            Quaternion right = PresentFoot(1, dt, out Vector3 rightSole);
            for (int side = 2; side < feet.Length; side++)
            {
                Quaternion rotation = PresentFoot(side, dt, out Vector3 sole);
                Foot foot = feet[side];
                pose.SetAdditionalFootTarget(side, sole, rotation, foot.Planted, foot.Ground.Collider,
                    FootRelativeVelocity(foot), foot.SupportForce);
            }
            UpdateHands(dt, out Vector3? leftHand, out Vector3? rightHand);
            pose.SetUpperBodyTargets(Up, PelvisAcceleration, upperLookDirection, upperLookActive, leftHand, rightHand,
                GravityAcceleration.magnitude);
            pose.Pose(leftSole, left, rightSole, right,
                FootRelativeVelocity(feet[0]), FootRelativeVelocity(feet[1]), feet[0].SupportForce, feet[1].SupportForce,
                feet[0].Planted, feet[1].Planted, feet[0].Ground.Collider, feet[1].Ground.Collider, GroundRelativeVelocity);
        }

        private Vector3 FootRelativeVelocity(Foot foot)
        {
            if (!foot.Available)
                return Vector3.zero;
            Vector3 velocity = foot.Planted ? foot.GroundVelocity + foot.RollVelocity : foot.SwingVelocity;
            return velocity - foot.HipVelocity;
        }

        private Quaternion PresentFoot(int side, float dt, out Vector3 sole)
        {
            Foot foot = feet[side];
            sole = foot.Sole;
            if (!foot.Available)
                return foot.RenderRotation;

            Quaternion previous = foot.RenderRotation;
            if (foot.Planted)
            {
                Vector3 heading = foot.Ground.RestoreDirection(foot.SupportHeading);
                Quaternion flat = FootRotation(foot.Normal, heading);
                float twist = Vector3.SignedAngle(flat * Vector3.forward, FootRotation(foot.Normal) * Vector3.forward, foot.Normal);
                float limit = Mathf.Max(settings.FootYawDeadZone, settings.FootYawLimit);
                float excess = Mathf.Max(0f, Mathf.Abs(twist) - settings.FootYawDeadZone);
                float travel = 0f;
                if (excess > 0f)
                {
                    float soft = Mathf.InverseLerp(settings.FootYawDeadZone, limit, Mathf.Abs(twist));
                    float spring = 120f * excess * (1f + soft * soft);
                    foot.YawSpeed = (foot.YawSpeed + Mathf.Sign(twist) * spring * dt) / (1f + 16f * dt);
                    travel = Mathf.Clamp(Mathf.Sign(twist) * foot.YawSpeed * dt,
                        Mathf.Max(0f, Mathf.Abs(twist) - limit), excess) * Mathf.Sign(twist);
                    flat = Quaternion.AngleAxis(travel, foot.Normal) * flat;
                    foot.SupportHeading = foot.Ground.StoreDirection(flat * Vector3.forward);
                }
                else
                {
                    foot.YawSpeed = 0f;
                }

                Vector3 leg = foot.Hip - foot.Sole;
                float behind = Mathf.Max(0f, Vector3.Dot(leg, flat * Vector3.forward));
                float pitch = Mathf.Min(Mathf.Max(0f, settings.ToeOffPitch),
                    Mathf.Atan2(behind, Mathf.Max(settings.PlacementTolerance, Vector3.Dot(leg, foot.Normal))) * Mathf.Rad2Deg);
                foot.RenderRotation = flat * Quaternion.AngleAxis(pitch, Vector3.right);
                Quaternion plant = FootRotation(foot.Normal, foot.Ground.RestoreDirection(foot.PlantHeading));
                Vector3 roll = pose.SoleAroundToe(side, sole, flat, foot.RenderRotation);
                Vector3 lockedToe = pose.SoleAroundToe(side, sole, plant, foot.RenderRotation);
                float toeContact = Mathf.Atan2(ContactSkin, pose.FootContactLever(side)) * Mathf.Rad2Deg;
                sole = Vector3.Lerp(roll, lockedToe, Mathf.InverseLerp(0f, toeContact, pitch));
                Vector3 offset = sole - foot.Sole;
                foot.RollVelocity = (offset - foot.RollOffset) / dt;
                foot.RollOffset = offset;
                foot.AngularVelocity = AngularError(foot.RenderRotation * Quaternion.Inverse(previous)) / dt;
            }
            else
            {
                Quaternion shinFrame = pose.AirborneFootRotation(side, sole, previous);
                if (settings.FootRotationResponse <= 0f)
                {
                    foot.AngularVelocity = Vector3.zero;
                    return foot.RenderRotation = shinFrame;
                }
                Vector3 error = AngularError(shinFrame * Quaternion.Inverse(previous));
                float rate = 1f / settings.FootRotationResponse;
                float step = rate * dt;
                foot.AngularVelocity = (foot.AngularVelocity + error * (rate * step)) / ((1f + step) * (1f + step));
                float angle = foot.AngularVelocity.magnitude * dt;
                if (angle > 0.001f)
                    foot.RenderRotation = Quaternion.AngleAxis(angle, foot.AngularVelocity.normalized) * previous;
            }

            return foot.RenderRotation;
        }

        private static Vector3 AngularError(Quaternion delta)
        {
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            return axis * Mathf.DeltaAngle(0f, angle);
        }
        private void ReceiveImpact(Collision collision)
        {
            RecordDebugCollision(collision);
            if (!player.IsRagdoll && body != null)
                impactImpulse += collision.impulse;
        }

        private void EnterRagdoll()
        {
            Vector3 motion = body.velocity;
            Vector3 rotation = body.angularVelocity;
            Vector3 pivot = body.worldCenterOfMass;
            pose.SeedRagdoll();
            ReleaseAll();
            ReleaseHandContacts();
            pose.ResetBodyPresentation(preserveTorsoPose: true);
            RestoreBody();
            player.SetRagdoll(true);
            EnableFreeRagdoll();
            foreach (Limb limb in player.Limbs)
            {
                Rigidbody rigid = limb.Body;
                if (rigid.isKinematic)
                    continue;
                rigid.velocity = motion + Vector3.Cross(rotation, rigid.worldCenterOfMass - pivot);
                rigid.angularVelocity = rotation;
            }
            Motion = BipedMotion.Ragdoll;
        }

        private void CompleteRecovery()
        {
            recoveryRequested = false;
            ReleaseAll();
            ReleaseHandContacts();
            for (int side = 0; side < feet.Length; side++)
            {
                Foot foot = feet[side];
                foot.Initialized = pose.TryGetPresentedSole(side, out foot.Hip, out foot.Sole);
                if (!foot.Initialized)
                    continue;
                foot.SwingVelocity = body.GetPointVelocity(foot.Sole);
                foot.RenderRotation = FootRotation(Up);
                foot.LocalHipDisplacement = Vector3.zero;
                foot.LiftOffRetreatSpeed = 0f;
                foot.LiftOffOffset = Vector3.zero;
                foot.Ground = default;
            }
            RestoreRagdollGravity();
            player.SetRagdoll(false);
            ConfigureActiveBody();
            ClearInput();
            fore = FlatForward(body.rotation * Vector3.forward);
            TargetPelvisOrientation = Quaternion.LookRotation(fore, Up);
            previousVelocity = body.velocity;
            lastSurfaceVelocity = Vector3.zero;
            GroundRelativeVelocity = Vector3.zero;
            TargetGroundVelocity = Vector3.zero;
            TargetGroundAcceleration = Vector3.zero;
            FootLockSpeed = 0f;
            PelvisAcceleration = Vector3.zero;
            lastSupport = -100f;
            impactImpulse = Vector3.zero;
            ImpactAcceleration = 0f;
            Motion = BipedMotion.Stabilizing;
        }

        private void EnableFreeRagdoll()
        {
            recoveryRequested = false;
            stunUntil = Time.time + settings.StunTime;
            IsJumping = false;
            body.constraints = RigidbodyConstraints.None;
            body.drag = 0f;
            ReleaseHandContacts();
            foreach (Limb limb in player.Limbs)
            {
                if (!player.IsConnected(limb))
                    continue;
                limb.Body.detectCollisions = true;
            }
        }

        private void ApplyRagdollGravity()
        {
            departedGravityBodies.Clear();
            foreach (var entry in ragdollGravity)
            {
                Rigidbody rigid = entry.Key;
                if (rigid != null && !rigid.isKinematic && player.IsConnected(rigid.GetComponent<Limb>()))
                    continue;
                if (rigid != null)
                    rigid.useGravity = entry.Value;
                departedGravityBodies.Add(rigid);
            }
            foreach (Rigidbody rigid in departedGravityBodies)
                ragdollGravity.Remove(rigid);

            foreach (Limb limb in player.Limbs)
            {
                Rigidbody rigid = limb.Body;
                if (!player.IsConnected(limb) || rigid.isKinematic)
                    continue;
                if (!ragdollGravity.ContainsKey(rigid))
                    ragdollGravity.Add(rigid, rigid.useGravity);
                rigid.useGravity = false;
                rigid.AddForce(BipedGravityField.AccelerationAt(rigid.worldCenterOfMass, gameObject.scene), ForceMode.Acceleration);
            }
        }

        private void RestoreRagdollGravity()
        {
            foreach (var entry in ragdollGravity)
                if (entry.Key != null)
                    entry.Key.useGravity = entry.Value;
            ragdollGravity.Clear();
        }

        private void ReleaseAll()
        {
            stanceSide = -1;
            SupportLevel = BipedSupportLevel.Unloading;
            for (int side = 0; side < feet.Length; side++)
                Release(side);
        }

        private void Release(int side)
        {
            Foot foot = feet[side];
            if (!foot.Planted)
                return;
            foot.Planted = false;
            if (foot.Ground.IsValid)
            {
                foot.Sole += foot.RollOffset;
            }
            else if (pose.TryGetSolvedSole(side, out _, out Vector3 solvedSole))
            {
                foot.Sole = solvedSole;
            }
            foot.SwingVelocity = foot.GroundVelocity + foot.RollVelocity;
            if (body != null)
            {
                foot.LiftOffOffset = Quaternion.Inverse(body.rotation) * (foot.Sole - foot.Hip);
                Vector3 travel = Vector3.ProjectOnPlane(body.velocity - foot.GroundVelocity, foot.Normal);
                Vector3 retreat = foot.HipVelocity - foot.SwingVelocity;
                foot.LiftOffRetreatSpeed = Mathf.Max(0f, Vector3.Dot(retreat, travel.normalized));
            }
            foot.SupportForce = Vector3.zero;
            foot.RollOffset = Vector3.zero;
            foot.RollVelocity = Vector3.zero;
        }

        private Quaternion FootRotation(Vector3 normal) => FootRotation(normal, fore);

        private Quaternion FootRotation(Vector3 normal, Vector3 direction)
        {
            Vector3 forward = Vector3.ProjectOnPlane(direction, normal);
            return Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward.normalized : fore, normal);
        }

        private Vector3 FlatForward(Vector3 forward)
        {
            Vector3 planar = Vector3.ProjectOnPlane(forward, Up);
            if (planar.sqrMagnitude > 0.001f)
                return planar.normalized;
            Vector3 reference = Mathf.Abs(Vector3.Dot(Up, Vector3.forward)) < 0.9f ? Vector3.forward : Vector3.right;
            return Vector3.ProjectOnPlane(reference, Up).normalized;
        }

        private static float Blend(float dt, float time) => 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, time));
    }
}
