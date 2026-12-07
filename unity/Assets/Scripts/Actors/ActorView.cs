using HyraxDefender.Core;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// The model of one core actor. Copies the actor's position, facing and animation
    /// values every frame; all behaviour lives in the shared core.
    /// </summary>
    public class ActorView : MonoBehaviour
    {
        public Actor Actor { get; private set; }

        public void Bind(Actor actor)
        {
            Actor = actor;
            // Shots are resolved by the core, so the old trigger colliders aren't needed.
            foreach (var hitCollider in GetComponentsInChildren<Collider>())
                hitCollider.enabled = false;
            Sync();
        }

        public virtual void Sync()
        {
            transform.SetPositionAndRotation(Actor.Position.ToUnity(),
                Quaternion.LookRotation(Actor.Facing.ToUnity(), Vector3.up));
            transform.localScale = Vector3.one * Actor.Scale;
        }
    }
}
