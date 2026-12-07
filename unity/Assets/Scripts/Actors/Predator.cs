using UnityEngine;

namespace HyraxDefender
{
    /// <summary>Predator model (eagle, snake, leopard, lion, tiger, elephant, hippo).</summary>
    public class Predator : ActorView
    {
        Transform _wings;

        void Awake() => _wings = transform.Find("Wings");

        public override void Sync()
        {
            base.Sync();
            if (_wings != null)
                _wings.localRotation = Quaternion.Euler(0f, 0f, Actor.Spin * Mathf.Rad2Deg);
        }
    }
}
