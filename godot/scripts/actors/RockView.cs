using Godot;

namespace HyraxDefender
{
    /// <summary>Falling rock model: the mesh tumbles while it falls.</summary>
    public partial class RockView : ActorView
    {
        Node3D _mesh;

        public override void Sync()
        {
            base.Sync();
            _mesh ??= GetNode<Node3D>("Mesh");
            _mesh.Rotation = new Vector3(Actor.Spin, 0f, 0f);
        }
    }
}
