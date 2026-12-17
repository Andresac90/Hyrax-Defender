using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Hyrax model (the shared hyrax.glb): the body pops out of the burrow, ducks back and
    /// shrinks when captured; the head glances and yawns, the eyes blink and the jaw opens
    /// on every call, baring the two tusks. All values come from the core, like the Godot HyraxView.
    /// </summary>
    public class Hyrax : ActorView
    {
        [SerializeField] Transform body;

        static GameObject _model;
        Transform _head, _jaw, _eyeL, _eyeR;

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
                }
            }
        }

        public override void Sync()
        {
            base.Sync();
            body.localPosition = new Vector3(0f, Actor.BodyOffsetY, 0f);
            body.localScale = Vector3.one * Actor.BodyScale;
            if (!(Actor is Core.Hyrax hyrax))
                return;
            if (_head != null)
                _head.localRotation = Quaternion.Euler(hyrax.HeadPitch * Mathf.Rad2Deg, hyrax.HeadYaw * Mathf.Rad2Deg, 0f);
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
