using UnityEngine;

namespace FlyGame.Characters
{
    [DisallowMultipleComponent]
    [AddComponentMenu("FlyGame/角色/躯干骨骼绑定")]
    public sealed class BipedTorsoRig : MonoBehaviour
    {
        [SerializeField, InspectorName("盆骨骨骼")]
        private Transform pelvis;

        [SerializeField, InspectorName("腹部骨骼")]
        private Transform abdomen;

        [SerializeField, InspectorName("胸腔骨骼")]
        private Transform chest;

        [SerializeField, InspectorName("脖子骨骼")]
        private Transform neck;

        internal Transform Pelvis => pelvis;
        internal Transform Abdomen => abdomen;
        internal Transform Chest => chest;
        internal Transform Neck => neck;
    }
}
