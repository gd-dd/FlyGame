using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/双足姿态")]
    public sealed class BipedPose : MonoBehaviour
    {
        private const float Epsilon = 0.0001f;

        [SerializeField, InspectorName("摆臂幅度（度）")]
        [Tooltip("反冲摆臂相对自然悬垂方向的最大角度。填 0 可关闭摆臂反冲。")]
        private float armSwingAngle = 45f;

        [SerializeField, InspectorName("胯部摆转幅度（度）")]
        [Tooltip("左右脚分列前后时带动大腿根转动。实际角度由脚位及地面相对速度决定，受支撑腿长限制。")]
        private float hipTwistAngle = 14f;

        [SerializeField, InspectorName("腰部反扭上限（度）")]
        [Tooltip("限制腰部抵消腿部动量、支撑力矩和骨骼送髋时的反扭。")]
        private float waistCounterTwistAngle = 6f;

        [SerializeField, InspectorName("腰部前弯上限（度）")]
        [Tooltip("限制腰部因盆骨加速度和注视方向产生的弯曲，每个方向都使用同一套计算。")]
        private float waistForwardBend = 12f;

        [SerializeField, InspectorName("摆臂中心前移上限（度）")]
        [Tooltip("限制反冲产生的手臂中心前移。屈肘位移按实际臂长求解。")]
        private float armForwardBias = 10f;

        [SerializeField, InspectorName("自然手臂外展比例")]
        [Tooltip("自然悬垂时保留多少模型 A 姿态的外展。移动时随实际地速向内收。")]
        private float armRestSpread = 0.24f;

        [SerializeField, InspectorName("头部方向稳定比例")]
        [Tooltip("关闭注视时，降低传到头部的躯干转动比例。0 完全跟随躯干，1 稳定在骨骼髋部方向。")]
        private float headStability = 0.76f;

        [SerializeField, InspectorName("静止屈肘角（度）")]
        [Tooltip("手臂自然悬垂时的屈肘角。0 表示上下臂伸直。")]
        private float armRestFlexion = 12f;

        [SerializeField, InspectorName("摆臂屈肘上限（度）")]
        [Tooltip("摆臂反冲能量增大时，肘部屈曲趋向的角度。0 表示伸直。")]
        private float armMaximumFlexion = 100f;

        [SerializeField, InspectorName("摆腿屈膝角（度）")]
        [Tooltip("离地收腿时用于计算大腿和小腿可缩短距离的屈膝角。0 表示伸直。")]
        private float swingKneeFlexion = 70f;

        private sealed class Part
        {
            public Limb Limb;
            public Limb Parent;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Socket;
            public Vector3 AnchorOffset;
            public Vector3 Sole;
            public Vector3 Toe;
            public Vector3 BodyMassPoint;
            public Vector3 MassPointOffset;
            public RigidbodyInterpolation Interpolation;
        }

        private sealed class Leg
        {
            public Part Thigh;
            public Part Shin;
            public Part Foot;
            public Vector3 ThighDirection;
            public Vector3 ShinDirection;
            public Vector3 KneeBend;
            public Vector3 SoleFromAnkle;
            public Vector3 ToeFromSole;
            public float ThighLength;
            public float ShinLength;
            public float Reach;
            public float AngularMass;
            public bool HasSolvedPose;
            public Vector3 SolvedHip;
            public Vector3 SolvedSole;
            public Vector3 Momentum;
        }

        private sealed class Arm
        {
            public Part Upper;
            public Part Lower;
            public Part Hand;
            public Vector3 UpperDirection;
            public Vector3 LowerDirection;
            public float InwardSign;
            public Quaternion HandFrame;
            public float UpperLength;
            public float LowerLength;
            public float Mass;
            public float CenterDistance;
            public float Inertia;
            public AngularMotion Swing;
            public Vector3 PreviousSwing;
            public float Flexion;
            public float PreviousFlexion;
            public Vector3 ManualHand;
            public Vector3 PreviousManualHand;
            public float ManualBlend;
            public float PreviousManualBlend;
            public Vector3 SolvedShoulder;
            public Vector3 SolvedHand;
            public Vector3 RestHand;
        }

        private struct AngularMotion
        {
            public Vector3 Angle;
            public Vector3 Velocity;

            public void Step(Vector3 target, Vector3 momentum, Vector3 acceleration, float frequency,
                Vector3 limit, float dt)
            {
                // 隐式弹簧由关节惯量、动量和力矩驱动。达到关节边界时消去超限角速度。
                float step = frequency * dt;
                Vector3 nextVelocity = (Velocity + (acceleration + frequency * momentum
                    + frequency * frequency * (target - Angle)) * dt) / ((1f + step) * (1f + step));
                Vector3 next = Angle + nextVelocity * dt;
                for (int axis = 0; axis < 3; axis++)
                {
                    float bound = Mathf.Max(0f, limit[axis]);
                    Angle[axis] = Mathf.Clamp(next[axis], -bound, bound);
                    Velocity[axis] = next[axis] == Angle[axis] ? nextVelocity[axis] : 0f;
                }
            }
        }

        private sealed class BodyVisual
        {
            public Transform Transform;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 BodyPosition;
            public Vector3 BodyCenter;
            public Quaternion BodyRotation;
            public float HalfHeight;
            public float Volume;
        }

        private struct LegTarget
        {
            public Vector3 Sole;
            public Quaternion Rotation;
            public bool Planted;
            public bool Valid;
            public SurfacePose Surface;
            public Vector3 RelativeVelocity;
            public Vector3 SupportForce;

            public static LegTarget Blend(LegTarget previous, LegTarget current, float phase)
            {
                if (!previous.Valid || !current.Valid)
                    return current;
                previous.Surface.Resolve(ref previous.Sole, ref previous.Rotation);
                current.Surface.Resolve(ref current.Sole, ref current.Rotation);
                current.Sole = Vector3.Lerp(previous.Sole, current.Sole, phase);
                current.Rotation = Quaternion.Slerp(previous.Rotation, current.Rotation, phase);
                current.Planted = phase < 0.5f ? previous.Planted : current.Planted;
                return current;
            }
        }

        private struct FootPose
        {
            public Vector3 Ankle;
            public Quaternion Rotation;
            public float MaximumDistance;
        }

        private readonly struct SurfacePose
        {
            private readonly Transform frame;
            private readonly Vector3 localSole;
            private readonly Quaternion localRotation;

            public SurfacePose(Collider surface, Vector3 sole, Quaternion rotation)
            {
                Rigidbody surfaceBody = surface != null ? surface.attachedRigidbody : null;
                frame = surfaceBody != null ? surfaceBody.transform : surface != null ? surface.transform : null;
                if (frame == null)
                {
                    localSole = default;
                    localRotation = default;
                    return;
                }

                Vector3 origin = surfaceBody != null ? surfaceBody.position : frame.position;
                Quaternion inverse = Quaternion.Inverse(surfaceBody != null ? surfaceBody.rotation : frame.rotation);
                localSole = inverse * (sole - origin);
                localRotation = inverse * rotation;
            }

            public void Resolve(ref Vector3 sole, ref Quaternion rotation)
            {
                if (frame == null)
                    return;

                sole = frame.position + frame.rotation * localSole;
                rotation = frame.rotation * localRotation;
            }
        }

        private struct PoseTargets
        {
            public Vector3 LeftSole;
            public Quaternion LeftRotation;
            public Vector3 RightSole;
            public Quaternion RightRotation;
            public Vector3 GroundRelativeVelocity;
            public float HipYaw;
            public Vector3 UpperAngles;
            public Vector3 HeadAngles;
            public bool LeftPlanted;
            public bool RightPlanted;
            public SurfacePose LeftSurface;
            public SurfacePose RightSurface;

            public static PoseTargets Blend(PoseTargets previous, PoseTargets current, float phase)
            {
                previous.LeftSurface.Resolve(ref previous.LeftSole, ref previous.LeftRotation);
                previous.RightSurface.Resolve(ref previous.RightSole, ref previous.RightRotation);
                current.LeftSurface.Resolve(ref current.LeftSole, ref current.LeftRotation);
                current.RightSurface.Resolve(ref current.RightSole, ref current.RightRotation);
                return new PoseTargets
                {
                    LeftSole = Vector3.Lerp(previous.LeftSole, current.LeftSole, phase),
                    LeftRotation = Quaternion.Slerp(previous.LeftRotation, current.LeftRotation, phase),
                    RightSole = Vector3.Lerp(previous.RightSole, current.RightSole, phase),
                    RightRotation = Quaternion.Slerp(previous.RightRotation, current.RightRotation, phase),
                    GroundRelativeVelocity = Vector3.Lerp(previous.GroundRelativeVelocity, current.GroundRelativeVelocity, phase),
                    HipYaw = Mathf.Lerp(previous.HipYaw, current.HipYaw, phase),
                    UpperAngles = Vector3.Lerp(previous.UpperAngles, current.UpperAngles, phase),
                    HeadAngles = Vector3.Lerp(previous.HeadAngles, current.HeadAngles, phase),
                    LeftPlanted = phase < 0.5f ? previous.LeftPlanted : current.LeftPlanted,
                    RightPlanted = phase < 0.5f ? previous.RightPlanted : current.RightPlanted
                };
            }
        }

        private enum PoseOutput { Contacts, Render, RagdollSeed }

        private readonly Dictionary<Limb, Part> parts = new Dictionary<Limb, Part>();
        private readonly List<Part> activeParts = new List<Part>();
        private readonly List<Limb> removedParts = new List<Limb>();
        private readonly List<Leg> legs = new List<Leg> { null, null };
        private readonly List<Arm> arms = new List<Arm> { null, null };
        private readonly List<Vector3?> extraHandTargets = new List<Vector3?>();
        private readonly List<LegTarget> extraTargets = new List<LegTarget>();
        private List<LegTarget> previousExtra = new List<LegTarget>();
        private List<LegTarget> currentExtra = new List<LegTarget>();
        private readonly List<BodyVisual> bodyVisuals = new List<BodyVisual>();
        private Player player;
        private BodyLimb bodyPart;
        private Transform body;
        private Rigidbody physicsBody;
        private Vector3 hipPivot;
        private Vector3 waistPivot;
        private Quaternion physicsHipYaw = Quaternion.identity;
        private Vector3 physicsHipOffset;
        private bool hasBodyPose;
        private PoseTargets previousPose;
        private PoseTargets currentPose;
        private AngularMotion hipReaction;
        private AngularMotion trunkReaction;
        private AngularMotion headReaction;
        private Vector3 priorPelvisAngularVelocity;
        private Vector3 gravityUp = Vector3.up;
        private float gravityMagnitude = 9.81f;
        private Vector3 pelvisAcceleration;
        private Vector3 lookDirection;
        private bool lookEnabled;
        private Vector3? leftHandTarget;
        private Vector3? rightHandTarget;
        private float bodyMass;
        private float chestMass;
        private float connectedMass;
        private Vector3 chestCenter;
        private Vector3 upperMoment;
        private float solvePhase;
        private Vector3 solvePosition;
        private Quaternion solveRotation;
        private Vector3 solveScale;
        private PoseOutput output;

        public Vector3 AppliedPelvisOffset { get; private set; }
        public Quaternion AppliedLean { get; private set; } = Quaternion.identity;
        public float StandingBodyClearance { get; private set; }
        internal Vector3 UpperCenterOfMassOffset { get; private set; }
        internal int LegSlotCount => legs.Count;
        internal int ArmSlotCount => arms.Count;

        public void Bind(Player owner)
        {
            BodyLimb nextBody = owner != null ? owner.Body : null;
            if (owner != player || nextBody != bodyPart)
            {
                ResetBodyPresentation();
                player = owner;
                bodyPart = nextBody;
                body = nextBody != null ? nextBody.transform : null;
                physicsBody = nextBody != null ? nextBody.Body : null;
                bodyMass = physicsBody != null ? physicsBody.mass : 0f;
                StandingBodyClearance = 0f;
                parts.Clear();
                CaptureBodyVisuals();
            }

            activeParts.Clear();
            legs.Clear();
            legs.Add(null);
            legs.Add(null);
            if (body == null)
                return;

            foreach (Limb limb in owner.Limbs)
            {
                if (limb == null || limb == bodyPart || !owner.IsConnected(limb))
                    continue;

                if (!parts.TryGetValue(limb, out Part part) || part.Parent != limb.ConnectedLimb)
                {
                    if (part != null)
                        RestorePartInterpolation(part);
                    part = CapturePart(limb);
                    parts[limb] = part;
                }
                activeParts.Add(part);
            }

            removedParts.Clear();
            foreach (var entry in parts)
            {
                if (!activeParts.Contains(entry.Value))
                    removedParts.Add(entry.Key);
            }
            foreach (Limb limb in removedParts)
            {
                RestorePartInterpolation(parts[limb]);
                parts.Remove(limb);
            }

            foreach (Part part in activeParts)
            {
                if (!(part.Limb is FootLimb)
                    || !parts.TryGetValue(part.Parent, out Part shin)
                    || !parts.TryGetValue(shin.Parent, out Part thigh)
                    || !(shin.Limb is LegLimb lower) || lower.Segment != LimbSegment.Lower
                    || !(thigh.Limb is LegLimb upper) || upper.Segment != LimbSegment.Upper
                    || thigh.Parent != bodyPart)
                    continue;

                int side = thigh.Socket.x < 0f ? 0 : 1;
                Leg chain = CaptureLeg(thigh, shin, part);
                if (legs[side] == null)
                    legs[side] = chain;
                else
                    legs.Add(chain);
            }
            CapturePivotPoints();
            CaptureArms();
            UpdateStandingBodyClearance();
            CaptureChestMass();
            extraTargets.Clear();
            previousExtra.Clear();
            currentExtra.Clear();
            for (int side = 2; side < legs.Count; side++)
            {
                extraTargets.Add(default);
                previousExtra.Add(default);
                currentExtra.Add(default);
            }
        }

        private void UpdateStandingBodyClearance()
        {
            float soleDepth = 0f;
            float socketDepth = 0f;
            Vector3 up = body.up;
            foreach (Part part in activeParts)
            {
                if (!player.IsConnected(part.Limb))
                    continue;
                if (part.Limb is FootLimb)
                    soleDepth = Mathf.Max(soleDepth, -Vector3.Dot(body.TransformVector(part.Sole), up));
                else
                    socketDepth = Mathf.Max(socketDepth, -Vector3.Dot(body.TransformVector(part.Socket), up));
            }

            if (soleDepth > Epsilon)
                StandingBodyClearance = soleDepth;
            else if (StandingBodyClearance <= Epsilon)
                StandingBodyClearance = socketDepth;
        }

        public bool TryGetLeg(int side, out Vector3 hipWorld, out float reach, out float mass)
        {
            Leg leg = GetLeg(side);
            if (leg == null)
            {
                hipWorld = default;
                reach = 0f;
                mass = 0f;
                return false;
            }

            hipWorld = PhysicsHipPoint(leg);
            reach = leg.Reach;
            mass = leg.Thigh.Limb.Body.mass + leg.Shin.Limb.Body.mass + leg.Foot.Limb.Body.mass;
            return true;
        }

        public Vector3 NominalFootPosition(int side)
        {
            Leg leg = GetLeg(side);
            if (leg != null)
                return PhysicsPoint(leg.Foot.Sole);
            return physicsBody != null ? physicsBody.position : Vector3.zero;
        }

        public bool TryGetPresentedSole(int side, out Vector3 hip, out Vector3 sole)
        {
            Leg leg = GetLeg(side);
            hip = default;
            sole = default;
            if (leg == null)
                return false;
            Transform thigh = leg.Thigh.Limb.transform;
            Transform foot = leg.Foot.Limb.transform;
            hip = thigh.position + thigh.rotation * leg.Thigh.AnchorOffset;
            sole = foot.position + foot.rotation * (leg.Foot.AnchorOffset + leg.SoleFromAnkle);
            return true;
        }

        internal bool TryGetSolvedSole(int side, out Vector3 hip, out Vector3 sole)
        {
            Leg leg = GetLeg(side);
            hip = default;
            sole = default;
            if (leg == null)
                return false;

            Rigidbody foot = leg.Foot.Limb.Body;
            hip = leg.HasSolvedPose ? leg.SolvedHip : PhysicsHipPoint(leg);
            sole = leg.HasSolvedPose ? leg.SolvedSole
                : foot.position + foot.rotation * (leg.Foot.AnchorOffset + leg.SoleFromAnkle);
            return true;
        }

        public Vector3 SoleAroundToe(int side, Vector3 sole, Quaternion flatFrame, Quaternion rolledFrame)
        {
            Leg leg = GetLeg(side);
            if (leg == null)
                return sole;

            return sole + flatFrame * leg.ToeFromSole - rolledFrame * leg.ToeFromSole;
        }

        internal float FootContactLever(int side) => GetLeg(side)?.ToeFromSole.magnitude ?? 0f;

        internal Quaternion AirborneFootRotation(int side, Vector3 sole, Quaternion previous)
        {
            Leg leg = GetLeg(side);
            if (leg == null)
                return previous;

            Quaternion frame = physicsBody.rotation * physicsHipYaw;
            Vector3 hip = PhysicsHipPoint(leg);
            ResolveLeg(leg, GetFootPose(leg, sole, previous, 0f), hip, frame, out Vector3 knee, out Vector3 ankle);
            return Quaternion.FromToRotation(frame * leg.ShinDirection, ankle - knee) * frame;
        }

        public bool IsFootReachable(int side, Vector3 sole, Quaternion rotation, float tolerance = 0f,
            float minimumKneeFlexion = 0f)
        {
            Leg leg = GetLeg(side);
            return leg != null && Fits(leg, PhysicsHipPoint(leg),
                GetFootPose(leg, sole, rotation, minimumKneeFlexion), tolerance);
        }

        internal float CrouchDepth(int side) => LegShortening(side, swingKneeFlexion);

        internal float FullFoldDepth(int side) => LegShortening(side, 180f);

        private float LegShortening(int side, float kneeFlexion)
        {
            Leg leg = GetLeg(side);
            return leg != null ? leg.ThighLength + leg.ShinLength - MaximumAnkleDistance(leg, kneeFlexion) : 0f;
        }

        internal bool TryGetPelvisReachHeight(int side, Vector3 sole, Quaternion rotation, float kneeFlexion,
            out float height)
        {
            height = 0f;
            Leg leg = GetLeg(side);
            if (leg == null)
                return false;

            FootPose foot = GetFootPose(leg, sole, rotation, kneeFlexion);
            Vector3 hip = PhysicsHipPoint(leg);
            float horizontalDistance = Vector3.ProjectOnPlane(foot.Ankle - hip, gravityUp).sqrMagnitude;
            float verticalDistance = foot.MaximumDistance * foot.MaximumDistance - horizontalDistance;
            if (verticalDistance <= 0f)
                return false;

            height = Vector3.Dot(physicsBody.position + foot.Ankle - hip, gravityUp) + Mathf.Sqrt(verticalDistance);
            return true;
        }

        internal void SetUpperBodyTargets(Vector3 up, Vector3 acceleration, Vector3 direction,
            bool enabled, Vector3? leftHand, Vector3? rightHand, float gravity = -1f)
        {
            if (up.sqrMagnitude > Epsilon)
                gravityUp = up.normalized;
            gravityMagnitude = gravity >= 0f ? gravity : Physics.gravity.magnitude;
            pelvisAcceleration = acceleration;
            lookDirection = direction;
            lookEnabled = enabled;
            leftHandTarget = leftHand;
            rightHandTarget = rightHand;
        }

        internal bool TryGetArmGeometry(int side, out Vector3 shoulder, out Vector3 hand, out float reach, out float mass)
        {
            Arm arm = GetArm(side);
            shoulder = hand = Vector3.zero;
            reach = mass = 0f;
            if (arm == null)
                return false;

            shoulder = hasBodyPose ? arm.SolvedShoulder : PhysicsPoint(arm.Upper.Socket);
            hand = hasBodyPose ? arm.SolvedHand : PhysicsPoint(arm.Hand.Socket);
            reach = arm.UpperLength + arm.LowerLength;
            mass = arm.Mass;
            return true;
        }

        internal bool TryGetRestHandTarget(int side, out Vector3 hand)
        {
            Arm arm = GetArm(side);
            hand = arm == null ? Vector3.zero : hasBodyPose ? arm.RestHand : PhysicsPoint(arm.Hand.Socket);
            return arm != null;
        }

        internal HandLimb GetArmHand(int side) => GetArm(side)?.Hand.Limb as HandLimb;

        internal void SetAdditionalHandTarget(int side, Vector3? target)
        {
            int index = side - 2;
            if (index >= 0 && index < extraHandTargets.Count)
                extraHandTargets[index] = target;
        }

        internal void SetAdditionalFootTarget(int side, Vector3 sole, Quaternion rotation, bool planted,
            Collider surface, Vector3 relativeVelocity = default, Vector3 supportForce = default)
        {
            int index = side - 2;
            if (index < 0 || index >= extraTargets.Count)
                return;

            extraTargets[index] = new LegTarget
            {
                Sole = sole, Rotation = rotation, Planted = planted, Valid = true,
                Surface = new SurfacePose(planted ? surface : null, sole, rotation),
                RelativeVelocity = relativeVelocity, SupportForce = supportForce
            };
        }

        public void Pose(Vector3 pelvisOffsetWorld, Quaternion leanWorldDelta,
            Vector3 leftSole, Quaternion leftRotation, Vector3 rightSole, Quaternion rightRotation,
            Vector3 leftFootRelativeVelocity, Vector3 rightFootRelativeVelocity, Vector3 leftSupportForce,
            Vector3 rightSupportForce, bool leftPlanted = true, bool rightPlanted = true,
            Collider leftGround = null, Collider rightGround = null, Vector3 groundRelativeVelocity = default)
        {
            if (physicsBody == null || player == null || player.IsRagdoll)
                return;

            List<LegTarget> recycled = previousExtra;
            previousExtra = currentExtra;
            currentExtra = recycled;
            for (int index = 0; index < currentExtra.Count; index++)
                currentExtra[index] = extraTargets[index];
            solvePosition = physicsBody.position;
            solveRotation = physicsBody.rotation;
            solveScale = body.lossyScale;
            var next = new PoseTargets
            {
                LeftSole = leftSole, LeftRotation = leftRotation, RightSole = rightSole, RightRotation = rightRotation,
                GroundRelativeVelocity = groundRelativeVelocity,
                LeftPlanted = leftPlanted, RightPlanted = rightPlanted,
                LeftSurface = new SurfacePose(leftPlanted ? leftGround : null, leftSole, leftRotation),
                RightSurface = new SurfacePose(rightPlanted ? rightGround : null, rightSole, rightRotation)
            };
            AdvanceCounterbalance(ref next, leftFootRelativeVelocity, rightFootRelativeVelocity,
                leftSupportForce, rightSupportForce);
            previousPose = hasBodyPose ? currentPose : next;
            currentPose = next;
            SolvePose(next, physicsBody.position, physicsBody.rotation, PoseOutput.Contacts);
            hasBodyPose = true;
        }

        private void AdvanceCounterbalance(ref PoseTargets targets, Vector3 leftVelocity, Vector3 rightVelocity,
            Vector3 leftForce, Vector3 rightForce)
        {
            float dt = Time.fixedDeltaTime;
            Quaternion inverse = Quaternion.Inverse(solveRotation);
            float speed = SpeedBlend(targets.GroundRelativeVelocity.magnitude);
            float height = Mathf.Max(Epsilon, StandingBodyClearance);
            float gravity = Mathf.Max(Epsilon, gravityMagnitude);
            Vector3 pelvisSpin = physicsBody.angularVelocity;
            Vector3 angularAcceleration = hasBodyPose ? (pelvisSpin - priorPelvisAngularVelocity) / dt : Vector3.zero;
            priorPelvisAngularVelocity = pelvisSpin;

            float hipLimit = Mathf.Max(0f, hipTwistAngle) * Mathf.Deg2Rad;
            float hipTarget = HipPhaseYaw(targets, GetLeg(0), GetLeg(1), speed) * Mathf.Deg2Rad;
            float hipWidth = Mathf.Max(Epsilon, HipWidth());
            hipReaction.Step(Vector3.up * hipTarget, Vector3.zero, Vector3.zero,
                Mathf.Sqrt(gravity * height) / hipWidth, Vector3.up * hipLimit, dt);
            targets.HipYaw = hipReaction.Angle.y * Mathf.Rad2Deg;

            Vector3 netMomentum = Vector3.zero;
            Vector3 supportTorque = Vector3.zero;
            int legCount = 0;
            for (int side = 0; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                if (leg == null)
                    continue;
                LegTarget extra = side >= 2 ? currentExtra[side - 2] : default;
                Vector3 sole = side == 0 ? targets.LeftSole : side == 1 ? targets.RightSole : extra.Sole;
                Vector3 velocity = side == 0 ? leftVelocity : side == 1 ? rightVelocity : extra.RelativeVelocity;
                Vector3 force = side == 0 ? leftForce : side == 1 ? rightForce : extra.SupportForce;
                leg.Momentum = inverse * Vector3.Cross(sole - PhysicsHipPoint(leg), velocity * leg.AngularMass);
                netMomentum += leg.Momentum;
                supportTorque += inverse * Vector3.Cross(sole - physicsBody.worldCenterOfMass, force);
                legCount++;
            }

            Vector3 hipForward = solveRotation * Quaternion.AngleAxis(targets.HipYaw, Vector3.up) * Vector3.forward;
            Vector3 headLimit = HeadLimits();
            Vector3 gaze = LookAngles(hipForward, headLimit);
            float chestLever = Mathf.Max(Epsilon, Vector3.Distance(PhysicsPoint(chestCenter), PhysicsPoint(waistPivot)));
            float upperInertia = chestMass * chestLever * chestLever;
            foreach (Arm arm in arms)
            {
                if (arm == null)
                    continue;
                float lever = Vector3.Distance(PhysicsPoint(arm.Upper.Socket), PhysicsPoint(waistPivot));
                upperInertia += arm.Inertia + arm.Mass * lever * lever;
            }
            if (player.Head != null && parts.TryGetValue(player.Head, out Part head))
                upperInertia += head.Limb.Body.mass * (PhysicsPoint(head.BodyMassPoint) - PhysicsPoint(waistPivot)).sqrMagnitude;
            upperInertia = Mathf.Max(Epsilon, upperInertia);

            float torsoLimit = Mathf.Max(0f, waistForwardBend) * Mathf.Deg2Rad;
            float twistLimit = Mathf.Max(0f, waistCounterTwistAngle) * Mathf.Deg2Rad;
            Vector3 localUp = inverse * gravityUp;
            Vector3 lean = Vector3.Cross(localUp, inverse * Vector3.ProjectOnPlane(pelvisAcceleration, gravityUp)) / gravity;
            float gazeShare = chestLever / (chestLever + height);
            Vector3 trunkTarget = lean + gaze * gazeShare;
            trunkTarget.y -= Mathf.Clamp(hipReaction.Angle.y, -twistLimit, twistLimit);
            Vector3 chestSpinBefore = trunkReaction.Velocity;
            Vector3 supportYaw = new Vector3(0f, supportTorque.y, 0f);
            trunkReaction.Step(trunkTarget, -netMomentum / upperInertia, -supportYaw / upperInertia,
                Mathf.Sqrt(gravity / Mathf.Max(chestLever, height - chestLever)),
                new Vector3(torsoLimit, Mathf.Max(twistLimit, Mathf.Abs(gaze.y) * gazeShare), torsoLimit), dt);
            targets.UpperAngles = trunkReaction.Angle;

            Vector3 headTarget = lookEnabled ? gaze + Vector3.up * hipReaction.Angle.y
                : Vector3.Lerp(trunkReaction.Angle, Vector3.up * hipReaction.Angle.y, Mathf.Clamp01(headStability));
            headReaction.Step(headTarget, Vector3.zero, Vector3.zero, Mathf.Sqrt(gravity / HeadLever()), headLimit, dt);
            targets.HeadAngles = headReaction.Angle;

            Vector3 chestAngularAcceleration = solveRotation * ((trunkReaction.Velocity - chestSpinBefore) / dt);
            for (int side = 0; side < arms.Count; side++)
            {
                Arm arm = GetArm(side);
                if (arm == null)
                    continue;
                arm.PreviousSwing = arm.Swing.Angle;
                arm.PreviousFlexion = arm.Flexion;
                arm.PreviousManualHand = arm.ManualHand;
                arm.PreviousManualBlend = arm.ManualBlend;
                Vector3 shoulder = hasBodyPose ? arm.SolvedShoulder : PhysicsPoint(arm.Upper.Socket);
                Vector3 shoulderAcceleration = pelvisAcceleration + Vector3.Cross(angularAcceleration
                    + chestAngularAcceleration, shoulder - PhysicsPoint(waistPivot));
                Vector3 localArm = Quaternion.Euler(arm.Swing.Angle * Mathf.Rad2Deg) * Vector3.down * arm.CenterDistance;
                Vector3 inertialTorque = Vector3.Cross(localArm, inverse * (-shoulderAcceleration * arm.Mass));
                Leg associated = GetLeg(side);
                Vector3 counterMomentum = associated != null ? associated.Momentum : netMomentum / Mathf.Max(1, legCount);
                float frequency = Mathf.Sqrt(gravity / Mathf.Max(Epsilon, arm.CenterDistance));
                float inertia = Mathf.Max(Epsilon, arm.Inertia);
                float limit = Mathf.Max(0f, armSwingAngle) * Mathf.Deg2Rad;
                arm.Swing.Step(Vector3.zero, -counterMomentum / inertia, inertialTorque / inertia,
                    frequency, Vector3.one * limit, dt);
                float energy = 1f - Mathf.Cos(arm.Swing.Angle.magnitude) + arm.CenterDistance
                    * arm.Swing.Velocity.sqrMagnitude / (2f * gravity);
                float blend = 1f - Mathf.Exp(-frequency * dt);
                arm.Flexion = Mathf.Lerp(arm.Flexion, 1f - Mathf.Exp(-energy), blend);
                Vector3? manual = side == 0 ? leftHandTarget : side == 1 ? rightHandTarget : extraHandTargets[side - 2];
                if (manual.HasValue)
                {
                    if (arm.PreviousManualBlend <= Epsilon)
                        arm.PreviousManualHand = hasBodyPose ? arm.SolvedHand : PhysicsPoint(arm.Hand.Socket);
                    arm.ManualHand = manual.Value;
                    arm.ManualBlend = 1f;
                }
                else
                    arm.ManualBlend = Mathf.Lerp(arm.ManualBlend, 0f, blend);
            }
        }

        private float HipWidth()
        {
            Leg left = GetLeg(0);
            Leg right = GetLeg(1);
            return left != null && right != null
                ? Vector3.Distance(SolvePoint(left.Thigh.Socket), SolvePoint(right.Thigh.Socket)) : StandingBodyClearance;
        }

        private Vector3 HeadLimits()
        {
            CharacterJoint joint = player.Head != null ? player.Head.Joint : null;
            if (joint == null)
                return Vector3.zero;

            float twist = Mathf.Max(Mathf.Abs(joint.lowTwistLimit.limit), Mathf.Abs(joint.highTwistLimit.limit));
            return new Vector3(joint.swing1Limit.limit, twist, joint.swing2Limit.limit) * Mathf.Deg2Rad;
        }

        private float HeadLever()
        {
            return player.Head != null && parts.TryGetValue(player.Head, out Part head)
                ? Mathf.Max(Epsilon, Vector3.Distance(PhysicsPoint(head.BodyMassPoint), PhysicsPoint(head.Socket)))
                : Mathf.Max(Epsilon, StandingBodyClearance);
        }

        private Vector3 LookAngles(Vector3 hipForward, Vector3 limit)
        {
            if (!lookEnabled || lookDirection.sqrMagnitude < Epsilon || limit.x <= 0f || limit.y <= 0f)
                return Vector3.zero;

            Vector3 heading = Vector3.ProjectOnPlane(hipForward, gravityUp).normalized;
            Vector3 horizontal = Vector3.ProjectOnPlane(lookDirection, gravityUp);
            float yaw = horizontal.sqrMagnitude > Epsilon && heading.sqrMagnitude > Epsilon
                ? Vector3.SignedAngle(heading, horizontal, gravityUp) * Mathf.Deg2Rad : 0f;
            float pitch = -Mathf.Atan2(Vector3.Dot(lookDirection, gravityUp), horizontal.magnitude);
            CharacterJoint joint = player.Head.Joint;
            float yawRoom = (limit.y - Mathf.Abs(yaw)) / Mathf.Max(Epsilon, joint.highTwistLimit.contactDistance * Mathf.Deg2Rad);
            float pitchRoom = (limit.x - Mathf.Abs(pitch)) / Mathf.Max(Epsilon, joint.swing1Limit.contactDistance * Mathf.Deg2Rad);
            float acceptance = Mathf.SmoothStep(0f, 1f, Mathf.Min(yawRoom, pitchRoom));
            return new Vector3(pitch, yaw, 0f) * acceptance;
        }

        private float SpeedBlend(float speed)
        {
            float strideSpeed = Mathf.Sqrt(gravityMagnitude * Mathf.Max(Epsilon, StandingBodyClearance));
            return speed / Mathf.Max(Epsilon, speed + strideSpeed);
        }

        private float HipPhaseYaw(PoseTargets targets, Leg left, Leg right, float speedBlend)
        {
            if (left == null || right == null)
                return 0f;

            Vector3 forward = solveRotation * Vector3.forward;
            float leftLead = Vector3.Dot(targets.LeftSole - SolvePoint(left.Foot.Sole), forward);
            float rightLead = Vector3.Dot(targets.RightSole - SolvePoint(right.Foot.Sole), forward);
            float difference = leftLead - rightLead;
            float split = Mathf.Abs(difference);
            float straddle = Mathf.Max(0f, split - Mathf.Abs(leftLead + rightLead));
            float hipWidth = Vector3.Distance(SolvePoint(left.Thigh.Socket), SolvePoint(right.Thigh.Socket));
            // Unity 正偏航使右侧髋关节后移，俯视为顺时针。
            float amplitude = Mathf.SmoothStep(0f, 1f, Mathf.Min(split, 2f * straddle) / Mathf.Max(Epsilon, hipWidth));
            return Mathf.Sign(difference) * amplitude * speedBlend * Mathf.Max(0f, hipTwistAngle);
        }

        private void SolvePose(PoseTargets targets, Vector3 position, Quaternion rotation, PoseOutput poseOutput,
            float phase = 1f)
        {
            solvePosition = position;
            solveRotation = rotation;
            solveScale = body.lossyScale;
            output = poseOutput;
            solvePhase = phase;

            Leg left = GetLeg(0);
            Leg right = GetLeg(1);
            FootPose leftFoot = left != null
                ? GetFootPose(left, targets.LeftSole, targets.LeftRotation, 0f) : default;
            FootPose rightFoot = right != null
                ? GetFootPose(right, targets.RightSole, targets.RightRotation, 0f) : default;
            float speedBlend = SpeedBlend(targets.GroundRelativeVelocity.magnitude);
            Quaternion inverse = Quaternion.Inverse(solveRotation);
            Quaternion waistRotation = solveRotation * Quaternion.Euler(targets.UpperAngles * Mathf.Rad2Deg) * inverse;
            Vector3 headLimit = HeadLimits();
            Vector3 relativeHead = targets.HeadAngles - targets.UpperAngles;
            for (int axis = 0; axis < 3; axis++)
                relativeHead[axis] = Mathf.Clamp(relativeHead[axis], -headLimit[axis], headLimit[axis]);
            Quaternion headRotation = waistRotation * solveRotation * Quaternion.Euler(relativeHead * Mathf.Rad2Deg) * inverse;

            Vector3 hipCenter = SolvePoint(hipPivot) - solvePosition;
            Quaternion hipYaw = Quaternion.AngleAxis(targets.HipYaw, solveRotation * Vector3.up);
            Vector3 hipYawOffset = hipCenter - hipYaw * hipCenter;
            Leg plantedLeft = targets.LeftPlanted ? left : null;
            Leg plantedRight = targets.RightPlanted ? right : null;
            LimitBodyPose(plantedLeft, leftFoot, plantedRight, rightFoot,
                Vector3.zero, Quaternion.identity, ref hipYawOffset, ref hipYaw);
            Vector3 waistOrigin = SolvePoint(waistPivot);
            Vector3 waistTarget = PresentPoint(waistPivot, hipYawOffset, hipYaw);

            if (output == PoseOutput.Contacts)
            {
                physicsHipYaw = inverse * hipYaw * solveRotation;
                physicsHipOffset = inverse * hipYawOffset;
                AppliedPelvisOffset = hipYawOffset;
                AppliedLean = waistRotation;
                Vector3 neutralChest = SolvePoint(chestCenter);
                upperMoment = chestMass * (waistTarget + waistRotation * (neutralChest - waistOrigin) - neutralChest);
            }

            if (left != null)
                PoseLeg(left, leftFoot, hipYawOffset, hipYaw);
            if (right != null)
                PoseLeg(right, rightFoot, hipYawOffset, hipYaw);
            for (int side = 2; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                LegTarget target = ExtraTarget(side);
                if (leg != null && target.Valid)
                    PoseLeg(leg, GetFootPose(leg, target.Sole, target.Rotation, 0f), hipYawOffset, hipYaw);
            }

            if (output == PoseOutput.Render)
            {
                float upperWaist = waistPivot.y + (waistPivot.y - hipPivot.y);
                foreach (BodyVisual visual in bodyVisuals)
                {
                    if (visual.Transform != null)
                    {
                        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hipPivot.y, upperWaist, visual.BodyCenter.y));
                        Vector3 center = SolvePoint(visual.BodyCenter);
                        Vector3 hipCenterTarget = PresentPoint(visual.BodyCenter, hipYawOffset, hipYaw);
                        Vector3 chestCenterTarget = waistTarget + waistRotation * (center - waistOrigin);
                        Quaternion meshRotation = Quaternion.Slerp(hipYaw, waistRotation, blend);
                        Vector3 meshPosition = Vector3.Lerp(hipCenterTarget, chestCenterTarget, blend)
                            + meshRotation * (SolvePoint(visual.BodyPosition) - center);
                        visual.Transform.SetPositionAndRotation(meshPosition, meshRotation * solveRotation * visual.BodyRotation);
                    }
                }
            }

            foreach (Part part in activeParts)
            {
                if (part.Parent != bodyPart || HasLegTarget(part))
                    continue;

                Vector3 pivot = SolvePoint(part.Socket);
                Vector3 target = waistTarget + waistRotation * (pivot - waistOrigin);
                if (part.Limb is ArmLimb arm && arm.Segment == LimbSegment.Upper)
                {
                    Arm chain = ArmWithShoulder(part);
                    if (chain != null)
                        PoseArm(chain, target, waistRotation, speedBlend);
                    else
                        PoseBranch(part, pivot, target, waistRotation);
                }
                else if (part.Limb is LegLimb)
                {
                    if (output != PoseOutput.Contacts)
                    {
                        Vector3 socket = PresentPoint(part.Socket, hipYawOffset, hipYaw);
                        PoseBranch(part, pivot, socket, hipYaw);
                    }
                }
                else if (part.Limb is HeadLimb)
                    PoseBranch(part, pivot, target, headRotation);
                else
                    PoseBranch(part, pivot, target, waistRotation);
            }

            if (output == PoseOutput.Contacts)
                UpperCenterOfMassOffset = upperMoment / Mathf.Max(Epsilon, connectedMass);
        }

        private void CapturePivotPoints()
        {
            Vector3 hips = Vector3.zero;
            Vector3 shoulders = Vector3.zero;
            int hipCount = 0;
            int shoulderCount = 0;
            foreach (Part part in activeParts)
            {
                if (part.Parent != bodyPart)
                    continue;
                if (part.Limb is LegLimb leg && leg.Segment == LimbSegment.Upper)
                {
                    hips += part.Socket;
                    hipCount++;
                }
                else if (part.Limb is ArmLimb arm && arm.Segment == LimbSegment.Upper)
                {
                    shoulders += part.Socket;
                    shoulderCount++;
                }
            }

            hipPivot = hipCount > 0 ? hips / hipCount : Vector3.zero;
            hipPivot.x = 0f;
            Vector3 shoulderCenter = shoulderCount > 0 ? shoulders / shoulderCount : hipPivot;
            shoulderCenter.x = 0f;
            waistPivot = Vector3.Lerp(hipPivot, shoulderCenter, 0.38f);
        }

        private void CaptureChestMass()
        {
            connectedMass = bodyMass;
            foreach (Part part in activeParts)
                connectedMass += part.Limb.Body.mass;

            float totalVolume = 0f;
            float chestVolume = 0f;
            Vector3 chestMoment = Vector3.zero;
            foreach (BodyVisual visual in bodyVisuals)
            {
                totalVolume += visual.Volume;
                float top = visual.BodyCenter.y + visual.HalfHeight;
                float bottom = Mathf.Max(waistPivot.y, visual.BodyCenter.y - visual.HalfHeight);
                float upperHeight = Mathf.Max(0f, top - bottom);
                float upperVolume = visual.Volume * upperHeight / Mathf.Max(Epsilon, 2f * visual.HalfHeight);
                Vector3 center = new Vector3(visual.BodyCenter.x, (top + bottom) * 0.5f, visual.BodyCenter.z);
                chestMoment += center * upperVolume;
                chestVolume += upperVolume;
            }
            chestCenter = chestVolume > Epsilon ? chestMoment / chestVolume : waistPivot;
            chestMass = bodyMass * chestVolume / Mathf.Max(Epsilon, totalVolume);
        }

        private void CaptureArms()
        {
            arms.Clear();
            arms.Add(null);
            arms.Add(null);
            extraHandTargets.Clear();
            foreach (Part hand in activeParts)
            {
                if (!(hand.Limb is HandLimb)
                    || !parts.TryGetValue(hand.Parent, out Part lower)
                    || !parts.TryGetValue(lower.Parent, out Part upper)
                    || !(lower.Limb is ArmLimb forearm) || forearm.Segment != LimbSegment.Lower
                    || !(upper.Limb is ArmLimb shoulder) || shoulder.Segment != LimbSegment.Upper
                    || upper.Parent != bodyPart)
                    continue;

                Vector3 scale = body.lossyScale;
                Vector3 upperDirection = Vector3.Scale(lower.Socket - upper.Socket, scale);
                Vector3 lowerDirection = Vector3.Scale(hand.Socket - lower.Socket, scale);
                float upperLength = upperDirection.magnitude;
                float lowerLength = lowerDirection.magnitude;
                if (upperLength < Epsilon || lowerLength < Epsilon)
                    continue;

                float upperMass = upper.Limb.Body.mass;
                float lowerMass = lower.Limb.Body.mass;
                float handMass = hand.Limb.Body.mass;
                float mass = upperMass + lowerMass + handMass;
                float wristDistance = upperLength + lowerLength;
                int side = upper.Socket.x < 0f ? 0 : 1;
                var chain = new Arm
                {
                    Upper = upper, Lower = lower, Hand = hand,
                    UpperDirection = upperDirection, LowerDirection = lowerDirection,
                    HandFrame = CaptureHandFrame(hand), InwardSign = side == 0 ? 1f : -1f,
                    UpperLength = upperLength, LowerLength = lowerLength, Mass = mass,
                    CenterDistance = (upperMass * upperLength * 0.5f + lowerMass * (upperLength + lowerLength * 0.5f)
                        + handMass * wristDistance) / mass,
                    Inertia = ChainInertia(upperLength, lowerLength, upperMass, lowerMass, handMass)
                };
                if (arms[side] == null)
                    arms[side] = chain;
                else
                {
                    arms.Add(chain);
                    extraHandTargets.Add(null);
                }
            }
        }

        private Quaternion CaptureHandFrame(Part hand)
        {
            Vector3 fingers = hand.Rotation * hand.Limb.Joint.axis;
            Vector3 palm = Vector3.forward;
            foreach (BoxCollider shape in hand.Limb.GetComponentsInChildren<BoxCollider>(true))
            {
                if (shape.GetComponentInParent<Limb>() != hand.Limb)
                    continue;

                Vector3 size = Vector3.Scale(shape.size, shape.transform.lossyScale);
                Vector3 thinAxis = size.x <= size.y && size.x <= size.z ? Vector3.right
                    : size.y <= size.z ? Vector3.up : Vector3.forward;
                palm = Quaternion.Inverse(body.rotation) * shape.transform.TransformDirection(thinAxis);
                if (Vector3.Dot(palm, Vector3.forward) < 0f)
                    palm = -palm;
                break;
            }
            return Quaternion.LookRotation(fingers, palm);
        }

        private void PoseArm(Arm arm, Vector3 shoulder, Quaternion torsoRotation, float speedBlend)
        {
            Quaternion frame = torsoRotation * solveRotation;
            Vector3 lateral = frame * Vector3.right;
            Vector3 angle = Vector3.Lerp(arm.PreviousSwing, arm.Swing.Angle, solvePhase);
            float flexion = Mathf.Lerp(arm.PreviousFlexion, arm.Flexion, solvePhase);
            float flex = Mathf.Lerp(armRestFlexion, armMaximumFlexion, flexion);
            float distance = ExtendedLength(arm.UpperLength, arm.LowerLength, flex);
            Vector3 bindDirection = Vector3.ProjectOnPlane(arm.UpperDirection, Vector3.forward).normalized;
            if (bindDirection == Vector3.zero)
                bindDirection = Vector3.down;
            float spread = Mathf.Clamp01(armRestSpread) / (1f + speedBlend);
            Vector3 restDown = Vector3.Slerp(Vector3.down, bindDirection, spread);
            angle.x -= flexion * Mathf.Max(0f, armForwardBias) * Mathf.Deg2Rad;
            Vector3 restWrist = shoulder + frame * (Quaternion.Euler(angle * Mathf.Rad2Deg) * restDown) * distance;
            float manual = Mathf.Lerp(arm.PreviousManualBlend, arm.ManualBlend, solvePhase);
            Vector3 target = Vector3.Lerp(restWrist, Vector3.Lerp(arm.PreviousManualHand, arm.ManualHand, solvePhase), manual);
            Vector3 toWrist = target - shoulder;
            Vector3 direction = toWrist.sqrMagnitude > Epsilon * Epsilon ? toWrist.normalized : frame * restDown;
            distance = Mathf.Clamp(toWrist.magnitude, Mathf.Abs(arm.UpperLength - arm.LowerLength) + Epsilon,
                arm.UpperLength + arm.LowerLength - Epsilon);
            float along = (arm.UpperLength * arm.UpperLength - arm.LowerLength * arm.LowerLength + distance * distance)
                / (2f * distance);
            float bend = Mathf.Sqrt(Mathf.Max(0f, arm.UpperLength * arm.UpperLength - along * along));
            Vector3 inward = lateral * arm.InwardSign;
            Vector3 elbowPole = Vector3.ProjectOnPlane(Vector3.Lerp(frame * Vector3.back, -inward, manual), direction);
            if (elbowPole.sqrMagnitude < Epsilon * Epsilon)
                elbowPole = Vector3.Cross(direction, lateral);
            if (elbowPole.sqrMagnitude < Epsilon * Epsilon)
                elbowPole = Vector3.Cross(direction, frame * Vector3.up);
            Vector3 elbow = shoulder + direction * along + elbowPole.normalized * bend;
            Vector3 wrist = shoulder + direction * distance;
            if (output == PoseOutput.Contacts)
            {
                arm.SolvedShoulder = shoulder;
                arm.SolvedHand = wrist;
                arm.RestHand = restWrist;
            }
            PoseSegment(arm.Upper, shoulder, elbow, arm.UpperDirection, frame);
            PoseSegment(arm.Lower, elbow, wrist, arm.LowerDirection, frame);

            // 指尖轴延续前臂，掌面以身体内侧为零位。
            Vector3 finger = wrist - elbow;
            Vector3 palm = Vector3.ProjectOnPlane(inward, finger);
            if (palm.sqrMagnitude < Epsilon * Epsilon)
                palm = Vector3.ProjectOnPlane(frame * Vector3.up, finger);
            Quaternion handFrame = Quaternion.LookRotation(finger, palm);
            SetAtAnchor(arm.Hand, wrist, handFrame * Quaternion.Inverse(arm.HandFrame) * arm.Hand.Rotation);
        }

        private void LateUpdate()
        {
            if (!hasBodyPose || physicsBody == null || player == null || player.IsRagdoll)
                return;

            // 在同一渲染时刻由盆骨重解所有锚点。双脚使用那一时刻的世界触点。
            float phase = physicsBody.interpolation == RigidbodyInterpolation.Interpolate
                ? Mathf.Clamp01((float)(Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime) : 1f;
            SolvePose(PoseTargets.Blend(previousPose, currentPose, phase), body.position, body.rotation, PoseOutput.Render, phase);
        }

        internal void SeedRagdoll()
        {
            if (hasBodyPose && physicsBody != null)
                SolvePose(currentPose, physicsBody.position, physicsBody.rotation, PoseOutput.RagdollSeed);
        }

        public void ResetBodyPresentation()
        {
            hasBodyPose = false;
            hipReaction = default;
            trunkReaction = default;
            headReaction = default;
            physicsHipYaw = Quaternion.identity;
            physicsHipOffset = Vector3.zero;
            UpperCenterOfMassOffset = Vector3.zero;
            foreach (Arm arm in arms)
            {
                if (arm == null)
                    continue;
                arm.Swing = default;
                arm.PreviousSwing = Vector3.zero;
                arm.Flexion = 0f;
                arm.PreviousFlexion = 0f;
                arm.ManualBlend = 0f;
                arm.PreviousManualBlend = 0f;
            }
            AppliedPelvisOffset = Vector3.zero;
            AppliedLean = Quaternion.identity;
            foreach (Leg leg in legs)
            {
                if (leg != null)
                    leg.HasSolvedPose = false;
            }
            foreach (Part part in activeParts)
                RestorePartInterpolation(part);
            foreach (BodyVisual visual in bodyVisuals)
            {
                if (visual.Transform != null)
                    visual.Transform.SetLocalPositionAndRotation(visual.LocalPosition, visual.LocalRotation);
            }
        }

        public void RestoreAssembly(Vector3 bodyPosition, Quaternion bodyRotation)
        {
            if (body == null || player == null || player.IsRagdoll)
                return;

            ResetBodyPresentation();
            Vector3 scale = body.lossyScale;
            foreach (Limb limb in player.Limbs)
            {
                if (!player.IsConnected(limb) || !parts.TryGetValue(limb, out Part part)
                    || part.Parent != limb.ConnectedLimb || !limb.Body.isKinematic)
                    continue;

                Vector3 position = bodyPosition + bodyRotation * Vector3.Scale(part.Position, scale);
                Quaternion rotation = bodyRotation * part.Rotation;
                limb.Body.position = position;
                limb.Body.rotation = rotation;
                limb.transform.SetPositionAndRotation(position, rotation);
            }
        }

        private void OnDisable()
        {
            ResetBodyPresentation();
        }

        private Part CapturePart(Limb limb)
        {
            Transform node = limb.transform;
            CharacterJoint joint = limb.Joint;
            Limb parent = limb.ConnectedLimb;
            Vector3 anchor = node.TransformPoint(joint.anchor);
            Vector3 socket = joint.connectedBody != null && joint.connectedBody == parent.Body
                ? parent.transform.TransformPoint(joint.connectedAnchor)
                : anchor;
            var part = new Part
            {
                Limb = limb,
                Parent = parent,
                Position = body.InverseTransformPoint(node.position),
                Rotation = Quaternion.Inverse(body.rotation) * node.rotation,
                Socket = body.InverseTransformPoint(socket),
                BodyMassPoint = body.InverseTransformPoint(limb.Body.worldCenterOfMass),
                MassPointOffset = Quaternion.Inverse(node.rotation) * (limb.Body.worldCenterOfMass - node.position),
                AnchorOffset = Quaternion.Inverse(node.rotation) * (anchor - node.position),
                Interpolation = limb.Body.interpolation
            };
            if (limb is FootLimb)
                MeasureFoot(limb, part.Socket, out part.Sole, out part.Toe);
            return part;
        }

        private Leg CaptureLeg(Part thigh, Part shin, Part foot)
        {
            Vector3 hip = body.TransformPoint(thigh.Socket);
            Vector3 knee = body.TransformPoint(shin.Socket);
            Vector3 ankle = body.TransformPoint(foot.Socket);
            Vector3 sole = body.TransformPoint(foot.Sole);
            Vector3 soleOffset = sole - ankle;
            float thighLength = Vector3.Distance(hip, knee);
            float shinLength = Vector3.Distance(knee, ankle);
            if (thighLength < Epsilon || shinLength < Epsilon)
                return null;

            Quaternion bodyInverse = Quaternion.Inverse(body.rotation);
            float ankleDistance = thighLength + shinLength;
            return new Leg
            {
                Thigh = thigh,
                Shin = shin,
                Foot = foot,
                ThighDirection = bodyInverse * (knee - hip),
                ShinDirection = bodyInverse * (ankle - knee),
                KneeBend = bodyInverse * Vector3.ProjectOnPlane(knee - hip, ankle - hip),
                SoleFromAnkle = Quaternion.Inverse(body.rotation * foot.Rotation) * soleOffset,
                ToeFromSole = bodyInverse * (body.TransformPoint(foot.Toe) - sole),
                ThighLength = thighLength,
                ShinLength = shinLength,
                Reach = ankleDistance + Mathf.Abs(Vector3.Dot(soleOffset, body.up)),
                AngularMass = ChainInertia(thighLength, shinLength,
                    thigh.Limb.Body.mass, shin.Limb.Body.mass, foot.Limb.Body.mass) / (ankleDistance * ankleDistance)
            };
        }

        private void MeasureFoot(Limb foot, Vector3 fallback, out Vector3 sole, out Vector3 toe)
        {
            Bounds bounds = default;
            var points = new List<Vector3>();
            foreach (Renderer renderer in foot.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.GetComponentInParent<Limb>() != foot)
                    continue;

                Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh != null && mesh.isReadable)
                {
                    foreach (Vector3 vertex in mesh.vertices)
                        AddSolePoint(renderer.transform.TransformPoint(vertex), points, ref bounds);
                }
                else
                {
                    AddSoleBounds(renderer.localBounds, renderer.transform, points, ref bounds);
                }
            }
            if (points.Count == 0)
            {
                foreach (BoxCollider collider in foot.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (collider.GetComponentInParent<Limb>() == foot)
                        AddSoleBounds(new Bounds(collider.center, collider.size), collider.transform, points, ref bounds);
                }
            }
            if (points.Count == 0)
            {
                sole = toe = fallback;
                return;
            }

            sole = bounds.center;
            sole.y = bounds.min.y;
            toe = sole;
            toe.z = bounds.min.z;
            // Take the leading edge of the lower sole band in the character's bind frame.
            // Its projection onto the supporting plane is the pivot for heel lift.
            float soleBandTop = sole.y + Mathf.Max(Epsilon, bounds.size.y * 0.08f);
            foreach (Vector3 point in points)
            {
                if (point.y <= soleBandTop)
                    toe.z = Mathf.Max(toe.z, point.z);
            }
        }

        private void AddSoleBounds(Bounds source, Transform node, List<Vector3> points, ref Bounds bounds)
        {
            Vector3 min = source.min;
            Vector3 max = source.max;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = new Vector3((i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                AddSolePoint(node.TransformPoint(point), points, ref bounds);
            }
        }

        private void AddSolePoint(Vector3 world, List<Vector3> points, ref Bounds bounds)
        {
            Vector3 point = body.InverseTransformPoint(world);
            if (points.Count == 0)
                bounds = new Bounds(point, Vector3.zero);
            else
                bounds.Encapsulate(point);
            points.Add(point);
        }

        private void CaptureBodyVisuals()
        {
            bodyVisuals.Clear();
            if (body == null)
                return;

            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                Transform node = renderer.transform;
                if (node == body || node.GetComponentInParent<Limb>(true) != bodyPart
                    || node.GetComponentInChildren<Collider>(true) != null
                    || node.GetComponentInChildren<Rigidbody>(true) != null)
                    continue;

                bool alreadyCovered = false;
                foreach (BodyVisual visual in bodyVisuals)
                {
                    if (node == visual.Transform || node.IsChildOf(visual.Transform))
                    {
                        alreadyCovered = true;
                        break;
                    }
                }
                if (!alreadyCovered)
                {
                    Vector3 bounds = renderer.localBounds.extents;
                    Vector3 axisX = body.InverseTransformVector(node.TransformVector(Vector3.right * bounds.x));
                    Vector3 axisY = body.InverseTransformVector(node.TransformVector(Vector3.up * bounds.y));
                    Vector3 axisZ = body.InverseTransformVector(node.TransformVector(Vector3.forward * bounds.z));
                    bodyVisuals.Add(new BodyVisual
                    {
                        Transform = node,
                        LocalPosition = node.localPosition,
                        LocalRotation = node.localRotation,
                        BodyPosition = body.InverseTransformPoint(node.position),
                        BodyCenter = body.InverseTransformPoint(node.TransformPoint(renderer.localBounds.center)),
                        BodyRotation = Quaternion.Inverse(body.rotation) * node.rotation,
                        HalfHeight = Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
                        Volume = Mathf.Abs(Vector3.Dot(axisX, Vector3.Cross(axisY, axisZ)))
                    });
                }
            }
        }

        private Leg GetLeg(int side)
        {
            if (body == null || side < 0 || side >= legs.Count)
                return null;

            Leg leg = legs[side];
            return leg != null && IsStillConnected(leg.Thigh)
                && IsStillConnected(leg.Shin) && IsStillConnected(leg.Foot) ? leg : null;
        }

        private Arm GetArm(int side)
        {
            if (body == null || side < 0 || side >= arms.Count)
                return null;

            Arm arm = arms[side];
            return arm != null && IsStillConnected(arm.Upper)
                && IsStillConnected(arm.Lower) && IsStillConnected(arm.Hand) ? arm : null;
        }

        private Arm ArmWithShoulder(Part part)
        {
            for (int side = 0; side < arms.Count; side++)
            {
                Arm arm = GetArm(side);
                if (arm != null && arm.Upper == part)
                    return arm;
            }
            return null;
        }

        private LegTarget ExtraTarget(int side)
        {
            int index = side - 2;
            return output == PoseOutput.Render
                ? LegTarget.Blend(previousExtra[index], currentExtra[index], solvePhase) : currentExtra[index];
        }

        private bool HasLegTarget(Part part)
        {
            for (int side = 0; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                if (leg != null && leg.Thigh == part)
                    return side < 2 || ExtraTarget(side).Valid;
            }
            return false;
        }

        private static bool IsStillConnected(Part part)
        {
            return part.Limb != null && part.Limb.isActiveAndEnabled && part.Limb.ConnectedLimb == part.Parent;
        }

        private Vector3 PhysicsPoint(Vector3 point) =>
            physicsBody.position + physicsBody.rotation * Vector3.Scale(point, body.lossyScale);

        private Vector3 PhysicsHipPoint(Leg leg) =>
            physicsBody.position + physicsBody.rotation
                * (physicsHipOffset + physicsHipYaw * Vector3.Scale(leg.Thigh.Socket, body.lossyScale));

        internal Vector3 HipDisplacement(int side)
        {
            Leg leg = GetLeg(side);
            return leg != null ? PhysicsHipPoint(leg) - PhysicsPoint(leg.Thigh.Socket) : Vector3.zero;
        }

        private Vector3 SolvePoint(Vector3 point) => solvePosition + solveRotation * Vector3.Scale(point, solveScale);

        private Vector3 PresentPoint(Vector3 point, Vector3 offset, Quaternion lean) =>
            solvePosition + offset + lean * (solveRotation * Vector3.Scale(point, solveScale));

        private static FootPose GetFootPose(Leg leg, Vector3 sole, Quaternion rotation, float minimumKneeFlexion)
        {
            Quaternion footRotation = rotation * leg.Foot.Rotation;
            return new FootPose
            {
                Ankle = sole - footRotation * leg.SoleFromAnkle,
                Rotation = footRotation,
                MaximumDistance = MaximumAnkleDistance(leg, minimumKneeFlexion)
            };
        }

        private static float ChainInertia(float upperLength, float lowerLength,
            float upperMass, float lowerMass, float distalMass)
        {
            float reach = upperLength + lowerLength;
            return upperMass * upperLength * upperLength / 3f + lowerMass
                * (upperLength * upperLength + upperLength * lowerLength + lowerLength * lowerLength / 3f)
                + distalMass * reach * reach;
        }

        private static float MaximumAnkleDistance(Leg leg, float minimumKneeFlexion) =>
            ExtendedLength(leg.ThighLength, leg.ShinLength, minimumKneeFlexion);

        private static float ExtendedLength(float upperLength, float lowerLength, float flexion)
        {
            float minimumDistance = Mathf.Max(Epsilon, Mathf.Abs(upperLength - lowerLength));
            float cosine = Mathf.Cos(Mathf.Clamp(flexion, 0f, 180f) * Mathf.Deg2Rad);
            return Mathf.Sqrt(Mathf.Max(minimumDistance * minimumDistance,
                upperLength * upperLength + lowerLength * lowerLength + 2f * upperLength * lowerLength * cosine));
        }

        private static bool Fits(Leg leg, Vector3 hip, FootPose foot, float tolerance)
        {
            float distance = Vector3.Distance(hip, foot.Ankle);
            return distance <= foot.MaximumDistance + tolerance
                && distance >= Mathf.Abs(leg.ThighLength - leg.ShinLength) - tolerance;
        }

        private bool FeetFit(Leg left, FootPose leftFoot, Leg right, FootPose rightFoot, Vector3 offset, Quaternion lean)
        {
            if (left != null && !Fits(left, PresentPoint(left.Thigh.Socket, offset, lean), leftFoot, Epsilon)
                || right != null && !Fits(right, PresentPoint(right.Thigh.Socket, offset, lean), rightFoot, Epsilon))
                return false;

            for (int side = 2; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                LegTarget target = ExtraTarget(side);
                if (leg != null && target.Valid && target.Planted && !Fits(leg,
                    PresentPoint(leg.Thigh.Socket, offset, lean), GetFootPose(leg, target.Sole, target.Rotation, 0f), Epsilon))
                    return false;
            }
            return true;
        }

        private void LimitBodyPose(Leg left, FootPose leftFoot, Leg right, FootPose rightFoot,
            Vector3 baseOffset, Quaternion baseRotation, ref Vector3 offset, ref Quaternion lean)
        {
            if (FeetFit(left, leftFoot, right, rightFoot, offset, lean))
                return;

            // A cosmetic shift must not pull a foot away from an otherwise reachable target.
            float lower = 0f;
            float upper = 1f;
            for (int i = 0; i < 8; i++)
            {
                float middle = (lower + upper) * 0.5f;
                if (FeetFit(left, leftFoot, right, rightFoot,
                    Vector3.Lerp(baseOffset, offset, middle), Quaternion.Slerp(baseRotation, lean, middle)))
                    lower = middle;
                else
                    upper = middle;
            }
            offset = Vector3.Lerp(baseOffset, offset, lower);
            lean = Quaternion.Slerp(baseRotation, lean, lower);
        }

        private void PoseLeg(Leg leg, FootPose foot, Vector3 offset, Quaternion lean)
        {
            Vector3 hip = PresentPoint(leg.Thigh.Socket, offset, lean);
            Quaternion frame = lean * solveRotation;
            ResolveLeg(leg, foot, hip, frame, out Vector3 knee, out Vector3 ankle);
            if (output == PoseOutput.Contacts)
            {
                leg.SolvedHip = hip;
                leg.SolvedSole = ankle + foot.Rotation * leg.SoleFromAnkle;
                leg.HasSolvedPose = true;
                return;
            }
            PoseSegment(leg.Thigh, hip, knee, leg.ThighDirection, frame);
            PoseSegment(leg.Shin, knee, ankle, leg.ShinDirection, frame);
            SetAtAnchor(leg.Foot, ankle, foot.Rotation);
        }

        private static void ResolveLeg(Leg leg, FootPose foot, Vector3 hip, Quaternion frame,
            out Vector3 knee, out Vector3 ankle)
        {
            Vector3 delta = foot.Ankle - hip;
            float length = delta.magnitude;
            Vector3 axis = length > Epsilon ? delta / length : -(frame * Vector3.up);
            float distance = Mathf.Clamp(length, Mathf.Max(Epsilon, Mathf.Abs(leg.ThighLength - leg.ShinLength)),
                foot.MaximumDistance);
            ankle = hip + distance * axis;
            float along = (leg.ThighLength * leg.ThighLength - leg.ShinLength * leg.ShinLength + distance * distance)
                / (2f * distance);
            float perpendicular = Mathf.Sqrt(Mathf.Max(0f, leg.ThighLength * leg.ThighLength - along * along));
            knee = hip + along * axis + KneeOffset(frame, leg.KneeBend, axis, perpendicular);
        }

        private static Vector3 KneeOffset(Quaternion frame, Vector3 restBend, Vector3 axis, float distance)
        {
            Vector3 reference = frame * restBend;
            Vector3 forward = Vector3.ProjectOnPlane(frame * Vector3.forward, axis);
            if (forward.sqrMagnitude < Epsilon * Epsilon)
                forward = Vector3.ProjectOnPlane(frame * Vector3.up, axis);
            forward.Normalize();

            // Keep the authored lateral shift and spend extra flexion in the bend direction.
            Vector3 lateral = Vector3.Cross(axis, forward);
            float sideways = Mathf.Clamp(Vector3.Dot(reference, lateral), -distance, distance);
            float forwardDistance = Mathf.Sqrt(Mathf.Max(0f, distance * distance - sideways * sideways));
            if (Vector3.Dot(reference, forward) < -Epsilon)
                forwardDistance = -forwardDistance;
            return sideways * lateral + forwardDistance * forward;
        }

        private void PoseSegment(Part part, Vector3 start, Vector3 end, Vector3 direction, Quaternion frame)
        {
            Quaternion rotation = Quaternion.FromToRotation(frame * direction, end - start) * frame * part.Rotation;
            SetAtAnchor(part, start, rotation);
        }

        private bool SetAtAnchor(Part part, Vector3 anchor, Quaternion rotation) =>
            MovePart(part, anchor - rotation * part.AnchorOffset, rotation);

        private bool MovePart(Part part, Vector3 position, Quaternion rotation)
        {
            if (part.Limb == null || !part.Limb.isActiveAndEnabled || !part.Limb.Body.isKinematic)
                return false;

            Rigidbody limbBody = part.Limb.Body;
            if (output == PoseOutput.Contacts)
            {
                Vector3 center = position + rotation * part.MassPointOffset;
                upperMoment += limbBody.mass * (center - SolvePoint(part.BodyMassPoint));
                return true;
            }
            if (limbBody.interpolation != RigidbodyInterpolation.None)
                limbBody.interpolation = RigidbodyInterpolation.None;
            if (output == PoseOutput.RagdollSeed)
            {
                limbBody.position = position;
                limbBody.rotation = rotation;
            }
            part.Limb.transform.SetPositionAndRotation(position, rotation);
            return true;
        }

        private static void RestorePartInterpolation(Part part)
        {
            if (part.Limb != null && part.Limb.Body.interpolation != part.Interpolation)
                part.Limb.Body.interpolation = part.Interpolation;
        }

        private void PoseBranch(Part part, Vector3 pivot, Vector3 target, Quaternion delta)
        {
            if (!MovePart(part, target + delta * (SolvePoint(part.Position) - pivot),
                delta * solveRotation * part.Rotation))
                return;

            foreach (Part child in activeParts)
            {
                if (child.Parent == part.Limb)
                    PoseBranch(child, pivot, target, delta);
            }
        }
    }
}
