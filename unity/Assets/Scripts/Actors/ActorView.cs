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
            Quaternion facing = Quaternion.LookRotation(Actor.Facing.ToUnity(), Vector3.up);
            Quaternion pose = Quaternion.Euler(Actor.Pitch * Mathf.Rad2Deg, Actor.YawOffset * Mathf.Rad2Deg, 0f);
            transform.SetPositionAndRotation(Actor.Position.ToUnity() + Vector3.up * Actor.VisualOffsetY, facing * pose);
            transform.localScale = Vector3.one * Actor.Scale;
        }
    }
}
