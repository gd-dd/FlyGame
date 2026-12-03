using UnityEngine;

namespace FlyGame.Characters
{
    [DefaultExecutionOrder(80)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Player))]
    [AddComponentMenu("FlyGame/角色/紫白机器人布娃娃调校")]
    public sealed class PurpleAndroidRagdollTuning : MonoBehaviour
    {
        private Player player;

        private void Awake() => player = GetComponent<Player>();

        private void FixedUpdate() => Apply();

        public void Apply()
        {
            if (!player.IsRagdoll)
                return;
            foreach (Limb limb in player.Limbs)
            {
                Rigidbody body = limb.Body;
                if (body.isKinematic)
                    continue;

                // 限制硬壳肢体在连锁碰撞后得到的瞬时角速度和穿透修正速度。
                if (body.maxAngularVelocity != 4f)
                    body.maxAngularVelocity = 4f;
                if (body.maxDepenetrationVelocity != 1.5f)
                    body.maxDepenetrationVelocity = 1.5f;
                // 保留 PhysX 的自动休眠及受力唤醒，用同一阈值消化关节接触余振。
                if (body.sleepThreshold != 0.17f)
                    body.sleepThreshold = 0.17f;
            }
        }
    }
}
