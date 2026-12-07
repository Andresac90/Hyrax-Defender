using UnityEngine;

namespace HyraxDefender
{
    /// <summary>Falling rock model: the mesh tumbles while it falls.</summary>
    public class FallingRock : ActorView
    {
        [SerializeField] Transform mesh;

        public override void Sync()
        {
            base.Sync();
            mesh.localRotation = Quaternion.Euler(Actor.Spin * Mathf.Rad2Deg, 0f, 0f);
        }
    }
}
