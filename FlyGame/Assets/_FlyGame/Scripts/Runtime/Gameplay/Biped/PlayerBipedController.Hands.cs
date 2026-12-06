using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    public sealed partial class PlayerBipedController
    {
        private sealed class HandReach
        {
            internal HandLimb Limb;
            internal Vector3 Position;
            internal Vector3 Velocity;
            internal BipedGround.Contact Grip;
        }

        private struct ArmChain
        {
            internal HandLimb Hand;
            internal ArmLimb Upper;
            internal Vector3 Shoulder;
            internal Vector3 Wrist;
            internal float Reach;
            internal float Mass;
        }

        private struct RecoveryContact
        {
            internal ArmChain Arm;
            internal Vector3 Normal;
            internal float Force;
        }

        private readonly List<HandReach> hands = new List<HandReach>();
        private readonly RaycastHit[] handHits = new RaycastHit[32];
        private readonly Collider[] handOverlaps = new Collider[32];
        private readonly List<RecoveryContact> recoveryContacts = new List<RecoveryContact>();
        private readonly Dictionary<HandLimb, Collider[]> handShapes = new Dictionary<HandLimb, Collider[]>();
        private bool leftHandHeld;
        private bool rightHandHeld;
        private bool recoveringWithHands;
        private bool recoveryHadSupport;

        public int HandContactCount
        {
            get
            {
                if (player != null && player.IsRagdoll)
                    return recoveryContacts.Count;

                int count = 0;
                foreach (HandReach hand in hands)
                    if (hand.Grip.IsValid)
                        count++;
                return count;
            }
        }

        public void SetHandInput(bool left, bool right, Vector3 cameraDirection, bool lookEnabled)
        {
            leftHandHeld = left;
            rightHandHeld = right;
            upperLookDirection = cameraDirection.normalized;
            upperLookActive = lookEnabled;
        }

        private void UpdateHands(float dt, out Vector3? leftHand, out Vector3? rightHand)
        {
            int slots = Mathf.Max(2, pose.ArmSlotCount);
            while (hands.Count < slots)
                hands.Add(new HandReach());
            for (int i = slots; i < hands.Count; i++)
                ResetHand(hands[i]);

            leftHand = UpdateHand(0, dt);
            rightHand = UpdateHand(1, dt);
            for (int i = 2; i < slots; i++)
                pose.SetAdditionalHandTarget(i, UpdateHand(i, dt));
        }

        private Vector3? UpdateHand(int side, float dt)
        {
            HandReach hand = hands[side];
            if (!pose.TryGetArmGeometry(side, out Vector3 shoulder, out Vector3 wrist, out Vector3 forearm,
                out float reach, out float mass))
            {
                ResetHand(hand);
                return null;
            }

            bool left = side == 0 || (side > 1
                && Vector3.Dot(shoulder - body.position, body.rotation * Vector3.right) < 0f);
            bool held = left ? leftHandHeld : rightHandHeld;
            if ((!held && hand.Limb == null) || !TryDescribeArm(pose.GetArmHand(side), out ArmChain arm))
            {
                ResetHand(hand);
                return null;
            }

            Vector3 shoulderVelocity = body.GetPointVelocity(shoulder);
            if (hand.Limb != arm.Hand)
            {
                ResetHand(hand);
                hand.Limb = arm.Hand;
                hand.Position = wrist;
                hand.Velocity = shoulderVelocity;
            }

            float armForce = HandForceLimit(mass, reach);
            float massAtWrist = Mathf.Max(0.001f, mass);
            float acceleration = armForce / massAtWrist;
            float frequency = Mathf.Sqrt(acceleration / Mathf.Max(0.001f, reach));
            ReadHandShape(arm.Hand, reach, out float radius, out float palmLength);
            Vector3 aim = upperLookDirection.sqrMagnitude > 0f ? upperLookDirection : fore;
            Vector3 target = shoulder + aim * reach;
            if (!held)
            {
                hand.Grip = default;
                if (!pose.TryGetRestHandTarget(side, out target))
                    target = shoulder - Up * reach;
            }

            target = pose.ConstrainHandTarget(side, shoulder, target, out _);
            if (hand.Grip.IsValid)
            {
                hand.Grip.Sample(out Vector3 point, out Vector3 normal, out Vector3 surfaceVelocity);
                if (TryReachGrip(side, shoulder, forearm, point, normal, radius, palmLength, out Vector3 anchoredWrist))
                {
                    Vector3 span = anchoredWrist - shoulder;
                    Vector3 direction = span.normalized;
                    float extension = span.magnitude - pose.ArmMinimumReach(side);
                    float separating = Vector3.Dot(surfaceVelocity - shoulderVelocity, direction);
                    float tension = massAtWrist * Vector3.Dot(HandDrive(direction * extension,
                        direction * -separating, frequency, dt), direction);
                    Vector3 pull = direction * Mathf.Clamp(tension, -armForce, armForce);
                    float compression = Vector3.Dot(anchoredWrist - target, normal);
                    if (compression > 0f && IsHandSupportNormal(normal))
                    {
                        Vector3 surfaceRelative = shoulderVelocity - surfaceVelocity;
                        Vector3 load = HandDrive(normal * compression,
                            Vector3.Project(surfaceRelative, normal), frequency, dt) * massAtWrist;
                        pull = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(pull, normal)
                            + normal * Mathf.Max(0f, Vector3.Dot(load, normal)), armForce);
                    }
                    body.AddForceAtPosition(pull, shoulder, ForceMode.Force);
                    Rigidbody targetBody = hand.Grip.Collider.attachedRigidbody;
                    if (targetBody != null && !targetBody.isKinematic)
                        targetBody.AddForceAtPosition(-pull, point, ForceMode.Force);
                    hand.Position = anchoredWrist;
                    hand.Velocity = surfaceVelocity;
                    return hand.Position;
                }
                hand.Grip = default;
            }

            Vector3 drive = HandDrive(target - hand.Position, hand.Velocity - shoulderVelocity, frequency, dt)
                - GravityAcceleration;
            hand.Velocity += (Vector3.ClampMagnitude(drive, acceleration) + GravityAcceleration) * dt;
            Vector3 intended = hand.Position + hand.Velocity * dt;
            Vector3 next = pose.ConstrainHandTarget(side, shoulder, intended, out Vector3 nextForearm);
            Vector3 blocked = intended - next;
            if (blocked.sqrMagnitude > 0.000001f)
            {
                Vector3 axis = blocked.normalized;
                hand.Velocity -= axis * Mathf.Max(0f, Vector3.Dot(hand.Velocity - shoulderVelocity, axis));
            }

            if (held && TryGrab(wrist + forearm * palmLength, next + nextForearm * palmLength,
                radius, out BipedGround.Contact grip))
            {
                grip.Sample(out Vector3 point, out Vector3 normal, out Vector3 surfaceVelocity);
                if (TryReachGrip(side, shoulder, nextForearm, point, normal, radius, palmLength, out Vector3 anchoredWrist))
                {
                    hand.Grip = grip;
                    hand.Velocity = surfaceVelocity;
                    next = anchoredWrist;
                }
            }

            hand.Position = next;
            if (!held && (target - next).sqrMagnitude <= ContactSkin * ContactSkin)
            {
                ResetHand(hand);
                return null;
            }
            return hand.Position;
        }

        private bool TryReachGrip(int side, Vector3 shoulder, Vector3 forearm, Vector3 point, Vector3 normal,
            float radius, float palmLength, out Vector3 wrist)
        {
            Vector3 palmTarget = point + normal * radius;
            wrist = pose.ConstrainHandTarget(side, shoulder, palmTarget - forearm * palmLength, out forearm);
            wrist = pose.ConstrainHandTarget(side, shoulder, palmTarget - forearm * palmLength, out forearm);
            Vector3 separation = wrist + forearm * palmLength - point;
            float contactDistance = radius + ContactSkin;
            return Vector3.Dot(separation, normal) >= 0f && separation.sqrMagnitude <= contactDistance * contactDistance;
        }

        private bool BeginHandRecovery()
        {
            if (!player.IsRagdoll || !HasRecoveryArms())
                return false;
            recoveringWithHands = true;
            recoveryHadSupport = false;
            return true;
        }

        private bool HasRecoveryArms()
        {
            foreach (Limb limb in player.Limbs)
                if (TryDescribeArm(limb, out _))
                    return true;
            return false;
        }

        private bool UpdateHandRecovery(float dt)
        {
            recoveryContacts.Clear();
            if (!recoveringWithHands)
                return false;

            float gravity = GravityAcceleration.magnitude;
            if (gravity <= 0f || !TryFindHandSurface(body.worldCenterOfMass + Up * ContactSkin, -Up,
                    settings.RecoveryGroundDistance + ContactSkin, 0f, out RaycastHit floor, true))
                return false;

            Rigidbody surface = floor.rigidbody;
            Vector3 surfaceVelocity = surface != null ? surface.GetPointVelocity(floor.point) : Vector3.zero;
            float height = Vector3.Dot(body.position - floor.point, Up);
            float upwardSpeed = Vector3.Dot(body.velocity - surfaceVelocity, Up);
            float standingHeight = Mathf.Max(ContactSkin, pose.StandingBodyClearance);
            float crouchRoom = Mathf.Max(pose.CrouchDepth(0), pose.CrouchDepth(1));
            float settleHeight = Mathf.Max(ContactSkin, standingHeight - crouchRoom);
            float foldedRoom = Mathf.Max(pose.FullFoldDepth(0), pose.FullFoldDepth(1));
            float feetCanTakeOverHeight = Mathf.Max(ContactSkin, standingHeight - foldedRoom);
            Vector3 bodyUp = body.rotation * Vector3.up;
            float alignment = Vector3.Dot(bodyUp, Up);
            float allowedTilt = Mathf.Clamp(settings.MaximumSlope, 0f, 89f) * Mathf.Deg2Rad;
            float upward = Mathf.Max(0f, upwardSpeed);
            float apex = height + upward * upward / (2f * gravity);
            if (recoveryHadSupport && alignment >= Mathf.Cos(allowedTilt) && upwardSpeed >= 0f
                && apex >= feetCanTakeOverHeight)
            {
                recoveringWithHands = false;
                return true;
            }

            int arms = 0;
            foreach (Limb limb in player.Limbs)
            {
                if (!TryDescribeArm(limb, out ArmChain arm) || arm.Hand.Body.isKinematic)
                    continue;
                arms++;
                PrepareRecoveryContact(arm, dt);
            }
            if (arms == 0)
            {
                recoveringWithHands = false;
                return false;
            }
            if (recoveryContacts.Count == 0)
                return false;
            recoveryHadSupport = true;

            float missingHeight = Mathf.Max(0f, settleHeight - height);
            float desiredSpeed = Mathf.Sqrt(2f * gravity * missingHeight);
            float totalMass = Mathf.Max(body.mass, pose.ConnectedMass);
            float availableForce = 0f;
            foreach (RecoveryContact contact in recoveryContacts)
                availableForce += contact.Force;
            float frequency = Mathf.Sqrt(Mathf.Max(gravity, availableForce / totalMass) / standingHeight);
            float upwardForce = totalMass
                * Mathf.Max(0f, gravity + frequency * (desiredSpeed - upwardSpeed));
            Vector3 axis = Vector3.Cross(bodyUp, Up);
            float angle = Mathf.Atan2(axis.magnitude, alignment);
            if (axis.sqrMagnitude < 0.000001f && alignment < 0f)
                axis = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Up);
            axis.Normalize();
            float correction = frequency * frequency * angle - 2f * frequency * Vector3.Dot(body.angularVelocity, axis);
            Quaternion inertiaFrame = body.rotation * body.inertiaTensorRotation;
            Vector3 localAxis = Quaternion.Inverse(inertiaFrame) * axis;
            float inertia = Vector3.Dot(localAxis, Vector3.Scale(body.inertiaTensor, localAxis));
            float loadPerArm = upwardForce / recoveryContacts.Count;
            float torquePerArm = inertia * correction / recoveryContacts.Count;

            foreach (RecoveryContact contact in recoveryContacts)
            {
                float press = Mathf.Min(contact.Force, loadPerArm / Mathf.Max(0.01f, Vector3.Dot(contact.Normal, Up)));
                Vector3 force = contact.Normal * press;
                ApplyArmPair(contact.Arm, -force);
                float torqueLimit = press * contact.Arm.Reach;
                Vector3 pressMoment = Vector3.Cross(contact.Arm.Shoulder - body.worldCenterOfMass, force);
                Vector3 torque = Vector3.ClampMagnitude(axis * torquePerArm - pressMoment, torqueLimit);
                body.AddTorque(torque, ForceMode.Force);
                contact.Arm.Upper.Body.AddTorque(-torque, ForceMode.Force);
            }
            return false;
        }

        private void PrepareRecoveryContact(ArmChain arm, float dt)
        {
            ReadHandShape(arm.Hand, arm.Reach, out float radius, out _);
            Rigidbody hand = arm.Hand.Body;
            Vector3 palm = hand.worldCenterOfMass;
            if (!TryFindHandSurface(palm + Up * radius, -Up, arm.Reach + radius, 0f, out RaycastHit hit, true))
                return;

            float gap = PalmGap(arm.Hand, hit.point);
            Vector3 target = arm.Wrist - hit.normal * gap;
            if ((target - arm.Shoulder).magnitude > arm.Reach + ContactSkin)
            {
                if (!TryFindHandSurface(arm.Shoulder + Up * radius, -Up, arm.Reach + radius,
                        0f, out hit, true))
                    return;
                target = hit.point + hit.normal * radius;
                if ((target - arm.Shoulder).magnitude > arm.Reach + ContactSkin)
                    return;
                gap = PalmGap(arm.Hand, hit.point);
            }

            Rigidbody floor = hit.rigidbody;
            Vector3 floorVelocity = floor != null ? floor.GetPointVelocity(hit.point) : Vector3.zero;
            float maximumForce = HandForceLimit(arm.Mass, arm.Reach);
            float effectiveMass = Mathf.Max(0.001f, hand.mass);
            float frequency = Mathf.Sqrt(maximumForce / (effectiveMass * Mathf.Max(0.001f, arm.Reach)));
            Vector3 relativeVelocity = hand.GetPointVelocity(arm.Wrist) - floorVelocity;
            Vector3 accelerate = HandDrive(target - arm.Wrist, relativeVelocity, frequency, dt);
            Vector3 muscle = Vector3.ClampMagnitude(accelerate * effectiveMass, maximumForce);
            ApplyArmPair(arm, muscle);

            if (gap <= ContactSkin + Mathf.Max(0f, -Vector3.Dot(relativeVelocity, hit.normal)) * dt)
                recoveryContacts.Add(new RecoveryContact { Arm = arm, Force = maximumForce, Normal = hit.normal });
        }

        private float PalmGap(HandLimb hand, Vector3 point)
        {
            float gap = float.PositiveInfinity;
            foreach (Collider shape in GetHandShapes(hand))
                if (shape != null && shape.enabled && shape.attachedRigidbody == hand.Body)
                    gap = Mathf.Min(gap, Vector3.Distance(point, shape.ClosestPoint(point)));
            return float.IsPositiveInfinity(gap) ? Vector3.Distance(point, hand.Body.worldCenterOfMass) : gap;
        }

        private bool TryDescribeArm(Limb limb, out ArmChain arm)
        {
            arm = default;
            if (!(limb is HandLimb hand) || !player.IsConnected(hand)
                || !(hand.ConnectedLimb is ArmLimb lower) || lower.Segment != LimbSegment.Lower
                || !(lower.ConnectedLimb is ArmLimb upper) || upper.Segment != LimbSegment.Upper
                || hand.Joint == null || lower.Joint == null || upper.Joint == null)
                return false;

            Vector3 shoulder = JointPoint(upper);
            Vector3 wrist = JointPoint(hand);
            Vector3 elbow = JointPoint(lower);
            float upperLength = Vector3.Distance(shoulder, elbow);
            float lowerLength = Vector3.Distance(elbow, wrist);
            float reach = upperLength + lowerLength;
            if (reach <= 0.001f)
                return false;

            arm = new ArmChain
            {
                Hand = hand, Upper = upper, Shoulder = shoulder, Wrist = wrist,
                Reach = reach,
                Mass = hand.Body.mass + lower.Body.mass + upper.Body.mass
            };
            return true;
        }

        private static Vector3 JointPoint(Limb limb) => limb.Body.position
            + limb.Body.rotation * Vector3.Scale(limb.Joint.anchor, limb.transform.lossyScale);

        private static void ApplyArmPair(ArmChain arm, Vector3 force)
        {
            arm.Hand.Body.AddForceAtPosition(force, arm.Wrist, ForceMode.Force);
            Rigidbody upper = arm.Upper.Body;
            upper.AddForceAtPosition(-force, arm.Shoulder, ForceMode.Force);
            upper.AddTorque(Vector3.Cross(arm.Shoulder - arm.Wrist, force), ForceMode.Force);
        }

        private float HandForceLimit(float mass, float reach)
        {
            float force = 0f;
            float density = 0f;
            for (int side = 0; side < feet.Length; side++)
            {
                if (!pose.TryGetLeg(side, out _, out float length, out float legMass) || length <= 0f)
                    continue;
                force += settings.LegForce(side);
                density += legMass / length;
            }
            // 用腿的单位线密度承力估算手臂肌力。只有手臂时以角色总重量作为承力标尺。
            return density > 0f ? force / density * mass / Mathf.Max(0.001f, reach)
                : Mathf.Max(pose.ConnectedMass, mass) * GravityAcceleration.magnitude;
        }

        private Collider[] GetHandShapes(HandLimb hand)
        {
            if (!handShapes.TryGetValue(hand, out Collider[] shapes))
            {
                shapes = hand.GetComponentsInChildren<Collider>(true);
                handShapes.Add(hand, shapes);
            }
            return shapes;
        }

        private void ReadHandShape(HandLimb hand, float reach, out float radius, out float palmLength)
        {
            Vector3 wrist = JointPoint(hand);
            radius = Mathf.Max(0.001f, ContactSkin);
            palmLength = 0f;
            foreach (Collider shape in GetHandShapes(hand))
            {
                if (shape == null || shape.attachedRigidbody != hand.Body)
                    continue;
                Vector3 scale = shape.transform.lossyScale;
                scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                Vector3 center = Vector3.zero;
                float width = 0f;
                if (shape is BoxCollider box)
                {
                    Vector3 size = Vector3.Scale(box.size, scale);
                    width = Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.5f;
                    center = box.center;
                }
                else if (shape is SphereCollider sphere)
                {
                    width = sphere.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                    center = sphere.center;
                }
                else if (shape is CapsuleCollider capsule)
                {
                    int axis = capsule.direction;
                    width = capsule.radius * Mathf.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);
                    center = capsule.center;
                }

                if (width <= 0f)
                    continue;
                radius = Mathf.Max(radius, width);
                palmLength = Mathf.Max(palmLength, Vector3.Distance(wrist, shape.transform.TransformPoint(center)));
            }
            radius = Mathf.Min(reach, radius);
            palmLength = Mathf.Min(reach, palmLength);
        }

        private static Vector3 HandDrive(Vector3 displacement, Vector3 relativeVelocity, float frequency, float dt)
        {
            float step = frequency * dt;
            return (displacement * (frequency * frequency) - relativeVelocity * (frequency * (2f + step)))
                / ((1f + step) * (1f + step));
        }

        private bool TryGrab(Vector3 from, Vector3 to, float radius, out BipedGround.Contact contact)
        {
            Vector3 travel = to - from;
            if (travel.sqrMagnitude > 0.000001f && TryFindHandSurface(from, travel.normalized,
                    travel.magnitude, radius, out RaycastHit hit, false))
            {
                contact = new BipedGround.Contact(hit.collider, hit.point, hit.normal);
                return true;
            }

            contact = default;
            float nearest = float.PositiveInfinity;
            int count = Physics.OverlapSphereNonAlloc(to, radius, handOverlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = handOverlaps[i];
                if (collider == null || collider.transform.IsChildOf(transform))
                    continue;
                Vector3 point = collider.ClosestPoint(to);
                Vector3 outward = to - point;
                float distance = outward.sqrMagnitude;
                if (distance <= 0.000001f || distance >= nearest)
                    continue;
                nearest = distance;
                contact = new BipedGround.Contact(collider, point, outward.normalized);
            }
            return contact.IsValid;
        }

        private bool TryFindHandSurface(Vector3 start, Vector3 direction, float distance, float radius,
            out RaycastHit best, bool supportOnly)
        {
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(start, radius, direction, handHits, distance, ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(start, direction, handHits, distance, settings.GroundLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            best = default;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = handHits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.distance >= nearest
                    || (supportOnly && !IsHandSupportNormal(hit.normal)))
                    continue;
                nearest = hit.distance;
                best = hit;
            }
            return best.collider != null;
        }

        private bool IsHandSupportNormal(Vector3 normal) => Vector3.Dot(normal, Up)
            >= Mathf.Cos(Mathf.Clamp(settings.MaximumSlope, 0f, 89f) * Mathf.Deg2Rad);

        private void ReleaseHandContacts()
        {
            leftHandHeld = rightHandHeld = false;
            recoveringWithHands = false;
            recoveryHadSupport = false;
            recoveryContacts.Clear();
            handShapes.Clear();
            foreach (HandReach hand in hands)
                ResetHand(hand);
        }

        private static void ResetHand(HandReach hand)
        {
            hand.Limb = null;
            hand.Grip = default;
        }
    }
}
