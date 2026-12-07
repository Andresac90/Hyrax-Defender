using HyraxDefender.Core;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>Draws the shared core rail (yellow) in the Scene view. The track itself is defined in core/Runtime/Rail.cs.</summary>
    public class RailPath : MonoBehaviour
    {
        void OnDrawGizmos()
        {
            var rail = Rail.Default();
            Gizmos.color = Color.yellow;
            Vector3 previous = rail.Sample(0f).Position.ToUnity();
            for (float d = 1f; d <= rail.Length; d += 1f)
            {
                Vector3 next = rail.Sample(d).Position.ToUnity();
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
            foreach (var point in rail.Points)
                Gizmos.DrawWireSphere(point.Position.ToUnity(), 0.5f);
        }
    }
}
