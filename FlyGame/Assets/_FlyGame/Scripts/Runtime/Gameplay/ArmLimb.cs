using UnityEngine;

namespace FlyGame.Characters
{
    public enum LimbSegment
    {
        [InspectorName("上段")] Upper,
        [InspectorName("下段")] Lower
    }

    [AddComponentMenu("FlyGame/角色/手臂")]
    public sealed class ArmLimb : Limb
    {
        [SerializeField, InspectorName("肢体分段"), Tooltip("设置此预制体是肢体的上段还是下段。")]
        private LimbSegment segment = LimbSegment.Upper;

        public LimbSegment Segment => segment;
    }
}
