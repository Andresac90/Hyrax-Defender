using Godot;

namespace HyraxDefender
{
    /// <summary>
    /// Hyrax model: the body scurries out of its rock crevice, backs into it again and shrinks when captured;
    /// the head glances and nibbles, the eyes blink and the jaw opens on every call,
    /// baring the two tusks. All values come from the core.
    /// </summary>
    public partial class HyraxView : ActorView
    {
        Node3D _body, _head, _jaw, _eyeL, _eyeR, _earL, _earR, _tongue;
        bool _refugeDressed;

        public override void _Ready()
        {
            _body = GetNode<Node3D>("Body");
            _head = _body.FindChild("Head", true, false) as Node3D;
            _jaw = _body.FindChild("Jaw", true, false) as Node3D;
            _eyeL = _body.FindChild("EyeL", true, false) as Node3D;
            _eyeR = _body.FindChild("EyeR", true, false) as Node3D;
            _earL = _body.FindChild("EarL", true, false) as Node3D;
            _earR = _body.FindChild("EarR", true, false) as Node3D;
            _tongue = _body.FindChild("Tongue", true, false) as Node3D;
            // The burrow stays on the ground while the body pops in and out of it.
            if (_body.FindChild("Burrow", true, false) is Node3D burrow)
            {
                burrow.Reparent(this, false);
                // Same half turn as the Model node, so the rocks sit behind the hyrax (Godot's +Z).
                burrow.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
            }
        }

        public override void Sync()
        {
            base.Sync();
            _body ??= GetNode<Node3D>("Body");
            // The refuge rocks wear the stage's own rock material, like every other rock.
            if (!_refugeDressed && Level.RockMaterial != null && FindChild("Refuge", true, false) is MeshInstance3D refuge)
            {
                refuge.MaterialOverride = Level.RockMaterial;
                _refugeDressed = true;
            }
            // Backing into the crevice: the model faces Godot's -Z, so "back" is +Z.
            _body.Position = new Vector3(0f, Actor.BodyLift, Actor.HideBack);
            _body.Scale = Vector3.One * Actor.BodyScale;
            if (Actor is not Core.Hyrax hyrax)
                return;
            // Squash and stretch, keeping the volume.
            float wide = 1f / Mathf.Sqrt(Mathf.Max(hyrax.Squash, 0.2f));
            _body.Scale = new Vector3(wide * hyrax.LookGirth, hyrax.Squash, wide * hyrax.LookGirth) * (Actor.BodyScale * hyrax.LookSize);
            if (_head != null)
                _head.Scale = new Vector3(hyrax.LookHead / hyrax.LookGirth, hyrax.LookHead, hyrax.LookHead / hyrax.LookGirth);
            if (_head != null)
                _head.Rotation = new Vector3(hyrax.HeadPitch, hyrax.HeadYaw, hyrax.HeadRoll);
            if (_earL != null)
                _earL.Rotation = new Vector3(0f, 0f, hyrax.EarFlick);
            if (_earR != null)
                _earR.Rotation = new Vector3(0f, 0f, -hyrax.EarFlick);
            if (_tongue != null)
                _tongue.Scale = new Vector3(1f, 1f, Mathf.Max(hyrax.TongueOut, 0.05f));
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
