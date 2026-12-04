using System;
using System.Collections;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Base for anything a flash-pellet can hit. Its trigger colliders must be on the
    /// "Targets" layer so the level's shot raycast finds them. (Godot: Shootable, Area3D on layer 2)
    /// </summary>
    public abstract class Shootable : MonoBehaviour
    {
        /// <summary>
        /// Set by the level when the run ends, so every actor freezes in place
        /// (Godot: the Actors node's process_mode = DISABLED).
        /// </summary>
        public static bool Frozen { get; set; }

        /// <summary>Frame time for actors: zero while paused or frozen.</summary>
        protected static float Delta => Frozen ? 0f : Time.deltaTime;

        /// <summary>Called by the level when a shot ray hits this target.</summary>
        public virtual void OnShot(Vector3 hitPosition) { }

        /// <summary>Stops this target from intercepting further shots (e.g. while fleeing).</summary>
        public void DisableHits()
        {
            foreach (var hitCollider in GetComponentsInChildren<Collider>())
                hitCollider.enabled = false;
        }

        /// <summary>
        /// Runs <paramref name="step"/> with t going 0 to 1 over <paramref name="duration"/> seconds,
        /// then calls <paramref name="done"/>. Stops while the run is frozen (Godot: create_tween()).
        /// </summary>
        protected Coroutine Tween(float duration, Action<float> step, Action done = null) =>
            StartCoroutine(TweenRoutine(duration, step, done));

        static IEnumerator TweenRoutine(float duration, Action<float> step, Action done)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                yield return null;
                elapsed += Delta;
                step(Mathf.Min(elapsed / duration, 1f));
            }
            done?.Invoke();
        }
    }
}
