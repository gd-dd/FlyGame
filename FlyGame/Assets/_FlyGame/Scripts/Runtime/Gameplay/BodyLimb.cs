using System;
using UnityEngine;

namespace FlyGame.Characters
{
    [AddComponentMenu("FlyGame/角色/身体")]
    public sealed class BodyLimb : Limb
    {
        public event Action<Collision> Impact;

        private void OnCollisionEnter(Collision collision) => Impact?.Invoke(collision);
    }
}
