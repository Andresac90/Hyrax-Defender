using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Hyrax model (the shared hyrax.glb): the body scurries out of its rock crevice, backs into it and
    /// shrinks when captured; the head glances and yawns, the eyes blink and the jaw opens
    /// on every call, baring the two tusks. All values come from the core, like the Godot HyraxView.
    /// </summary>
    public class Hyrax : ActorView
    {
        [SerializeField] Transform body;

        static GameObject _model;
        Transform _head, _jaw, _eyeL, _eyeR, _earL, _earR, _tongue;

        void Awake()
        {
            _model ??= Resources.Load<GameObject>("Models/hyrax");
            if (_model == null)
                return;
            // The old primitive model makes way for the sculpted one.
            foreach (var oldRenderer in body.GetComponentsInChildren<Renderer>(true))
                oldRenderer.enabled = false;
            var model = Instantiate(_model, body, false);
            model.name = "Model";
            Toon.Apply(model, 0.012f);
            foreach (var part in model.GetComponentsInChildren<Transform>(true))
            {
                switch (part.name)
                {
                    case "Head": _head = part; break;
                    case "Jaw": _jaw = part; break;
                    case "EyeL": _eyeL = part; break;
                    case "EyeR": _eyeR = part; break;
                    case "EarL": _earL = part; break;
                    case "EarR": _earR = part; break;
                    case "Tongue": _tongue = part; break;
                    case "Refuge":
                        // The refuge rocks wear the stage's own rock material, like every other rock.
                        if (Level.RockMaterial != null && part.GetComponent<Renderer>() is Renderer rocks)
                            rocks.sharedMaterial = Level.RockMaterial;
                        break;
                    case "Burrow":
                        // The burrow stays on the ground while the body pops in and out of it.
                        part.SetParent(transform, false);
                        part.localPosition = Vector3.zero;
                        part.localRotation = Quaternion.identity;
                        part.localScale = Vector3.one;
                        break;
                }
            }
        }

        public override void Sync()
        {
            base.Sync();
            // Backing into the crevice: the model faces +Z, so "back" is -Z.
            body.localPosition = new Vector3(0f, Actor.BodyLift, -Actor.HideBack);
            body.localScale = Vector3.one * Actor.BodyScale;
            if (!(Actor is Core.Hyrax hyrax))
                return;
            // Squash and stretch, keeping the volume.
            float wide = 1f / Mathf.Sqrt(Mathf.Max(hyrax.Squash, 0.2f));
            body.localScale = new Vector3(wide * hyrax.LookGirth, hyrax.Squash, wide * hyrax.LookGirth) * (Actor.BodyScale * hyrax.LookSize);
            if (_head != null)
                _head.localScale = new Vector3(hyrax.LookHead / hyrax.LookGirth, hyrax.LookHead, hyrax.LookHead / hyrax.LookGirth);
            if (_head != null)
                _head.localRotation = Quaternion.Euler(hyrax.HeadPitch * Mathf.Rad2Deg, hyrax.HeadYaw * Mathf.Rad2Deg, hyrax.HeadRoll * Mathf.Rad2Deg);
            if (_earL != null)
                _earL.localRotation = Quaternion.Euler(0f, 0f, hyrax.EarFlick * Mathf.Rad2Deg);
            if (_earR != null)
                _earR.localRotation = Quaternion.Euler(0f, 0f, -hyrax.EarFlick * Mathf.Rad2Deg);
            if (_tongue != null)
                _tongue.localScale = new Vector3(1f, 1f, Mathf.Max(hyrax.TongueOut, 0.05f));
            if (_jaw != null)
                _jaw.localRotation = Quaternion.Euler(hyrax.MouthOpen * 0.75f * Mathf.Rad2Deg, 0f, 0f);
            var eyes = new Vector3(1f, Mathf.Max(hyrax.EyeOpen, 0.05f), 1f);
            if (_eyeL != null)
                _eyeL.localScale = eyes;
            if (_eyeR != null)
                _eyeR.localScale = eyes;
        }
    }
}
