using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>
    /// The model of one core actor. Copies the actor's position, facing and animation
    /// values every frame; all behaviour lives in the shared core.
    /// </summary>
    public partial class ActorView : Node3D
    {
        public Actor Actor { get; private set; }

        public void Bind(Actor actor)
        {
            Actor = actor;
            // Shots are resolved by the core, so the old hit areas don't need to collide.
            // (The script sits on an Area3D, so set the properties by name.)
            if (Get("collision_layer").VariantType != Variant.Type.Nil) // actor scenes are Area3D; the pod is a plain Node3D
            {
                Set("collision_layer", 0);
                Set("collision_mask", 0);
            }
            Sync();
        }

        public virtual void Sync()
        {
            Basis basis = Basis.LookingAt(Actor.Facing.ToGodot(), Vector3.Up)
                          * new Basis(Vector3.Up, -Actor.YawOffset)
                          * new Basis(Vector3.Right, -Actor.Pitch);
            var position = Actor.Position.ToGodot() + Vector3.Up * Actor.VisualOffsetY;
            GlobalTransform = new Transform3D(basis.Scaled(Vector3.One * Actor.Scale), position);
        }
    }
}
