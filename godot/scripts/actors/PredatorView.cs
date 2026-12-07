using Godot;

namespace HyraxDefender
{
    /// <summary>Predator model (eagle, snake, leopard, lion, tiger, elephant, hippo).</summary>
    public partial class PredatorView : ActorView
    {
        Node3D _wings;
        bool _looked;

        public override void Sync()
        {
            base.Sync();
            if (!_looked)
            {
                _wings = GetNodeOrNull<Node3D>("Wings");
                _looked = true;
            }
            if (_wings != null)
                _wings.Rotation = new Vector3(0f, 0f, Actor.Spin);
        }
    }
}
