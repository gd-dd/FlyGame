using UnityEngine;

namespace FlyGame.Characters
{
    [AddComponentMenu("FlyGame/角色/腿")]
    public sealed class LegLimb : Limb
    {
        [SerializeField, InspectorName("肢体分段"), Tooltip("设置此预制体是肢体的上段还是下段。")]
        private LimbSegment segment = LimbSegment.Upper;

        public LimbSegment Segment => segment;
    }
}
