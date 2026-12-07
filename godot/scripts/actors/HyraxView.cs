using Godot;

namespace HyraxDefender
{
    /// <summary>Hyrax model: the body pops out of the burrow, ducks back and shrinks when captured.</summary>
    public partial class HyraxView : ActorView
    {
        Node3D _body;

        public override void _Ready() => _body = GetNode<Node3D>("Body");

        public override void Sync()
        {
            base.Sync();
            _body ??= GetNode<Node3D>("Body");
            _body.Position = new Vector3(0f, Actor.BodyOffsetY, 0f);
            _body.Scale = Vector3.One * Actor.BodyScale;
        }
    }
}
