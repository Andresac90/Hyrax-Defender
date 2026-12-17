using Godot;

namespace HyraxDefender
{
    /// <summary>
    /// Hyrax model: the body pops out of the burrow, ducks back and shrinks when captured;
    /// the head glances and nibbles, the eyes blink and the jaw opens on every call,
    /// baring the two tusks. All values come from the core.
    /// </summary>
    public partial class HyraxView : ActorView
    {
        Node3D _body, _head, _jaw, _eyeL, _eyeR;

        public override void _Ready()
        {
            _body = GetNode<Node3D>("Body");
            _head = _body.FindChild("Head", true, false) as Node3D;
            _jaw = _body.FindChild("Jaw", true, false) as Node3D;
            _eyeL = _body.FindChild("EyeL", true, false) as Node3D;
            _eyeR = _body.FindChild("EyeR", true, false) as Node3D;
        }

        public override void Sync()
        {
            base.Sync();
            _body ??= GetNode<Node3D>("Body");
            _body.Position = new Vector3(0f, Actor.BodyOffsetY, 0f);
            _body.Scale = Vector3.One * Actor.BodyScale;
            if (Actor is not Core.Hyrax hyrax)
                return;
            if (_head != null)
                _head.Rotation = new Vector3(hyrax.HeadPitch, hyrax.HeadYaw, 0f);
            if (_jaw != null)
                _jaw.Rotation = new Vector3(hyrax.MouthOpen * 0.75f, 0f, 0f);
            var eyes = new Vector3(1f, Mathf.Max(hyrax.EyeOpen, 0.05f), 1f);
            if (_eyeL != null)
                _eyeL.Scale = eyes;
            if (_eyeR != null)
                _eyeR.Scale = eyes;
        }
    }
}
