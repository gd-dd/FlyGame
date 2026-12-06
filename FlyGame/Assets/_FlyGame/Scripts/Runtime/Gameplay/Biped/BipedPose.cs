using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/双足姿态")]
    public sealed class BipedPose : MonoBehaviour
    {
        private const float Epsilon = 0.0001f;
        private const int GazeJointCount = 3;

        [SerializeField, InspectorName("摆臂幅度（度）")]
        [Tooltip("反冲摆臂相对自然悬垂方向的最大角度。填 0 可关闭摆臂反冲。")]
        private float armSwingAngle = 45f;

        [SerializeField, InspectorName("胯部摆转幅度（度）")]
        [Tooltip("相对盆骨物理朝向，左右各自可达到的送髋角度。双脚前后分开且地速足够时接近这个值；支撑腿长限制实际行程。")]
        private float hipTwistAngle = 20f;

        [SerializeField, InspectorName("腰部反扭上限（度）")]
        [Tooltip("限制腰部抵消腿部动量、支撑力矩和骨骼送髋时的反扭。")]
        private float waistCounterTwistAngle = 11f;

        [SerializeField, InspectorName("腰部前弯上限（度）")]
        [Tooltip("限制实际地速与盆骨加速度产生的躯干倾斜。镜头注视的俯仰另按头颈与腰腹的行程分配。")]
        private float waistForwardBend = 12f;

        [SerializeField, InspectorName("摆臂中心前移上限（度）")]
        [Tooltip("限制反冲产生的手臂中心前移。屈肘位移按实际臂长求解。")]
        private float armForwardBias = 10f;

        [SerializeField, InspectorName("自然手臂外展比例")]
        [Tooltip("自然悬垂时保留多少模型 A 姿态的外展。摆臂时由肩部惯性和躯干间距约束。")]
        private float armRestSpread = 0.24f;

        [SerializeField, InspectorName("头部方向稳定比例")]
        [Tooltip("关闭镜头注视时，0 表示跟随躯干，1 表示尽量保持物理盆骨的水平朝向和重力上方向。")]
        private float headStability = 0.76f;

        [SerializeField, Min(0f), InspectorName("水平注视单节转角（度）")]
        [Tooltip("侧看时腹部、胸腔和颈头均分转角。三倍此值为整条注视链的总行程。")]
        private float gazeJointLimit = 30f;

        [SerializeField, Min(0f), InspectorName("头颈注视俯仰上限（度）")]
        [Tooltip("抬头或低头先使用头颈的这段行程，超出的俯仰由腹部和胸腔平分。")]
        private float gazeHeadPitchLimit = 60f;

        private float HeadPitchTravel => Mathf.Clamp(gazeHeadPitchLimit, 0f, 90f);

        [SerializeField, InspectorName("静止屈肘角（度）")]
        [Tooltip("手臂自然悬垂时的屈肘角。0 表示上下臂伸直。")]
        private float armRestFlexion = 12f;

        [SerializeField, InspectorName("屈肘向内角（度）")]
        [Tooltip("自然屈肘时，前臂从胸架正前方朝身前中线收拢的角度。躯干避让可调整实际方向。")]
        private float elbowInwardAngle = 15f;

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
            public Vector3 SolvedMassPoint;
            public RigidbodyInterpolation Interpolation;
        }

        private sealed class Leg
        {
            public Part Thigh;
            public Part Shin;
            public Part Foot;
            public Quaternion ThighBindFrame;
            public Quaternion ShinBindFrame;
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
            public Vector3 BindDirection;
            public Quaternion UpperFrame;
            public Quaternion LowerFrame;
            public Quaternion HandFrame;
            public float Side;
            public float MinimumReach;
            public ArmShell UpperShell;
            public ArmShell LowerShell;
            public ArmShell HandShell;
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
            public Vector3 SolvedForearm;
            public Quaternion SolvedFrame;
            public Vector3 RestHand;
        }

        private struct ArmShell
        {
            public float Start;
            public float End;
            public float Radius;
        }

        private sealed class ArmObstacle
        {
            public Transform Bone;
            public Vector3 Offset;
            public Quaternion Orientation;
            public Vector3 Extents;
            public bool Visual;
            public Vector3 Center;
            public Quaternion Inverse;
            public Vector3 ContactCenter;
            public Quaternion ContactInverse;
        }

        private struct ArmSolution
        {
            public Vector3 Elbow;
            public Vector3 Wrist;
            public Vector3 Hinge;
        }

        private readonly List<ArmObstacle> armObstacles = new List<ArmObstacle>();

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
            public Vector3 MeshExtents;
            public float HalfHeight;
            public float Volume;
        }

        private struct TorsoBone
        {
            internal Transform Transform;
            internal Vector3 BodyPosition;
            internal Quaternion BodyRotation;
            internal Vector3 RestPosition;
            internal Quaternion RestRotation;
            internal Vector3 VolumeMoment;
            internal float Volume;

            internal TorsoBone(Transform bone, Transform root)
            {
                Transform = bone;
                BodyPosition = root.InverseTransformPoint(bone.position);
                BodyRotation = Quaternion.Inverse(root.rotation) * bone.rotation;
                RestPosition = bone.localPosition;
                RestRotation = bone.localRotation;
                VolumeMoment = Vector3.zero;
                Volume = 0f;
            }

            internal void Restore()
            {
                if (Transform != null)
                    Transform.SetLocalPositionAndRotation(RestPosition, RestRotation);
            }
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
            public GazePose Gaze;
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
                    Gaze = GazePose.Blend(previous.Gaze, current.Gaze, phase),
                    LeftPlanted = phase < 0.5f ? previous.LeftPlanted : current.LeftPlanted,
                    RightPlanted = phase < 0.5f ? previous.RightPlanted : current.RightPlanted
                };
            }
        }

        private struct GazePose
        {
            public Quaternion Abdomen;
            public Quaternion Chest;
            public Quaternion HeadWorld;
            public float Weight;

            public static GazePose Neutral => new GazePose
            {
                Abdomen = Quaternion.identity, Chest = Quaternion.identity, HeadWorld = Quaternion.identity
            };

            public static GazePose Blend(GazePose previous, GazePose current, float phase) => new GazePose
            {
                Abdomen = Quaternion.Slerp(previous.Abdomen, current.Abdomen, phase),
                Chest = Quaternion.Slerp(previous.Chest, current.Chest, phase),
                HeadWorld = Quaternion.Slerp(previous.HeadWorld, current.HeadWorld, phase),
                Weight = Mathf.Lerp(previous.Weight, current.Weight, phase)
            };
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
        private TorsoBone pelvisBone;
        private TorsoBone abdomenBone;
        private TorsoBone chestBone;
        private TorsoBone neckBone;
        private bool usesTorsoBones;
        private Quaternion physicsHipYaw = Quaternion.identity;
        private Vector3 physicsHipOffset;
        private bool hasBodyPose;
        private PoseTargets previousPose;
        private PoseTargets currentPose;
        private AngularMotion hipReaction;
        private AngularMotion trunkReaction;
        private AngularMotion headReaction;
        private GazePose gazePose = GazePose.Neutral;
        private Vector3 priorPelvisAngularVelocity;
        private Vector3 gravityUp = Vector3.up;
        private float gravityMagnitude = 9.81f;
        private Vector3 pelvisAcceleration;
        private Vector3 lookDirection;
        private bool lookEnabled;
        private Vector3? leftHandTarget;
        private Vector3? rightHandTarget;
        private float bodyMass;
        private Vector3 bodyMassCenter;
        private float chestMass;
        private Vector3 chestCenter;
        private float torsoVolume;
        private Vector3 massMoment;
        private float solvePhase;
        private Vector3 solvePosition;
        private Quaternion solveRotation;
        private Vector3 solveScale;
        private PoseOutput output;

        public float StandingBodyClearance { get; private set; }
        internal float ConnectedMass { get; private set; }
        internal Vector3 LocalCenterOfMass { get; private set; }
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
                bodyMassCenter = physicsBody != null ? physicsBody.centerOfMass : Vector3.zero;
                StandingBodyClearance = 0f;
                parts.Clear();
                CaptureTorsoBones();
                CaptureBodyVisuals();
            }

            activeParts.Clear();
            legs.Clear();
            legs.Add(null);
            legs.Add(null);
            if (body == null)
            {
                ConnectedMass = 0f;
                LocalCenterOfMass = Vector3.zero;
                return;
            }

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
            CaptureMassDistribution();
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

            Quaternion frame = UprightFrame(physicsBody.rotation);
            Vector3 hip = PhysicsHipPoint(leg);
            ResolveLeg(leg, GetFootPose(leg, sole, previous, 0f), hip, frame, out Vector3 knee, out Vector3 ankle,
                out Vector3 hinge);
            return LegSegmentFrame(ankle - knee, hinge) * Quaternion.Inverse(leg.ShinBindFrame);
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

        internal bool TryGetArmGeometry(int side, out Vector3 shoulder, out Vector3 hand, out Vector3 forearm,
            out float reach, out float mass)
        {
            Arm arm = GetArm(side);
            shoulder = hand = forearm = Vector3.zero;
            reach = mass = 0f;
            if (arm == null)
                return false;

            shoulder = hasBodyPose ? arm.SolvedShoulder : PhysicsPoint(arm.Upper.Socket);
            hand = hasBodyPose ? arm.SolvedHand : PhysicsPoint(arm.Hand.Socket);
            forearm = hasBodyPose ? arm.SolvedForearm : (hand - PhysicsPoint(arm.Lower.Socket)).normalized;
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

        internal float ArmMinimumReach(int side) => GetArm(side)?.MinimumReach ?? 0f;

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

        public void Pose(Vector3 leftSole, Quaternion leftRotation, Vector3 rightSole, Quaternion rightRotation,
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
            float height = Mathf.Max(Epsilon, StandingBodyClearance);
            float gravity = Mathf.Max(Epsilon, gravityMagnitude);
            Vector3 pelvisSpin = physicsBody.angularVelocity;
            Vector3 angularAcceleration = hasBodyPose ? (pelvisSpin - priorPelvisAngularVelocity) / dt : Vector3.zero;
            priorPelvisAngularVelocity = pelvisSpin;

            float hipLimit = Mathf.Max(0f, hipTwistAngle) * Mathf.Deg2Rad;
            float hipWidth = Mathf.Max(Epsilon, HipWidth());
            float strideSpeed = Mathf.Sqrt(gravity * height);
            Vector3 groundVelocity = targets.GroundRelativeVelocity;
            float speed = groundVelocity.magnitude;
            float hipTarget = HipPhaseYaw(targets, GetLeg(0), GetLeg(1),
                Mathf.SmoothStep(0f, 1f, speed / strideSpeed)) * Mathf.Deg2Rad;
            // 单侧腿根绕髋中心摆动，其力臂为两髋间距的一半。
            hipReaction.Step(Vector3.up * hipTarget, Vector3.zero, Vector3.zero,
                strideSpeed / (0.5f * hipWidth), Vector3.up * hipLimit, dt);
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

            Vector3 headLimit = HeadLimits();
            float chestLever = Mathf.Max(Epsilon, Vector3.Distance(PhysicsPoint(chestCenter), PhysicsPoint(waistPivot)));
            float upperInertia = chestMass * chestLever * chestLever;
            int armCount = 0;
            foreach (Arm arm in arms)
            {
                if (arm == null)
                    continue;
                float lever = Vector3.Distance(PhysicsPoint(arm.Upper.Socket), PhysicsPoint(waistPivot));
                upperInertia += arm.Inertia + arm.Mass * lever * lever;
                armCount++;
            }
            if (player.Head != null && parts.TryGetValue(player.Head, out Part head))
                upperInertia += head.Limb.Body.mass * (PhysicsPoint(head.BodyMassPoint) - PhysicsPoint(waistPivot)).sqrMagnitude;
            upperInertia = Mathf.Max(Epsilon, upperInertia);

            float torsoLimit = Mathf.Max(0f, waistForwardBend) * Mathf.Deg2Rad;
            float twistLimit = Mathf.Max(0f, waistCounterTwistAngle) * Mathf.Deg2Rad;
            Quaternion upright = UprightFrame(solveRotation);
            Quaternion toUpright = Quaternion.Inverse(upright) * solveRotation;
            // 实际地速提供持续的倾斜方向。盆骨的切向加速度叠加起步、制动和转弯反应。
            Vector3 motionLean = groundVelocity * (torsoLimit / (speed + strideSpeed));
            Vector3 inertialLean = Vector3.ProjectOnPlane(pelvisAcceleration, gravityUp) / gravity;
            Vector3 lean = Vector3.Cross(gravityUp, motionLean + inertialLean);
            Vector3 trunkTarget = Quaternion.Inverse(upright) * lean;
            trunkTarget.y -= Mathf.Clamp(hipReaction.Angle.y, -twistLimit, twistLimit);
            Vector3 chestSpinBefore = trunkReaction.Velocity;
            Vector3 supportYaw = Vector3.up * (toUpright * supportTorque).y;
            float trunkFrequency = Mathf.Sqrt(gravity * height) / Mathf.Max(chestLever, hipWidth);
            Vector3 trunkMomentum = toUpright * netMomentum;
            // 摆臂分担绕水平轴的腿部反冲，腰胸保留反扭和由盆骨运动产生的倾斜。
            float armShare = Mathf.Clamp01(armCount / (float)Mathf.Max(1, legCount));
            trunkMomentum -= Vector3.ProjectOnPlane(trunkMomentum, Vector3.up) * armShare;
            trunkReaction.Step(trunkTarget, -trunkMomentum / upperInertia, -supportYaw / upperInertia, trunkFrequency,
                new Vector3(torsoLimit, twistLimit, torsoLimit), dt);
            targets.UpperAngles = trunkReaction.Angle;

            Vector3 headTarget = trunkReaction.Angle * (1f - Mathf.Clamp01(headStability));
            headReaction.Step(headTarget, Vector3.zero, Vector3.zero, Mathf.Sqrt(gravity * height) / HeadLever(), headLimit, dt);
            targets.HeadAngles = headReaction.Angle;

            Vector3 chestAngularAcceleration = upright * ((trunkReaction.Velocity - chestSpinBefore) / dt);
            float speedSquared = targets.GroundRelativeVelocity.sqrMagnitude;
            float flexionDemand = speedSquared / (speedSquared + gravity * height);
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
                Quaternion shoulderFrame = hasBodyPose ? arm.SolvedFrame : upright;
                Vector3 shoulderAcceleration = pelvisAcceleration + Vector3.Cross(angularAcceleration
                    + chestAngularAcceleration, shoulder - PhysicsPoint(waistPivot));
                Vector3 localArm = Quaternion.Euler(arm.Swing.Angle * Mathf.Rad2Deg) * ArmRestDirection(arm) * arm.CenterDistance;
                Quaternion toShoulder = Quaternion.Inverse(shoulderFrame);
                Vector3 inertialTorque = Vector3.Cross(localArm, toShoulder * (-shoulderAcceleration * arm.Mass));
                Leg associated = GetLeg(side);
                Vector3 counterMomentum = associated != null ? associated.Momentum : netMomentum / Mathf.Max(1, legCount);
                float frequency = Mathf.Sqrt(gravity / Mathf.Max(Epsilon, arm.CenterDistance));
                float inertia = Mathf.Max(Epsilon, arm.Inertia);
                float limit = Mathf.Max(0f, armSwingAngle) * Mathf.Deg2Rad;
                arm.Swing.Step(Vector3.zero, toShoulder * (solveRotation * -counterMomentum) / inertia, inertialTorque / inertia,
                    frequency, Vector3.one * limit, dt);
                float flexionSpeed = arm.Swing.Velocity.x;
                float energy = 1f - Mathf.Cos(arm.Swing.Angle.x) + arm.CenterDistance
                    * flexionSpeed * flexionSpeed / (2f * gravity);
                float blend = 1f - Mathf.Exp(-frequency * dt);
                arm.Flexion = Mathf.Lerp(arm.Flexion, flexionDemand * (1f - Mathf.Exp(-energy)), blend);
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

        private Quaternion UprightFrame(Quaternion orientation)
        {
            Vector3 heading = Vector3.ProjectOnPlane(orientation * Vector3.forward, gravityUp);
            if (heading.sqrMagnitude < Epsilon)
                heading = Vector3.Cross(orientation * Vector3.right, gravityUp);
            return Quaternion.LookRotation(heading, gravityUp);
        }

        private GazePose AdvanceGaze(Quaternion frame, bool hasGaze, Vector3 hipOrigin, Vector3 waistOrigin,
            Vector3 chestOrigin, Vector3 neckOrigin)
        {
            float jointLimit = Mathf.Clamp(gazeJointLimit, 0f, 180f);
            float totalLimit = Mathf.Min(180f, jointLimit * GazeJointCount);
            Vector3 direction = Quaternion.Inverse(frame) * lookDirection;
            Quaternion requested = Quaternion.identity;
            if (hasGaze && direction.sqrMagnitude > Epsilon)
            {
                // 回正区以不随送髋摆动的物理朝向判定。真正的关节角相对当前髋朝向裁剪。
                Vector3 coreForward = UprightFrame(solveRotation) * Vector3.forward;
                float coreAngle = Vector3.Angle(coreForward, lookDirection);
                float returnWeight = Mathf.SmoothStep(0f, 1f, (coreAngle - totalLimit) / jointLimit);
                // 球面插值分段，前视范围边界包含正上、正下和左右，对角也能精确叠加。
                requested = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.forward, direction), totalLimit * (1f - returnWeight));
            }

            float neckLength = HeadLever();
            float chestLength = neckLength + Vector3.Distance(chestOrigin, neckOrigin);
            float waistLength = chestLength + Vector3.Distance(waistOrigin, chestOrigin) + Vector3.Distance(hipOrigin, waistOrigin);
            float acceleration = Mathf.Max(Epsilon, gravityMagnitude > Epsilon ? gravityMagnitude : Physics.gravity.magnitude);
            float speed = Mathf.Sqrt(acceleration * Mathf.Max(Epsilon, StandingBodyClearance));
            float distance = speed * Time.fixedDeltaTime;
            float waistStep = 1f - Mathf.Exp(-distance / waistLength);
            float chestStep = 1f - Mathf.Exp(-distance / chestLength);
            float headStep = 1f - Mathf.Exp(-distance / neckLength);
            Vector3 aim = requested * Vector3.forward;
            Vector2 angles = GazeAngles(aim);
            float headPitch = Mathf.Clamp(angles.x, -HeadPitchTravel, HeadPitchTravel);
            // 朝向极点时水平分量逐渐消失，避免垂直注视时随细微左右变化扭腰。
            float planarShare = Mathf.Clamp01(Mathf.Cos(angles.x * Mathf.Deg2Rad)
                / Mathf.Max(Epsilon, Mathf.Cos(headPitch * Mathf.Deg2Rad)));
            float yawPerJoint = angles.y * planarShare / GazeJointCount;
            Quaternion neck = Quaternion.Euler(headPitch, yawPerJoint, 0f);
            Quaternion upper = Quaternion.AngleAxis(yawPerJoint * (GazeJointCount - 1), Vector3.up);
            // 颈头达到俯仰限位后，腰腹平分还需要的旋转。
            Quaternion correction = Quaternion.FromToRotation(upper * neck * Vector3.forward, aim);
            upper = correction * upper;
            Quaternion segment = Quaternion.Slerp(Quaternion.identity, upper, 1f / (GazeJointCount - 1));
            if (gazePose.Weight <= Epsilon)
                gazePose.HeadWorld = frame;
            gazePose.Abdomen = Quaternion.Slerp(gazePose.Abdomen, segment, waistStep);
            gazePose.Chest = Quaternion.Slerp(gazePose.Chest, segment, chestStep);
            // 颈头以世界目标做惯性跟踪，补偿跑动时胸髋传来的摆动，关节行程仍相对胸腔裁剪。
            Quaternion chestFrame = frame * gazePose.Abdomen * gazePose.Chest;
            Quaternion headTarget = ClampGazeHead(chestFrame, frame * upper * neck);
            gazePose.HeadWorld = ClampGazeHead(chestFrame,
                Quaternion.Slerp(gazePose.HeadWorld, headTarget, headStep));
            gazePose.Weight = Mathf.Lerp(gazePose.Weight, hasGaze ? 1f : 0f, waistStep);
            if (gazePose.Weight <= Epsilon && !hasGaze)
                gazePose = GazePose.Neutral;
            return gazePose;
        }

        // x 为俯角，y 为偏航，二者在传入方向的局部坐标系中求出。
        private static Vector2 GazeAngles(Vector3 direction)
        {
            float planar = Mathf.Sqrt(direction.x * direction.x + direction.z * direction.z);
            return new Vector2(-Mathf.Atan2(direction.y, planar),
                planar > Epsilon ? Mathf.Atan2(direction.x, direction.z) : 0f) * Mathf.Rad2Deg;
        }

        private Quaternion ClampGazeHead(Quaternion chestFrame, Quaternion requested)
        {
            Vector2 angles = GazeAngles(Quaternion.Inverse(chestFrame) * requested * Vector3.forward);
            float yawLimit = Mathf.Max(0f, gazeJointLimit);
            return chestFrame * Quaternion.Euler(Mathf.Clamp(angles.x, -HeadPitchTravel, HeadPitchTravel),
                Mathf.Clamp(angles.y, -yawLimit, yawLimit), 0f);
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
            Quaternion inverse = Quaternion.Inverse(solveRotation);
            Quaternion upright = UprightFrame(solveRotation);
            Quaternion trunkOrientation = Quaternion.Euler(targets.UpperAngles * Mathf.Rad2Deg);
            Quaternion headOrientation = Quaternion.Euler(targets.HeadAngles * Mathf.Rad2Deg);
            Quaternion waistRotation = upright * trunkOrientation * inverse;
            Vector3 headLimit = HeadLimits() * Mathf.Rad2Deg;
            Vector3 relativeHead = (Quaternion.Inverse(trunkOrientation) * headOrientation).eulerAngles;
            for (int axis = 0; axis < 3; axis++)
                relativeHead[axis] = Mathf.Clamp(Mathf.DeltaAngle(0f, relativeHead[axis]), -headLimit[axis], headLimit[axis]);
            Quaternion headRotation = upright * trunkOrientation * Quaternion.Euler(relativeHead) * inverse;

            Vector3 hipOrigin = SolvePoint(hipPivot);
            Vector3 hipCenter = hipOrigin - solvePosition;
            Quaternion hipYaw = Quaternion.AngleAxis(targets.HipYaw, solveRotation * Vector3.up);
            Vector3 hipYawOffset = hipCenter - hipYaw * hipCenter;
            Leg plantedLeft = targets.LeftPlanted ? left : null;
            Leg plantedRight = targets.RightPlanted ? right : null;
            LimitBodyPose(plantedLeft, leftFoot, plantedRight, rightFoot, hipCenter, ref hipYawOffset, ref hipYaw);
            Vector3 waistOrigin = SolvePoint(waistPivot);
            Vector3 waistTarget = PresentPoint(waistPivot, hipYawOffset, hipYaw);
            Vector3 chestOrigin = usesTorsoBones ? SolvePoint(chestBone.BodyPosition) : waistOrigin;
            Vector3 neckOrigin = usesTorsoBones ? SolvePoint(neckBone.BodyPosition) : chestOrigin;
            float lumbarLength = Vector3.Distance(hipOrigin, waistOrigin);
            float spineLength = lumbarLength + Vector3.Distance(waistOrigin, chestOrigin);
            Quaternion abdomenRotation = usesTorsoBones ? Quaternion.Slerp(hipYaw, waistRotation,
                lumbarLength / Mathf.Max(Epsilon, spineLength)) : waistRotation;
            float neckLever = HeadLever();
            float neckShare = neckLever / Mathf.Max(Epsilon, neckLever + Vector3.Distance(chestOrigin, neckOrigin));
            Quaternion neckRotation = Quaternion.Slerp(waistRotation, headRotation,
                Mathf.Lerp(neckShare, 1f, Mathf.Clamp01(headStability)));
            Quaternion gazeFrame = Quaternion.identity;
            if (output == PoseOutput.Contacts)
            {
                bool hasGaze = lookEnabled && gazeJointLimit > 0f && player.Head != null
                    && player.IsConnected(player.Head) && parts.ContainsKey(player.Head);
                if (hasGaze || gazePose.Weight > Epsilon)
                {
                    gazeFrame = UprightFrame(hipYaw * solveRotation);
                    targets.Gaze = AdvanceGaze(gazeFrame, hasGaze, hipOrigin, waistOrigin, chestOrigin, neckOrigin);
                }
                else
                    targets.Gaze = gazePose = GazePose.Neutral;
                currentPose.Gaze = targets.Gaze;
                if (!hasBodyPose)
                    previousPose.Gaze = targets.Gaze;
            }
            if (targets.Gaze.Weight > 0f)
            {
                if (output != PoseOutput.Contacts)
                    gazeFrame = UprightFrame(hipYaw * solveRotation);
                Quaternion gazeAbdomen = gazeFrame * targets.Gaze.Abdomen;
                Quaternion gazeChest = gazeAbdomen * targets.Gaze.Chest;
                Quaternion gazeHead = ClampGazeHead(gazeChest, targets.Gaze.HeadWorld);
                float weight = targets.Gaze.Weight;
                abdomenRotation = Quaternion.Slerp(abdomenRotation, gazeAbdomen * inverse, weight);
                waistRotation = Quaternion.Slerp(waistRotation, gazeChest * inverse, weight);
                neckRotation = Quaternion.Slerp(neckRotation, gazeHead * inverse, weight);
                headRotation = Quaternion.Slerp(headRotation, gazeHead * inverse, weight);
            }
            Vector3 chestTarget = waistTarget + abdomenRotation * (chestOrigin - waistOrigin);
            Vector3 neckTarget = chestTarget + waistRotation * (neckOrigin - chestOrigin);

            if (output == PoseOutput.Contacts)
            {
                physicsHipYaw = inverse * hipYaw * solveRotation;
                physicsHipOffset = inverse * hipYawOffset;
                massMoment = solveRotation * (bodyMassCenter * bodyMass);
                foreach (Part part in activeParts)
                    part.SolvedMassPoint = SolvePoint(part.BodyMassPoint) - solvePosition;
                if (usesTorsoBones)
                {
                    AddTorsoMoment(pelvisBone, hipOrigin + hipYawOffset, hipYaw);
                    AddTorsoMoment(abdomenBone, waistTarget, abdomenRotation);
                    AddTorsoMoment(chestBone, chestTarget, waistRotation);
                    AddTorsoMoment(neckBone, neckTarget, neckRotation);
                }
                else
                {
                    Vector3 neutralChest = SolvePoint(chestCenter);
                    massMoment += chestMass * (chestTarget + waistRotation * (neutralChest - chestOrigin) - neutralChest);
                }
            }

            if (left != null)
                PoseLeg(left, leftFoot, hipYawOffset, hipYaw, upright);
            if (right != null)
                PoseLeg(right, rightFoot, hipYawOffset, hipYaw, upright);
            for (int side = 2; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                LegTarget target = ExtraTarget(side);
                if (leg != null && target.Valid)
                    PoseLeg(leg, GetFootPose(leg, target.Sole, target.Rotation, 0f), hipYawOffset, hipYaw, upright);
            }

            if (output != PoseOutput.Contacts && usesTorsoBones)
            {
                SetTorsoBone(pelvisBone, PresentPoint(hipPivot, hipYawOffset, hipYaw), hipYaw);
                SetTorsoBone(abdomenBone, waistTarget, abdomenRotation);
                SetTorsoBone(chestBone, chestTarget, waistRotation);
                SetTorsoBone(neckBone, neckTarget, neckRotation);
            }
            else if (output == PoseOutput.Render)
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

            UpdateArmObstacles(PresentPoint(hipPivot, hipYawOffset, hipYaw), hipYaw * solveRotation,
                waistTarget, abdomenRotation * solveRotation, chestTarget, waistRotation * solveRotation,
                neckTarget, neckRotation * solveRotation);
            foreach (Part part in activeParts)
            {
                if (part.Parent != bodyPart || HasLegTarget(part))
                    continue;

                Vector3 pivot = SolvePoint(part.Socket);
                Vector3 target = chestTarget + waistRotation * (pivot - chestOrigin);
                if (part.Limb is ArmLimb arm && arm.Segment == LimbSegment.Upper)
                {
                    Arm chain = ArmWithShoulder(part);
                    if (chain != null)
                        PoseArm(chain, target, waistRotation * solveRotation);
                    else
                        PoseBranch(part, pivot, target, waistRotation);
                }
                else if (part.Limb is LegLimb)
                {
                    Vector3 socket = PresentPoint(part.Socket, hipYawOffset, hipYaw);
                    PoseBranch(part, pivot, socket, hipYaw);
                }
                else if (part.Limb is HeadLimb)
                    PoseBranch(part, pivot, usesTorsoBones ? neckTarget + neckRotation * (pivot - neckOrigin) : target,
                        headRotation);
                else
                    PoseBranch(part, pivot, target, waistRotation);
            }

            if (output == PoseOutput.Contacts)
            {
                ConnectedMass = bodyMass;
                foreach (Part part in activeParts)
                {
                    float mass = part.Limb.Body.mass;
                    ConnectedMass += mass;
                    massMoment += mass * part.SolvedMassPoint;
                }
                LocalCenterOfMass = inverse * massMoment / Mathf.Max(Epsilon, ConnectedMass);
            }
        }

        private void CapturePivotPoints()
        {
            if (usesTorsoBones)
            {
                hipPivot = pelvisBone.BodyPosition;
                waistPivot = abdomenBone.BodyPosition;
                return;
            }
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

        private void CaptureTorsoBones()
        {
            BipedTorsoRig rig = body != null ? body.GetComponent<BipedTorsoRig>() : null;
            usesTorsoBones = rig != null && rig.Pelvis != null && rig.Abdomen != null
                && rig.Chest != null && rig.Neck != null;
            pelvisBone = usesTorsoBones ? new TorsoBone(rig.Pelvis, body) : default;
            abdomenBone = usesTorsoBones ? new TorsoBone(rig.Abdomen, body) : default;
            chestBone = usesTorsoBones ? new TorsoBone(rig.Chest, body) : default;
            neckBone = usesTorsoBones ? new TorsoBone(rig.Neck, body) : default;
        }

        private void SetTorsoBone(TorsoBone bone, Vector3 position, Quaternion rotation)
        {
            bone.Transform.SetPositionAndRotation(position, rotation * solveRotation * bone.BodyRotation);
        }

        private void AddTorsoMoment(TorsoBone bone, Vector3 position, Quaternion rotation)
        {
            if (bone.Volume <= Epsilon)
                return;
            Vector3 restCenter = SolvePoint(bone.VolumeMoment / bone.Volume);
            Vector3 offset = position - SolvePoint(bone.BodyPosition);
            Vector3 lever = restCenter - SolvePoint(bone.BodyPosition);
            massMoment += (offset + rotation * lever - lever) * (bodyMass * bone.Volume / torsoVolume);
        }

        private void CaptureMassDistribution()
        {
            ConnectedMass = bodyMass;
            Vector3 neutralLimbMoment = Vector3.zero;
            foreach (Part part in activeParts)
            {
                float mass = part.Limb.Body.mass;
                ConnectedMass += mass;
                neutralLimbMoment += part.BodyMassPoint * mass;
            }
            LocalCenterOfMass = (bodyMassCenter * bodyMass + Vector3.Scale(neutralLimbMoment, body.lossyScale))
                / Mathf.Max(Epsilon, ConnectedMass);

            if (usesTorsoBones)
            {
                pelvisBone.Volume = abdomenBone.Volume = chestBone.Volume = neckBone.Volume = 0f;
                pelvisBone.VolumeMoment = abdomenBone.VolumeMoment = chestBone.VolumeMoment = neckBone.VolumeMoment = Vector3.zero;
                torsoVolume = 0f;
                foreach (BodyVisual visual in bodyVisuals)
                {
                    ref TorsoBone bone = ref MassBone(visual.Transform);
                    bone.Volume += visual.Volume;
                    bone.VolumeMoment += visual.BodyCenter * visual.Volume;
                    torsoVolume += visual.Volume;
                }
                chestMass = bodyMass * chestBone.Volume / Mathf.Max(Epsilon, torsoVolume);
                chestCenter = chestBone.Volume > Epsilon ? chestBone.VolumeMoment / chestBone.Volume : waistPivot;
                return;
            }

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

        private ref TorsoBone MassBone(Transform node)
        {
            if (node.IsChildOf(neckBone.Transform))
                return ref neckBone;
            if (node.IsChildOf(chestBone.Transform))
                return ref chestBone;
            if (node.IsChildOf(abdomenBone.Transform))
                return ref abdomenBone;
            return ref pelvisBone;
        }

        private void CaptureArms()
        {
            arms.Clear();
            arms.Add(null);
            arms.Add(null);
            extraHandTargets.Clear();
            CaptureArmObstacles();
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
                Vector3 hinge = lower.Rotation * lower.Limb.Joint.axis;
                CharacterJoint joint = lower.Limb.Joint;
                float maximumFlexion = Mathf.Max(Mathf.Abs(joint.lowTwistLimit.limit), Mathf.Abs(joint.highTwistLimit.limit));
                Quaternion handFrame = CaptureHandFrame(hand);
                var chain = new Arm
                {
                    Upper = upper, Lower = lower, Hand = hand,
                    BindDirection = (upperDirection + lowerDirection).normalized,
                    UpperFrame = Quaternion.LookRotation(upperDirection, hinge),
                    LowerFrame = Quaternion.LookRotation(lowerDirection, hinge),
                    HandFrame = handFrame, Side = side == 0 ? -1f : 1f,
                    MinimumReach = ExtendedLength(upperLength, lowerLength, maximumFlexion),
                    UpperShell = CaptureArmShell(upper, upperDirection.normalized),
                    LowerShell = CaptureArmShell(lower, lowerDirection.normalized),
                    HandShell = CaptureArmShell(hand, handFrame * Vector3.forward),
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

        private void CaptureArmObstacles()
        {
            armObstacles.Clear();
            foreach (BoxCollider shape in body.GetComponentsInChildren<BoxCollider>(true))
            {
                if (shape.GetComponentInParent<Limb>() != bodyPart || shape.isTrigger)
                    continue;

                Vector3 center = body.InverseTransformPoint(shape.transform.TransformPoint(shape.center));
                Transform bone = body;
                Vector3 pivot = waistPivot;
                if (usesTorsoBones)
                {
                    ref TorsoBone torso = ref MassBone(shape.transform);
                    if (shape.transform.parent == body)
                    {
                        float pelvisDistance = Mathf.Abs(center.y - pelvisBone.BodyPosition.y);
                        float waistDistance = Mathf.Abs(center.y - abdomenBone.BodyPosition.y);
                        float chestDistance = Mathf.Abs(center.y - chestBone.BodyPosition.y);
                        if (chestDistance < Mathf.Min(pelvisDistance, waistDistance))
                            torso = ref chestBone;
                        else if (waistDistance < pelvisDistance)
                            torso = ref abdomenBone;
                    }
                    bone = torso.Transform;
                    pivot = torso.BodyPosition;
                }
                armObstacles.Add(new ArmObstacle
                {
                    Bone = bone,
                    Offset = Vector3.Scale(center - pivot, body.lossyScale),
                    Orientation = Quaternion.Inverse(body.rotation) * shape.transform.rotation,
                    Extents = 0.5f * Vector3.Scale(shape.size, shape.transform.lossyScale)
                });
            }
            if (!usesTorsoBones)
                return;

            foreach (BodyVisual visual in bodyVisuals)
            {
                ref TorsoBone torso = ref MassBone(visual.Transform);
                armObstacles.Add(new ArmObstacle
                {
                    Bone = torso.Transform,
                    Offset = Vector3.Scale(visual.BodyCenter - torso.BodyPosition, body.lossyScale),
                    Orientation = visual.BodyRotation,
                    Extents = visual.MeshExtents,
                    Visual = true
                });
            }
        }

        private static ArmShell CaptureArmShell(Part part, Vector3 bindDirection)
        {
            Vector3 direction = part.Limb.transform.rotation * (Quaternion.Inverse(part.Rotation) * bindDirection);
            Vector3 joint = part.Limb.transform.position + part.Limb.transform.rotation * part.AnchorOffset;
            var shell = new ArmShell { Start = float.PositiveInfinity, End = float.NegativeInfinity };
            foreach (Collider shape in part.Limb.GetComponentsInChildren<Collider>(true))
            {
                if (shape.GetComponentInParent<Limb>() != part.Limb || shape.isTrigger)
                    continue;

                Vector3 scale = shape.transform.lossyScale;
                Vector3 center;
                float half;
                float radius;
                if (shape is CapsuleCollider capsule)
                {
                    int axis = capsule.direction;
                    radius = capsule.radius * Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
                    half = Mathf.Max(0f, capsule.height * scale[axis] * 0.5f - radius);
                    center = shape.transform.TransformPoint(capsule.center);
                }
                else if (shape is BoxCollider box)
                {
                    Vector3 extents = Vector3.Scale(box.size, scale) * 0.5f;
                    Vector3 localDirection = shape.transform.InverseTransformDirection(direction);
                    float axial = Mathf.Abs(localDirection.x) * extents.x + Mathf.Abs(localDirection.y) * extents.y
                        + Mathf.Abs(localDirection.z) * extents.z;
                    float transverse = extents.sqrMagnitude - Vector3.Scale(extents, localDirection).sqrMagnitude;
                    radius = Mathf.Sqrt(Mathf.Max(0f, transverse));
                    half = Mathf.Max(0f, axial - radius);
                    center = shape.transform.TransformPoint(box.center);
                }
                else
                    continue;

                float offset = Vector3.Dot(center - joint, direction);
                shell.Start = Mathf.Min(shell.Start, offset - half);
                shell.End = Mathf.Max(shell.End, offset + half);
                shell.Radius = Mathf.Max(shell.Radius, radius);
            }
            return shell.Radius > 0f ? shell : default;
        }

        private void UpdateArmObstacles(Vector3 pelvisPosition, Quaternion pelvisFrame, Vector3 waistPosition,
            Quaternion waistFrame, Vector3 chestPosition, Quaternion chestFrame, Vector3 neckPosition, Quaternion neckFrame)
        {
            foreach (ArmObstacle obstacle in armObstacles)
            {
                Vector3 origin = chestPosition;
                Quaternion frame = chestFrame;
                if (usesTorsoBones)
                {
                    if (obstacle.Bone == pelvisBone.Transform)
                    {
                        origin = pelvisPosition;
                        frame = pelvisFrame;
                    }
                    else if (obstacle.Bone == abdomenBone.Transform)
                    {
                        origin = waistPosition;
                        frame = waistFrame;
                    }
                    else if (obstacle.Bone == neckBone.Transform)
                    {
                        origin = neckPosition;
                        frame = neckFrame;
                    }
                }
                obstacle.Center = origin + frame * obstacle.Offset;
                obstacle.Inverse = Quaternion.Inverse(frame * obstacle.Orientation);
                if (output == PoseOutput.Contacts)
                {
                    obstacle.ContactCenter = obstacle.Center;
                    obstacle.ContactInverse = obstacle.Inverse;
                }
            }
        }

        internal Vector3 ConstrainHandTarget(int side, Vector3 shoulder, Vector3 target, out Vector3 direction)
        {
            Arm arm = GetArm(side);
            if (arm == null || !hasBodyPose)
            {
                direction = (target - shoulder).normalized;
                return target;
            }

            ArmSolution solution = SolveArm(arm, shoulder, arm.SolvedFrame, target, true);
            direction = (solution.Wrist - solution.Elbow).normalized;
            return solution.Wrist;
        }

        private Vector3 ArmRestDirection(Arm arm) => Vector3.Slerp(Vector3.down,
            Vector3.ProjectOnPlane(arm.BindDirection, Vector3.forward).normalized, Mathf.Clamp01(armRestSpread));

        private void PoseArm(Arm arm, Vector3 shoulder, Quaternion frame)
        {
            Vector3 angle = Vector3.Lerp(arm.PreviousSwing, arm.Swing.Angle, solvePhase);
            float flexion = Mathf.Lerp(arm.PreviousFlexion, arm.Flexion, solvePhase);
            float flex = Mathf.Lerp(armRestFlexion, armMaximumFlexion, flexion);
            float distance = ExtendedLength(arm.UpperLength, arm.LowerLength, flex);
            angle.x -= flexion * Mathf.Max(0f, armForwardBias) * Mathf.Deg2Rad;
            Vector3 restWrist = shoulder + frame * (Quaternion.Euler(angle * Mathf.Rad2Deg) * ArmRestDirection(arm)) * distance;
            bool contacts = output == PoseOutput.Contacts;
            ArmSolution rest = SolveArm(arm, shoulder, frame, restWrist, contacts);
            float manual = Mathf.Lerp(arm.PreviousManualBlend, arm.ManualBlend, solvePhase);
            Vector3 target = Vector3.Lerp(rest.Wrist, Vector3.Lerp(arm.PreviousManualHand, arm.ManualHand, solvePhase), manual);
            ArmSolution armPose = manual > 0f ? SolveArm(arm, shoulder, frame, target, contacts) : rest;
            if (contacts)
            {
                arm.SolvedShoulder = shoulder;
                arm.SolvedHand = armPose.Wrist;
                arm.SolvedForearm = (armPose.Wrist - armPose.Elbow).normalized;
                arm.SolvedFrame = frame;
                arm.RestHand = rest.Wrist;
            }

            Vector3 upper = armPose.Elbow - shoulder;
            Vector3 lower = armPose.Wrist - armPose.Elbow;
            SetAtAnchor(arm.Upper, shoulder, Quaternion.LookRotation(upper, armPose.Hinge)
                * Quaternion.Inverse(arm.UpperFrame) * arm.Upper.Rotation);
            SetAtAnchor(arm.Lower, armPose.Elbow, Quaternion.LookRotation(lower, armPose.Hinge)
                * Quaternion.Inverse(arm.LowerFrame) * arm.Lower.Rotation);
            Vector3 fingerDirection = lower.normalized;
            Vector3 localFingers = Quaternion.Inverse(frame) * fingerDirection;
            Vector3 palm = frame * (SwingFromHanging(localFingers) * (Vector3.left * arm.Side));
            Quaternion handFrame = Quaternion.LookRotation(fingerDirection, palm);
            SetAtAnchor(arm.Hand, armPose.Wrist, handFrame * Quaternion.Inverse(arm.HandFrame) * arm.Hand.Rotation);
        }

        private ArmSolution SolveArm(Arm arm, Vector3 shoulder, Quaternion frame, Vector3 target, bool contacts)
        {
            if (TrySolveArm(arm, shoulder, frame, target, contacts, out ArmSolution result))
                return result;

            // 保留手腕目标优先。若肘部侧向避让仍被躯干挡住，再沿可达姿态向目标靠近。
            Vector3 safeTarget = shoulder + frame * arm.BindDirection * (result.Wrist - shoulder).magnitude;
            if (!TrySolveArm(arm, shoulder, frame, safeTarget, contacts, out ArmSolution safe))
            {
                safeTarget = shoulder + frame * arm.BindDirection * (arm.UpperLength + arm.LowerLength);
                TrySolveArm(arm, shoulder, frame, safeTarget, contacts, out safe);
            }
            Vector3 blocked = result.Wrist;
            for (int iteration = 0; iteration < 8; iteration++)
            {
                Vector3 candidate = shoulder + Vector3.Slerp(safe.Wrist - shoulder, blocked - shoulder, 0.5f);
                if (TrySolveArm(arm, shoulder, frame, candidate, contacts, out ArmSolution solved))
                    safe = solved;
                else
                    blocked = candidate;
            }
            return safe;
        }

        private bool TrySolveArm(Arm arm, Vector3 shoulder, Quaternion frame, Vector3 target, bool contacts,
            out ArmSolution result)
        {
            Vector3 reach = Quaternion.Inverse(frame) * (target - shoulder);
            Vector3 direction = reach.sqrMagnitude > Epsilon * Epsilon ? reach.normalized : arm.BindDirection;
            float maximum = arm.UpperLength + arm.LowerLength - Epsilon;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Min(arm.MinimumReach, maximum), maximum);
            float along = (distance * distance + arm.UpperLength * arm.UpperLength - arm.LowerLength * arm.LowerLength)
                / (2f * distance);
            float radius = Mathf.Sqrt(Mathf.Max(0f, arm.UpperLength * arm.UpperLength - along * along));
            Vector3 outward = Vector3.ProjectOnPlane(arm.Side * Vector3.right, direction);
            // 上臂自然下垂时，前臂屈曲主要向前，并略微收向胸前中线。肘点在屈曲圆的另一侧。
            Quaternion flexionDirection = Quaternion.AngleAxis(-arm.Side * elbowInwardAngle, Vector3.up);
            Vector3 pole = -(SwingFromHanging(direction) * (flexionDirection * Vector3.forward));
            Vector3 worldDirection = frame * direction;
            Vector3 center = shoulder + worldDirection * along;
            Vector3 wrist = shoulder + worldDirection * distance;
            result = BuildArm(center, wrist, worldDirection, frame * pole, radius);
            if (ArmClearsTorso(arm, shoulder, result, contacts))
                return true;
            if (outward.sqrMagnitude < Epsilon * Epsilon)
                return false;

            Vector3 outsidePole = frame * outward.normalized;
            ArmSolution outside = BuildArm(center, wrist, worldDirection, outsidePole, radius);
            if (!ArmClearsTorso(arm, shoulder, outside, contacts))
                return false;

            float clearAngle = Vector3.SignedAngle(frame * pole, outsidePole, worldDirection);
            float blockedAngle = 0f;
            for (int iteration = 0; iteration < 6; iteration++)
            {
                float angle = 0.5f * (blockedAngle + clearAngle);
                ArmSolution candidate = BuildArm(center, wrist, worldDirection,
                    Quaternion.AngleAxis(angle, worldDirection) * (frame * pole), radius);
                if (ArmClearsTorso(arm, shoulder, candidate, contacts))
                {
                    outside = candidate;
                    clearAngle = angle;
                }
                else
                    blockedAngle = angle;
            }
            result = outside;
            return true;
        }

        private static Quaternion SwingFromHanging(Vector3 direction)
        {
            Quaternion direct = Quaternion.FromToRotation(Vector3.down, direction);
            if (direction.y <= 0f)
                return direct;

            // 过头时沿胸前抬臂，保持手腕和肘部的滚转连续。
            Quaternion throughFront = Quaternion.FromToRotation(Vector3.forward, direction)
                * Quaternion.FromToRotation(Vector3.down, Vector3.forward);
            return Quaternion.Slerp(direct, throughFront, direction.y * direction.y);
        }

        private static ArmSolution BuildArm(Vector3 center, Vector3 wrist, Vector3 direction, Vector3 pole, float radius) =>
            new ArmSolution { Elbow = center + pole * radius, Wrist = wrist, Hinge = Vector3.Cross(pole, direction).normalized };

        private bool ArmClearsTorso(Arm arm, Vector3 shoulder, ArmSolution pose, bool contacts)
        {
            Vector3 upper = (pose.Elbow - shoulder).normalized;
            Vector3 lower = (pose.Wrist - pose.Elbow).normalized;
            foreach (ArmObstacle obstacle in armObstacles)
            {
                Quaternion inverse = contacts ? obstacle.ContactInverse : obstacle.Inverse;
                Vector3 center = contacts ? obstacle.ContactCenter : obstacle.Center;
                ArmShell upperShell = arm.UpperShell;
                if (obstacle.Visual)
                {
                    // 肩壳与胸壳在安装处相接，上臂离开肩壳后才检测可见包围盒。
                    upperShell.Start = Mathf.Max(upperShell.Start, arm.UpperLength * 0.4f);
                    upperShell.End = arm.UpperLength;
                    upperShell.Radius = 0f;
                }
                if (ArmShellHitsBox(upperShell, inverse * (shoulder - center), inverse * upper, obstacle.Extents)
                    || ArmShellHitsBox(arm.LowerShell, inverse * (pose.Elbow - center), inverse * lower, obstacle.Extents)
                    || ArmShellHitsBox(arm.HandShell, inverse * (pose.Wrist - center), inverse * lower, obstacle.Extents))
                    return false;
            }
            return true;
        }

        private static bool ArmShellHitsBox(ArmShell shell, Vector3 origin, Vector3 direction, Vector3 box)
        {
            if (shell.End <= shell.Start)
                return false;

            float first = shell.Start;
            float last = shell.End;
            Vector3 extents = box + Vector3.one * shell.Radius;
            for (int axis = 0; axis < 3; axis++)
            {
                float offset = origin[axis];
                float slope = direction[axis];
                float extent = extents[axis];
                if (Mathf.Abs(slope) < Epsilon)
                {
                    if (Mathf.Abs(offset) > extent)
                        return false;
                    continue;
                }
                float a = (-extent - offset) / slope;
                float b = (extent - offset) / slope;
                first = Mathf.Max(first, Mathf.Min(a, b));
                last = Mathf.Min(last, Mathf.Max(a, b));
                if (first > last)
                    return false;
            }
            return true;
        }

        private void LateUpdate()
        {
            if (physicsBody == null || player == null)
                return;
            if (player.IsRagdoll)
            {
                if (usesTorsoBones)
                {
                    float settle = 1f - Mathf.Exp(-Time.deltaTime * Mathf.Sqrt(Mathf.Max(Epsilon, gravityMagnitude)
                        / Mathf.Max(Epsilon, StandingBodyClearance)));
                    RelaxTorsoBone(pelvisBone, settle);
                    RelaxTorsoBone(abdomenBone, settle);
                    RelaxTorsoBone(chestBone, settle);
                    RelaxTorsoBone(neckBone, settle);
                    if (player.Head != null && player.IsConnected(player.Head) && parts.TryGetValue(player.Head, out Part head))
                        MatchRagdollNeck(head);
                }
                return;
            }
            if (!hasBodyPose)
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

        private static void RelaxTorsoBone(TorsoBone bone, float blend)
        {
            bone.Transform.SetLocalPositionAndRotation(Vector3.Lerp(bone.Transform.localPosition, bone.RestPosition, blend),
                Quaternion.Slerp(bone.Transform.localRotation, bone.RestRotation, blend));
        }

        private void MatchRagdollNeck(Part head)
        {
            Quaternion rest = body.rotation * neckBone.BodyRotation;
            Quaternion fromHead = head.Limb.transform.rotation * Quaternion.Inverse(head.Rotation) * neckBone.BodyRotation;
            Quaternion neckRotation = Quaternion.Slerp(rest, fromHead, 0.5f);
            Vector3 headAnchor = head.Limb.transform.position + head.Limb.transform.rotation * head.AnchorOffset;
            Vector3 neckToHead = Vector3.Scale(head.Socket - neckBone.BodyPosition, body.lossyScale);
            Vector3 neckPosition = headAnchor - neckRotation * Quaternion.Inverse(neckBone.BodyRotation) * neckToHead;
            neckBone.Transform.SetPositionAndRotation(neckPosition, neckRotation);
        }

        public void ResetBodyPresentation() => ResetBodyPresentation(false);

        internal void ResetBodyPresentation(bool preserveTorsoPose)
        {
            hasBodyPose = false;
            hipReaction = default;
            trunkReaction = default;
            headReaction = default;
            gazePose = GazePose.Neutral;
            physicsHipYaw = Quaternion.identity;
            physicsHipOffset = Vector3.zero;
            LocalCenterOfMass = bodyMassCenter;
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
            foreach (Leg leg in legs)
            {
                if (leg != null)
                    leg.HasSolvedPose = false;
            }
            foreach (Part part in activeParts)
                RestorePartInterpolation(part);
            if (usesTorsoBones)
            {
                if (!preserveTorsoPose)
                {
                    pelvisBone.Restore();
                    abdomenBone.Restore();
                    chestBone.Restore();
                    neckBone.Restore();
                }
                return;
            }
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
            Vector3 massPoint = LimbMassPoint(limb);
            var part = new Part
            {
                Limb = limb,
                Parent = parent,
                Position = body.InverseTransformPoint(node.position),
                Rotation = Quaternion.Inverse(body.rotation) * node.rotation,
                Socket = body.InverseTransformPoint(socket),
                BodyMassPoint = body.InverseTransformPoint(massPoint),
                MassPointOffset = Quaternion.Inverse(node.rotation) * (massPoint - node.position),
                AnchorOffset = Quaternion.Inverse(node.rotation) * (anchor - node.position),
                Interpolation = limb.Body.interpolation
            };
            if (limb is FootLimb)
                MeasureFoot(limb, part.Socket, out part.Sole, out part.Toe);
            return part;
        }

        private static Vector3 LimbMassPoint(Limb limb)
        {
            if (!limb.Body.automaticCenterOfMass)
                return limb.Body.worldCenterOfMass;

            Vector3 moment = Vector3.zero;
            float totalVolume = 0f;
            // 运动学肢体关闭碰撞时，刚体可能把关节原点当成质心。使用装配的碰撞形状。
            foreach (Collider collider in limb.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.gameObject.activeInHierarchy || collider.isTrigger
                    || collider.GetComponentInParent<Rigidbody>(true) != limb.Body)
                    continue;
                Vector3 center;
                float volume;
                switch (collider)
                {
                    case BoxCollider box:
                        center = box.center;
                        volume = box.size.x * box.size.y * box.size.z;
                        break;
                    case SphereCollider sphere:
                        center = sphere.center;
                        volume = 4f / 3f * Mathf.PI * sphere.radius * sphere.radius * sphere.radius;
                        break;
                    case CapsuleCollider capsule:
                        center = capsule.center;
                        float radius = capsule.radius;
                        volume = Mathf.PI * radius * radius * (Mathf.Max(0f, capsule.height - 2f * radius) + 4f / 3f * radius);
                        break;
                    default:
                        continue;
                }
                Vector3 scale = collider.transform.lossyScale;
                volume *= Mathf.Abs(scale.x * scale.y * scale.z);
                moment += collider.transform.TransformPoint(center) * volume;
                totalVolume += volume;
            }
            return totalVolume > 0f ? moment / totalVolume : limb.Body.worldCenterOfMass;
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
            Vector3 thighDirection = bodyInverse * (knee - hip);
            Vector3 shinDirection = bodyInverse * (ankle - knee);
            Vector3 hinge = KneeHinge(Quaternion.identity, bodyInverse * (ankle - hip).normalized);
            return new Leg
            {
                Thigh = thigh,
                Shin = shin,
                Foot = foot,
                ThighBindFrame = LegSegmentFrame(thighDirection, hinge),
                ShinBindFrame = LegSegmentFrame(shinDirection, hinge),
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
                        MeshExtents = Vector3.Scale(bounds, node.lossyScale),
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

        private static float ReachError(Leg leg, Vector3 hip, FootPose foot)
        {
            float distance = Vector3.Distance(hip, foot.Ankle);
            float minimumDistance = Mathf.Abs(leg.ThighLength - leg.ShinLength);
            return Mathf.Max(0f, Mathf.Max(distance - foot.MaximumDistance, minimumDistance - distance));
        }

        private static bool Fits(Leg leg, Vector3 hip, FootPose foot, float tolerance) =>
            ReachError(leg, hip, foot) <= tolerance;

        private bool PreservesFootReach(Leg leg, FootPose foot, Vector3 offset, Quaternion yaw) =>
            ReachError(leg, PresentPoint(leg.Thigh.Socket, offset, yaw), foot)
                <= ReachError(leg, SolvePoint(leg.Thigh.Socket), foot) + Epsilon;

        private bool FeetFit(Leg left, FootPose leftFoot, Leg right, FootPose rightFoot, Vector3 offset, Quaternion yaw)
        {
            if (left != null && !PreservesFootReach(left, leftFoot, offset, yaw)
                || right != null && !PreservesFootReach(right, rightFoot, offset, yaw))
                return false;

            for (int side = 2; side < legs.Count; side++)
            {
                Leg leg = GetLeg(side);
                LegTarget target = ExtraTarget(side);
                if (leg != null && target.Valid && target.Planted && !PreservesFootReach(leg,
                    GetFootPose(leg, target.Sole, target.Rotation, 0f), offset, yaw))
                    return false;
            }
            return true;
        }

        private void LimitBodyPose(Leg left, FootPose leftFoot, Leg right, FootPose rightFoot,
            Vector3 hipCenter, ref Vector3 offset, ref Quaternion yaw)
        {
            if (FeetFit(left, leftFoot, right, rightFoot, offset, yaw))
                return;

            // 已锁脚可能正准备离地。允许让它更接近可达区的髋转，只裁掉额外的拉伸。
            float lower = 0f;
            float upper = 1f;
            for (int i = 0; i < 8; i++)
            {
                float middle = (lower + upper) * 0.5f;
                Quaternion candidate = Quaternion.Slerp(Quaternion.identity, yaw, middle);
                if (FeetFit(left, leftFoot, right, rightFoot, hipCenter - candidate * hipCenter, candidate))
                    lower = middle;
                else
                    upper = middle;
            }
            yaw = Quaternion.Slerp(Quaternion.identity, yaw, lower);
            offset = hipCenter - yaw * hipCenter;
        }

        private void PoseLeg(Leg leg, FootPose foot, Vector3 offset, Quaternion hipYaw, Quaternion facing)
        {
            Vector3 hip = PresentPoint(leg.Thigh.Socket, offset, hipYaw);
            ResolveLeg(leg, foot, hip, facing, out Vector3 knee, out Vector3 ankle, out Vector3 hinge);
            if (output == PoseOutput.Contacts)
            {
                leg.SolvedHip = hip;
                leg.SolvedSole = ankle + foot.Rotation * leg.SoleFromAnkle;
                leg.HasSolvedPose = true;
            }
            Quaternion thigh = LegSegmentFrame(knee - hip, hinge) * Quaternion.Inverse(leg.ThighBindFrame);
            Quaternion shin = LegSegmentFrame(ankle - knee, hinge) * Quaternion.Inverse(leg.ShinBindFrame);
            SetAtAnchor(leg.Thigh, hip, thigh * leg.Thigh.Rotation);
            SetAtAnchor(leg.Shin, knee, shin * leg.Shin.Rotation);
            SetAtAnchor(leg.Foot, ankle, foot.Rotation);
        }

        private static void ResolveLeg(Leg leg, FootPose foot, Vector3 hip, Quaternion frame,
            out Vector3 knee, out Vector3 ankle, out Vector3 hinge)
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
            hinge = KneeHinge(frame, axis);
            knee = hip + along * axis + Vector3.Cross(axis, hinge) * perpendicular;
        }

        private static Vector3 KneeHinge(Quaternion frame, Vector3 legAxis)
        {
            // 随腿轴倾斜调整屈膝平面，髋骨的摆转只带动腿根位置。
            Vector3 down = frame * Vector3.down;
            Vector3 right = frame * Vector3.right;
            if (Vector3.Dot(down, legAxis) < -1f + Epsilon)
                return Vector3.ProjectOnPlane(right, legAxis).normalized;
            return Quaternion.FromToRotation(down, legAxis) * right;
        }

        private static Quaternion LegSegmentFrame(Vector3 direction, Vector3 hinge) =>
            Quaternion.LookRotation(direction, hinge);

        private bool SetAtAnchor(Part part, Vector3 anchor, Quaternion rotation) =>
            MovePart(part, anchor - rotation * part.AnchorOffset, rotation);

        private bool MovePart(Part part, Vector3 position, Quaternion rotation)
        {
            if (part.Limb == null || !part.Limb.isActiveAndEnabled || !part.Limb.Body.isKinematic)
                return false;

            Rigidbody limbBody = part.Limb.Body;
            if (output == PoseOutput.Contacts)
            {
                part.SolvedMassPoint = position - solvePosition + rotation * part.MassPointOffset;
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
