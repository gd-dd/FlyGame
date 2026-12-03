using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/玩家")]
    public sealed class Player : MonoBehaviour
    {
        [SerializeField, InspectorName("启动时进入布娃娃"), Tooltip("启用后，开场即由物理驱动已连接的部件。")]
        private bool startInRagdoll = false;

        private readonly List<Limb> descendants = new List<Limb>();
        private readonly List<Limb> ownedLimbs = new List<Limb>();
        private readonly List<Limb> registeredLimbs = new List<Limb>();
        private readonly HashSet<Limb> connectedLimbs = new HashSet<Limb>();
        private readonly HashSet<Limb> duplicateWarnings = new HashSet<Limb>();
        private readonly List<Collider> activeColliders = new List<Collider>();
        private readonly List<(Collider First, Collider Second)> ignoredPairs =
            new List<(Collider First, Collider Second)>();
        private bool needsRefresh;
        private bool locomotionActive;

        public IReadOnlyList<Limb> Limbs => registeredLimbs;
        public BodyLimb Body { get; private set; }
        public HeadLimb Head { get; private set; }
        public bool IsRagdoll { get; private set; }

        public bool IsConnected(Limb limb) => connectedLimbs.Contains(limb);

        private void Awake()
        {
            IsRagdoll = startInRagdoll;
        }

        private void OnEnable()
        {
            RefreshLimbs();
        }

        private void FixedUpdate()
        {
            if (needsRefresh)
                RefreshLimbs();
        }

        private void OnTransformChildrenChanged()
        {
            RequestLimbRefresh();
        }

        private void OnDisable()
        {
            ReleaseCollisionPairs();
            foreach (Limb limb in ownedLimbs)
            {
                if (limb != null && limb.Owner == this)
                    limb.Suspend();
            }

            registeredLimbs.Clear();
            connectedLimbs.Clear();
            Body = null;
            Head = null;
        }

        public void SetLocomotionActive(bool active)
        {
            locomotionActive = active;
            RefreshLimbs();
        }

        public void SetRagdoll(bool active)
        {
            IsRagdoll = active;
            RefreshLimbs();
        }

        public void RefreshLimbs()
        {
            if (!isActiveAndEnabled)
                return;

            DiscoverLimbs();
            SelectRegisteredLimbs();
            FindConnectedLimbs();
            ConfigurePhysics();
            needsRefresh = false;
        }

        internal void RequestLimbRefresh()
        {
            needsRefresh = true;
        }

        private void DiscoverLimbs()
        {
            descendants.Clear();
            GetComponentsInChildren(true, descendants);
            descendants.RemoveAll(limb => limb == null || limb.GetComponentInParent<Player>(true) != this);

            foreach (Limb limb in ownedLimbs)
            {
                if (limb != null && limb.Owner == this && !descendants.Contains(limb))
                    limb.ChangeOwner(limb.GetComponentInParent<Player>(true));
            }

            ownedLimbs.Clear();
            foreach (Limb limb in descendants)
            {
                limb.ChangeOwner(this);
                ownedLimbs.Add(limb);
            }
        }

        private void SelectRegisteredLimbs()
        {
            if (Body == null || Body.Owner != this || !Body.isActiveAndEnabled)
                Body = null;
            if (Head == null || Head.Owner != this || !Head.isActiveAndEnabled)
                Head = null;

            registeredLimbs.Clear();
            foreach (Limb limb in ownedLimbs)
            {
                if (!limb.isActiveAndEnabled)
                    continue;

                if (limb is BodyLimb body)
                {
                    if (Body == null)
                        Body = body;
                    if (Body != body)
                    {
                        WarnDuplicate(limb, "躯干");
                        continue;
                    }
                }
                else if (limb is HeadLimb head)
                {
                    if (Head == null)
                        Head = head;
                    if (Head != head)
                    {
                        WarnDuplicate(limb, "头部");
                        continue;
                    }
                }

                registeredLimbs.Add(limb);
            }

            duplicateWarnings.RemoveWhere(limb => limb == null || limb.Owner != this || registeredLimbs.Contains(limb));
        }

        private void WarnDuplicate(Limb limb, string kind)
        {
            if (duplicateWarnings.Add(limb))
                Debug.LogWarning($"同一玩家只能启用一个{kind}部件。“{limb.name}”已停用物理。", limb);
        }

        private void FindConnectedLimbs()
        {
            connectedLimbs.Clear();
            if (Body == null || Body.Body == null)
                return;

            // A joint on the root would anchor an otherwise dynamic ragdoll to the world.
            if (Body.Joint != null)
            {
                Debug.LogWarning("躯干部件应为布娃娃根节点，请移除其 CharacterJoint。", Body);
                return;
            }

            connectedLimbs.Add(Body);
            bool newConnections;
            do
            {
                newConnections = false;
                foreach (Limb limb in registeredLimbs)
                {
                    Limb upstream = limb.ConnectedLimb;
                    if (upstream != null && connectedLimbs.Contains(upstream) && limb.Body != null
                        && limb.Joint != null && connectedLimbs.Add(limb))
                    {
                        newConnections = true;
                    }
                }
            } while (newConnections);
        }

        private void ConfigurePhysics()
        {
            ReleaseCollisionPairs();
            activeColliders.Clear();
            bool locomotion = locomotionActive && !IsRagdoll;

            foreach (Limb limb in ownedLimbs)
            {
                if (!connectedLimbs.Contains(limb))
                {
                    limb.Suspend();
                    continue;
                }

                bool locomotionBody = locomotion && limb == Body;
                if (!IsRagdoll && !locomotionBody)
                    limb.SetKinematic(true);

                // Kinematic limbs must not constrain the dynamic torso during locomotion.
                limb.ConnectJoint(limb == Body || locomotion ? null : limb.ConnectedLimb.Body);
                limb.SetColliders(IsRagdoll || locomotionBody, activeColliders);
            }

            if (!IsRagdoll)
            {
                if (locomotion && IsConnected(Body))
                    Body.SetKinematic(false);
                return;
            }

            IgnoreSelfCollisions();
            foreach (Limb limb in connectedLimbs)
                limb.SetKinematic(false);
        }

        private void IgnoreSelfCollisions()
        {
            for (int i = 0; i < activeColliders.Count; ++i)
            {
                Collider first = activeColliders[i];
                for (int j = i + 1; j < activeColliders.Count; ++j)
                {
                    Collider second = activeColliders[j];
                    if (first.attachedRigidbody == second.attachedRigidbody || Physics.GetIgnoreCollision(first, second))
                        continue;

                    Physics.IgnoreCollision(first, second);
                    ignoredPairs.Add((first, second));
                }
            }
        }

        internal void ReleaseCollisionPairs(Rigidbody departingBody = null)
        {
            for (int i = ignoredPairs.Count - 1; i >= 0; --i)
            {
                (Collider first, Collider second) = ignoredPairs[i];
                if (departingBody != null && first != null && second != null
                    && first.attachedRigidbody != departingBody && second.attachedRigidbody != departingBody)
                {
                    continue;
                }

                if (IsActiveCollider(first) && IsActiveCollider(second))
                    Physics.IgnoreCollision(first, second, false);
                ignoredPairs.RemoveAt(i);
            }
        }

        private static bool IsActiveCollider(Collider collider)
        {
            return collider != null && collider.enabled && collider.gameObject.activeInHierarchy;
        }
    }
}
