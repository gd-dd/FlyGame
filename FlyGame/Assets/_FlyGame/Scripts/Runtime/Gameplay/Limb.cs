using System.Collections.Generic;
using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public abstract class Limb : MonoBehaviour
    {
        [SerializeField, InspectorName("连接部件"), Tooltip("布娃娃关节连接的上游模块。躯干留空。")]
        private Limb connectedLimb;

        private readonly List<Collider> colliderBuffer = new List<Collider>();
        private Rigidbody body;

        public Rigidbody Body => body != null ? body : (body = GetComponent<Rigidbody>());
        public CharacterJoint Joint => GetComponent<CharacterJoint>();
        public Limb ConnectedLimb => connectedLimb;

        internal Player Owner { get; private set; }

        public void SetConnection(Limb upstream)
        {
            if (connectedLimb == upstream)
                return;

            connectedLimb = upstream;
            if (Owner != null)
                Owner.RequestLimbRefresh();
        }

        protected virtual void Awake()
        {
            if (Owner == null)
                Suspend();
        }

        protected virtual void OnEnable()
        {
            UpdateOwner();
        }

        protected virtual void OnDisable()
        {
            if (Owner != null)
            {
                Owner.ReleaseCollisionPairs(Body);
                Owner.RequestLimbRefresh();
            }

            Suspend();
        }

        protected virtual void OnDestroy()
        {
            if (Owner != null)
                Owner.RequestLimbRefresh();
        }

        protected virtual void OnTransformParentChanged()
        {
            UpdateOwner();
        }

        protected virtual void OnJointBreak(float breakForce)
        {
            if (Owner != null)
            {
                Owner.ReleaseCollisionPairs(Body);
                Owner.RequestLimbRefresh();
            }

            Suspend();
        }

        private void UpdateOwner()
        {
            ChangeOwner(GetComponentInParent<Player>(true));
            if (Owner != null)
                Owner.RequestLimbRefresh();
        }

        internal void ChangeOwner(Player newOwner)
        {
            if (Owner == newOwner)
                return;

            if (Owner != null)
            {
                Owner.ReleaseCollisionPairs(Body);
                Owner.RequestLimbRefresh();
            }

            Suspend();
            Owner = newOwner;
            if (Owner != null)
                Owner.RequestLimbRefresh();
        }

        internal void Suspend()
        {
            SetKinematic(true);
            SetColliders(false);
            ConnectJoint(null);
        }

        internal void SetKinematic(bool isKinematic)
        {
            Rigidbody limbBody = Body;
            if (limbBody == null || limbBody.isKinematic == isKinematic)
                return;

            if (isKinematic)
            {
                limbBody.velocity = Vector3.zero;
                limbBody.angularVelocity = Vector3.zero;
            }

            else
            {
                limbBody.solverIterations = Mathf.Max(limbBody.solverIterations, 24);
                limbBody.solverVelocityIterations = Mathf.Max(limbBody.solverVelocityIterations, 12);
                limbBody.maxAngularVelocity = 18f;
                limbBody.maxDepenetrationVelocity = 4f;
                limbBody.sleepThreshold = Mathf.Max(limbBody.sleepThreshold, 0.025f);
            }

            limbBody.isKinematic = isKinematic;
        }

        internal void ConnectJoint(Rigidbody upstream)
        {
            CharacterJoint joint = Joint;
            if (joint == null || joint.connectedBody == upstream)
                return;

            joint.connectedBody = upstream;
            if (upstream != null && !joint.autoConfigureConnectedAnchor)
                joint.connectedAnchor = upstream.transform.InverseTransformPoint(transform.TransformPoint(joint.anchor));
        }

        internal void SetColliders(bool enabled, List<Collider> activeColliders = null)
        {
            colliderBuffer.Clear();
            GetComponentsInChildren(true, colliderBuffer);
            Rigidbody limbBody = Body;
            foreach (Collider collider in colliderBuffer)
            {
                if (limbBody == null || collider.GetComponentInParent<Rigidbody>(true) != limbBody)
                    continue;

                collider.enabled = enabled;
                if (activeColliders != null && collider.enabled && collider.gameObject.activeInHierarchy)
                    activeColliders.Add(collider);
            }
        }
    }
}
