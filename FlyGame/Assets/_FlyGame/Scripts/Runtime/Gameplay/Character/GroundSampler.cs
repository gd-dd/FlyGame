// 地面采样。读取球心、重力上方向、相对地速和腿长，选出本步唯一可用支点。
// 中心优先。中心落空时比较下一步的水平距离，静止时把获选触点保存到平台局部空间。
// 返回：Contact、Velocity 与回正目标供受力计算，Probes 供运行时绘制。副作用：物理查询与缓存更新。
// 位置导读：第 51 行 Sample，第 82 行 ReadGroundMotion，第 128 行 Cast，第 143 行 ChooseContact，第 169 行 UpdateAnchor。
using System;
using UnityEngine;

namespace FlyGame.Characters
{
    public struct GroundProbe
    {
        public Vector3 End;
        public Vector3 Normal;
        public Collider Surface;
        public float Distance;
        public bool Valid;
        public bool Hit => Surface != null;
        public Vector3 Velocity => Hit && Surface.attachedRigidbody != null
            ? Surface.attachedRigidbody.GetPointVelocity(End) : Vector3.zero;
    }

    internal sealed class GroundSampler
    {
        public GroundProbe[] Probes { get; private set; } = Array.Empty<GroundProbe>();
        public int Selected { get; private set; } = -1;
        public GroundProbe Contact => Selected >= 0 ? Probes[Selected] : default;
        public Rigidbody Platform => Selected >= 0 ? Contact.Surface.attachedRigidbody : null;
        public Vector3 Velocity { get; private set; }
        public Vector3 Acceleration { get; private set; }
        public bool Centering => anchor != null;
        public Vector3 Target { get; private set; }

        private Collider anchor;
        private Vector3 localPoint;
        private int anchorIndex;
        private Vector3 forward;
        private Vector3 origin;
        private Vector3 up;
        private float reach;
        private int mask;
        private Rigidbody core;

        public void Clear()
        {
            anchor = null;
            Selected = -1;
            Velocity = Acceleration = Vector3.zero;
            forward = Vector3.zero;
        }

        public void Sample(Rigidbody body, Vector3 gravityUp, float length, int layers,
            int count, float inner, float outer, bool canCenter)
        {
            core = body;
            origin = body.worldCenterOfMass;
            up = gravityUp;
            reach = length;
            mask = layers;
            if (Probes.Length != 1 + 2 * count)
            {
                Probes = new GroundProbe[1 + 2 * count];
                anchor = null;
            }

            Probes[0] = Cast(-up);
            UpdateHeading(Probes[0].Valid ? Probes[0].Velocity : Velocity);
            UpdateAnchor(canCenter);
            CastRing(1, count, inner);
            CastRing(1 + count, count, outer);
            Selected = ChooseContact();
            ReadGroundMotion();

            if (canCenter && !Centering && Selected > 0)
            {
                anchor = Contact.Surface;
                anchorIndex = Selected;
                Target = Contact.End;
                localPoint = anchor.transform.InverseTransformPoint(Target);
            }
        }

        private void ReadGroundMotion()
        {
            Rigidbody platform = Platform;
            Velocity = platform == null ? Vector3.zero : platform.velocity;
            Acceleration = Vector3.zero;
            if (platform == null)
                return;

            Vector3 spin = platform.angularVelocity;
            float halfAngle = spin.magnitude * Time.fixedDeltaTime * 0.5f;
            if (halfAngle == 0f)
                return;

            // 刚体速度对应上一物理步的位移。转盘走过一段弧，比较时取这段弧的弦速，
            // 否则每步都会把转盘上的正常位移误判成向外滑动，导致角色慢慢向圆心靠近。
            Vector3 tangent = Vector3.Cross(spin, Contact.End - platform.worldCenterOfMass);
            float chordRatio = Mathf.Sin(halfAngle) / halfAngle;
            Quaternion toMidpoint = Quaternion.AngleAxis(-halfAngle * Mathf.Rad2Deg, spin);
            Velocity += toMidpoint * tangent * chordRatio;
            Acceleration = Vector3.Cross(spin, tangent) * (chordRatio * chordRatio);
        }

        private void UpdateHeading(Vector3 surfaceVelocity)
        {
            Vector3 travel = Vector3.ProjectOnPlane(core.velocity - surfaceVelocity, up);
            forward = Vector3.ProjectOnPlane(forward, up).normalized;
            if (travel.sqrMagnitude > 0.0001f)
                forward = travel.normalized;
            if (forward == Vector3.zero)
                forward = Vector3.ProjectOnPlane(core.rotation * Vector3.forward, up).normalized;
            if (forward == Vector3.zero)
                forward = Vector3.Cross(up, core.rotation * Vector3.right).normalized;
        }

        private void CastRing(int first, int count, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            Vector3 direction = forward * Mathf.Sin(angle) - up * Mathf.Cos(angle);
            for (int i = 0; i < count; i++)
            {
                if (Centering && first + i == anchorIndex)
                    continue;
                Probes[first + i] = Cast(Quaternion.AngleAxis(360f * i / count, up) * direction);
            }
        }

        private GroundProbe Cast(Vector3 direction)
        {
            if (!Physics.Raycast(origin, direction, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore))
                return new GroundProbe { End = origin + direction * reach, Distance = reach };

            return new GroundProbe
            {
                Surface = hit.collider,
                End = hit.point,
                Normal = hit.normal,
                Distance = hit.distance,
                Valid = hit.rigidbody != core && Vector3.Dot(hit.normal, up) > 0f && hit.distance <= reach
            };
        }

        private int ChooseContact()
        {
            if (Probes[0].Valid)
                return 0;
            if (Centering)
                return anchorIndex;

            int best = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 1; i < Probes.Length; i++)
            {
                GroundProbe probe = Probes[i];
                if (!probe.Valid)
                    continue;

                Vector3 next = origin + (core.velocity - probe.Velocity) * Time.fixedDeltaTime;
                float distance = Vector3.ProjectOnPlane(probe.End - next, up).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance;
                    best = i;
                }
            }
            return best;
        }

        private void UpdateAnchor(bool canCenter)
        {
            if (!canCenter || !Centering || !anchor.enabled || !anchor.gameObject.activeInHierarchy)
            {
                anchor = null;
                return;
            }

            // 每步先验证旧触点。位置跳变只改变候选几何，绝不按位移差给角色附加速度。
            Target = anchor.transform.TransformPoint(localPoint);
            Vector3 offset = Target - origin;
            float tolerance = Physics.defaultContactOffset;
            if (Vector3.Dot(offset, up) >= 0f || offset.sqrMagnitude > reach * reach || (Probes[0].Valid &&
                (Probes[0].Surface != anchor || Vector3.ProjectOnPlane(offset, up).magnitude <= tolerance)))
            {
                anchor = null;
                return;
            }

            GroundProbe check = Cast(offset.normalized);
            if (!check.Valid || check.Surface != anchor || (check.End - Target).sqrMagnitude > tolerance * tolerance)
            {
                anchor = null;
                return;
            }
            Probes[anchorIndex] = check;
        }
    }
}
