using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/重力场")]
    public sealed class BipedGravityField : MonoBehaviour
    {
        [SerializeField, InspectorName("本地重力加速度（米/秒²）")]
        [Tooltip("作用于角色的重力加速度，按本物体的局部方向填写。可旋转物体改变方向，填零得到失重。")]
        private Vector3 localAcceleration = new Vector3(0f, -9.81f, 0f);

        private static readonly List<BipedGravityField> ActiveFields = new List<BipedGravityField>();

        public Vector3 LocalAcceleration
        {
            get => localAcceleration;
            set => localAcceleration = value;
        }

        public Vector3 Acceleration => transform.TransformDirection(localAcceleration);

        private void OnEnable() => ActiveFields.Add(this);

        private void OnDisable() => ActiveFields.Remove(this);

        internal static Vector3 AccelerationAt(Vector3 position, Scene scene = default)
        {
            BipedGravityField nearest = null;
            float closest = float.PositiveInfinity;
            foreach (BipedGravityField field in ActiveFields)
            {
                if (field == null || (scene.IsValid() && field.gameObject.scene != scene))
                    continue;

                float distance = (field.transform.position - position).sqrMagnitude;
                if (distance >= closest)
                    continue;

                closest = distance;
                nearest = field;
            }

            return nearest != null ? nearest.Acceleration : Physics.gravity;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 direction = Acceleration.normalized;
            if (direction == Vector3.zero)
                return;

            Vector3 point = transform.position;
            Vector3 arrow = point + direction;
            Vector3 side = Vector3.Cross(direction, transform.forward).normalized;
            if (side == Vector3.zero)
                side = Vector3.Cross(direction, transform.right).normalized;

            Color previous = Gizmos.color;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(point, arrow);
            Vector3 basePoint = arrow - direction * 0.2f;
            Gizmos.DrawLine(arrow, basePoint + side * 0.1f);
            Gizmos.DrawLine(arrow, basePoint - side * 0.1f);
            Gizmos.color = previous;
        }
    }
}
