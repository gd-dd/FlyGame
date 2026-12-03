using UnityEngine;

namespace FlyGame.Characters
{
    internal sealed class BipedGround
    {
        internal enum ProbeKind
        {
            Fan,
            Target,
            Normal,
            SupportPlane
        }

#if UNITY_EDITOR
        internal struct Probe
        {
            internal ProbeKind Kind;
            internal Vector3 Origin;
            internal Vector3 End;
            internal float HitDistance;
            internal float RejectedDistance;
        }

        // Two free feet can search for predicted goals and actual contacts in the same physics step.
        private Probe[] probes;
        internal int ProbeCount { get; private set; }
        internal Probe GetProbe(int index) => probes[index];

        internal void BeginDebugStep(bool record)
        {
            ProbeCount = 0;
            if (record)
                probes ??= new Probe[64];
            else
                probes = null;
        }
#endif

        internal struct Contact
        {
            internal Collider Collider;
            private Rigidbody body;
            private Vector3 localPoint;
            private Vector3 localNormal;

            internal bool IsValid => Collider != null && Collider.enabled && Collider.gameObject.activeInHierarchy;

            internal Contact(Collider collider, Vector3 point, Vector3 normal)
            {
                Collider = collider;
                body = collider.attachedRigidbody;
                if (body != null)
                {
                    Quaternion inverse = Quaternion.Inverse(body.rotation);
                    localPoint = inverse * (point - body.position);
                    localNormal = inverse * normal;
                }
                else
                {
                    localPoint = collider.transform.InverseTransformPoint(point);
                    localNormal = collider.transform.InverseTransformDirection(normal);
                }
            }

            internal Vector3 StoreDirection(Vector3 worldDirection) => body != null
                ? Quaternion.Inverse(body.rotation) * worldDirection
                : Collider.transform.InverseTransformDirection(worldDirection);

            internal Vector3 RestoreDirection(Vector3 localDirection) => body != null
                ? body.rotation * localDirection
                : Collider.transform.TransformDirection(localDirection);

            internal void Sample(out Vector3 point, out Vector3 normal, out Vector3 velocity)
            {
                if (body != null)
                {
                    point = body.position + body.rotation * localPoint;
                    normal = body.rotation * localNormal;
                    velocity = body.GetPointVelocity(point);
                }
                else
                {
                    point = Collider.transform.TransformPoint(localPoint);
                    normal = Collider.transform.TransformDirection(localNormal);
                    velocity = Vector3.zero;
                }
            }
        }

        private readonly RaycastHit[] hits = new RaycastHit[32];

        private Vector3 up = Vector3.up;
        private Vector3 right = Vector3.right;
        private Vector3 forward = Vector3.forward;

        internal Vector3 Up
        {
            get => up;
            set
            {
                Vector3 direction = value.normalized;
                if (direction == Vector3.zero || direction == up)
                    return;

                up = direction;
                right = Vector3.ProjectOnPlane(Vector3.right, up).normalized;
                if (right == Vector3.zero)
                    right = Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
                forward = Vector3.Cross(right, up);
            }
        }

