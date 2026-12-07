using UnityEngine;

namespace HyraxDefender
{
    /// <summary>Hyrax model: the body pops up out of the burrow, ducks back and shrinks when captured.</summary>
    public class Hyrax : ActorView
    {
        [SerializeField] Transform body;

        public override void Sync()
        {
            base.Sync();
            body.localPosition = new Vector3(0f, Actor.BodyOffsetY, 0f);
            body.localScale = Vector3.one * Actor.BodyScale;
        }
    }
}