        internal bool TryFind(Transform owner, BipedSettings settings, Vector3 hip, Vector3 preferred,
            out Contact contact, out Vector3 point, out Vector3 normal, bool preferTarget = false, bool sampleTargetPoint = false)
        {
            contact = default;
            point = default;
            normal = up;
            float bestScore = float.PositiveInfinity;
            float minimumNormal = MinimumSupportNormal(settings.MaximumSlope);
            int count = Mathf.Max(1, settings.ProbeCount);
            for (int sample = 0; sample < count; sample++)
            {
                float angle = sample * (Mathf.PI * 2f / Mathf.Max(1, count - 1));
                Vector3 offset = sample == 0 ? Vector3.zero
                    : (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * settings.ProbeRadius;
                Vector3 target = preferred + offset;
                Vector3 direction = target - hip;
                direction -= up * Mathf.Max(0f, Vector3.Dot(direction, up) + 0.10f);
                if (!TryHit(owner, settings, hip, direction.normalized, settings.ProbeDistance, minimumNormal,
                        ProbeKind.Fan, out RaycastHit hit))
                    continue;

                float score = Vector3.ProjectOnPlane(hit.point - preferred, up).sqrMagnitude;
                if (!preferTarget)
                    score += (hit.point - hip).sqrMagnitude * 0.06f;
                score += StepPenalty(hit.point - preferred, settings.StepHeight);
                if (score >= bestScore)
                    continue;

                bestScore = score;
                point = hit.point;
                normal = hit.normal;
                contact = new Contact(hit.collider, point, normal);
            }

            if (!contact.IsValid)
                return false;

            // Slanted casts establish which surface the leg can reach. Sample that surface at
            // the intended horizontal position so a compressed pelvis does not shorten the step.
            Vector3 aboveTarget = preferred + up * Vector3.Dot(hip - preferred, up);
            if (sampleTargetPoint && TryHit(owner, settings, aboveTarget, -up, settings.ProbeDistance,
                    minimumNormal, ProbeKind.Target, out RaycastHit atTarget)
                && atTarget.collider == contact.Collider
                && StepPenalty(atTarget.point - preferred, settings.StepHeight) <= bestScore)
            {
                point = atTarget.point;
                normal = atTarget.normal;
            }

            normal = SampleNormal(owner, settings, contact.Collider, point, normal, minimumNormal);
            contact = new Contact(contact.Collider, point, normal);
            return true;
        }

        internal bool TryFindLanding(Transform owner, BipedSettings settings, Vector3 hipAtLanding, float reach,
            Vector3 preferred, out Contact contact, out Vector3 point, out Vector3 normal)
        {
            if (!TryFind(owner, settings, hipAtLanding, preferred, out contact, out point, out normal,
                    preferTarget: true, sampleTargetPoint: true))
            {
                return TryFindSurfaceAt(owner, settings, hipAtLanding, hipAtLanding,
                    out contact, out point, out normal);
            }

            float reachSquared = reach * reach;
            float bestDistance = (point - hipAtLanding).sqrMagnitude;
            if (bestDistance <= reachSquared)
                return true;

            float height = Vector3.Dot(hipAtLanding - point, normal);
            Vector3 center = hipAtLanding - normal * height;
            float radius = Mathf.Sqrt(Mathf.Max(0f, reachSquared - height * height));
            Vector3 limit = center + Vector3.ClampMagnitude(point - center, radius);

            // The reachable circle lies on the sampled plane. Confirm its edge against the actual terrain.
            if (TryFindSurfaceAt(owner, settings, hipAtLanding, limit,
                    out Contact edge, out Vector3 edgePoint, out Vector3 edgeNormal))
            {
                float edgeDistance = (edgePoint - hipAtLanding).sqrMagnitude;
                if (edgeDistance <= reachSquared || Mathf.Approximately(edgeDistance, reachSquared))
                {
                    contact = edge;
                    point = edgePoint;
                    normal = edgeNormal;
                    return true;
                }
                if (edgeDistance < bestDistance)
                {
                    contact = edge;
                    point = edgePoint;
                    normal = edgeNormal;
                    bestDistance = edgeDistance;
                }
            }

            // A step or gap can invalidate the edge. If the inner point is reachable,
            // approach the projected edge again until the remaining error is within contact tolerance.
            if (center == limit || !TryFindSurfaceAt(owner, settings, hipAtLanding, center,
                    out Contact inner, out Vector3 innerPoint, out Vector3 innerNormal))
                return true;

            float innerDistance = (innerPoint - hipAtLanding).sqrMagnitude;
            if (innerDistance > reachSquared)
            {
                if (innerDistance < bestDistance)
                {
                    contact = inner;
                    point = innerPoint;
                    normal = innerNormal;
                }
                return true;
            }

            contact = inner;
            point = innerPoint;
            normal = innerNormal;
            float tolerance = Mathf.Max(Vector3.kEpsilon, settings.PlacementTolerance);
            while ((limit - center).sqrMagnitude > tolerance * tolerance)
            {
                Vector3 probe = (limit + center) * 0.5f;
                if (probe == center || probe == limit)
                    break;

                if (TryFindSurfaceAt(owner, settings, hipAtLanding, probe, out Contact sample,
                        out Vector3 samplePoint, out Vector3 sampleNormal, sampleNormal: false)
                    && (samplePoint - hipAtLanding).sqrMagnitude <= reachSquared)
                {
                    center = probe;
                    contact = sample;
                    point = samplePoint;
                    normal = sampleNormal;
                }
                else
                {
                    limit = probe;
                }
            }
            normal = SampleNormal(owner, settings, contact.Collider, point, normal, MinimumSupportNormal(settings.MaximumSlope));
            contact = new Contact(contact.Collider, point, normal);
            return true;
        }

        private bool TryFindSurfaceAt(Transform owner, BipedSettings settings, Vector3 hip, Vector3 target,
            out Contact contact, out Vector3 point, out Vector3 normal, bool sampleNormal = true)
        {
            Vector3 origin = target + up * Mathf.Max(Vector3.Dot(hip - target, up), settings.StepHeight);
            return TryFindAlong(owner, settings, origin, -up, settings.ProbeDistance, ProbeKind.Target,
                out contact, out point, out normal, sampleNormal);
        }

        internal bool TryFindAlong(Transform owner, BipedSettings settings, Vector3 origin, Vector3 direction,
            float distance, ProbeKind kind, out Contact contact, out Vector3 point, out Vector3 normal,
            bool sampleNormal = true)
        {
            contact = default;
            point = default;
            normal = up;
            direction = direction.normalized;
            if (distance <= 0f || direction == Vector3.zero)
                return false;

            float minimumNormal = MinimumSupportNormal(settings.MaximumSlope);
            if (!TryHit(owner, settings, origin, direction, distance, minimumNormal, kind, out RaycastHit hit))
                return false;

            point = hit.point;
            normal = sampleNormal
                ? SampleNormal(owner, settings, hit.collider, point, hit.normal, minimumNormal)
                : hit.normal;
            contact = new Contact(hit.collider, point, normal);
            return true;
        }

        private Vector3 SampleNormal(Transform owner, BipedSettings settings, Collider collider, Vector3 point,
            Vector3 normal, float minimumNormal)
        {
            Vector3 sum = normal;
            float radius = settings.NormalSampleRadius;
            for (int sample = 0; sample < 4; sample++)
            {
                Vector3 neighbor = (sample < 2 ? right : forward) * (sample % 2 == 0 ? radius : -radius);
                if (TryHit(owner, settings, point + neighbor + up * radius, -up,
                        radius * 2f, minimumNormal, ProbeKind.Normal, out RaycastHit hit)
                    && hit.collider == collider && Vector3.Dot(hit.normal, normal) > 0.85f)
                    sum += hit.normal;
            }

            return sum.normalized;
        }

        private bool TryHit(Transform owner, BipedSettings settings, Vector3 origin, Vector3 direction, float distance,
            float minimumNormal, ProbeKind kind, out RaycastHit best)
        {
            best = default;
            if (distance <= 0f)
                return false;

            int count = Physics.RaycastNonAlloc(origin, direction, hits, distance, settings.GroundLayers,
                QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
#if UNITY_EDITOR
            bool recordProbe = probes != null && ProbeCount < probes.Length;
            float rejected = float.PositiveInfinity;
#endif
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = hits[index];
                if (hit.collider == null || hit.collider.transform.IsChildOf(owner)
                    || Vector3.Dot(hit.normal, up) < minimumNormal)
                {
#if UNITY_EDITOR
                    if (recordProbe && hit.collider != null)
                        rejected = Mathf.Min(rejected, hit.distance);
#endif
                    continue;
                }
                if (hit.distance >= nearest)
                    continue;
                best = hit;
                nearest = hit.distance;
            }
#if UNITY_EDITOR
            if (recordProbe)
            {
                probes[ProbeCount++] = new Probe
                {
                    Kind = kind,
                    Origin = origin,
                    End = origin + direction * distance,
                    HitDistance = nearest,
                    RejectedDistance = rejected
                };
            }
#endif
            return best.collider != null;
        }

        private static float MinimumSupportNormal(float slopeDegrees) =>
            Mathf.Max(0.001f, Mathf.Cos(Mathf.Clamp(slopeDegrees, 0f, 90f) * Mathf.Deg2Rad));

        private float StepPenalty(Vector3 offset, float stepHeight)
        {
            float excess = Mathf.Max(0f, Vector3.Dot(offset, up) - stepHeight);
            return excess * excess * 4f;
        }
    }
}
