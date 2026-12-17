using System.Collections.Generic;
using HyraxDefender.Core;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// The title screen's live 3D scene: three hyraxes basking on a rock ledge, glancing,
    /// blinking and now and then calling "awawa", under a slowly drifting camera.
    /// Same layout as the backdrop in godot/scripts/ui/MainMenu.cs.
    /// </summary>
    public class MenuBackdrop : MonoBehaviour
    {
        struct Animated
        {
            public Transform Head, Jaw, EyeL, EyeR, Tongue;
            public float Phase;
        }

        readonly List<Animated> _hyraxes = new List<Animated>();
        Camera _camera;
        float _time, _nextCall = 2f;

        public static void Build(Camera camera)
        {
            var backdrop = new GameObject("Backdrop").AddComponent<MenuBackdrop>();
            backdrop._camera = camera;
            backdrop.BuildScene();
        }

        void BuildScene()
        {
            StageDef look = Stages.Canyon;
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            StageLook.Apply(look, sun, _camera, fogScale: 2f);
            _camera.fieldOfView = 40f;
            _camera.nearClipPlane = 0.1f;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Destroy(ground.GetComponent<Collider>());
            ground.transform.SetParent(transform, false);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = Toon.Material(Color.white, Toon.Texture(Textures.Ground(look), 256),
                triplanar: true, uvScale: Vector3.one * 0.2f, rim: 0f);

            var rock = Toon.Material(Color.white, Toon.Texture(Textures.Rock(look), 128), triplanar: true,
                uvScale: Vector3.one * 0.6f, outline: 0.03f, rim: 0.2f, flat: true);
            var boulderMesh = LowPoly.Sphere(8, 4);
            void Boulder(Vector3 at, Vector3 size, float yaw)
            {
                var boulder = new GameObject("Boulder");
                boulder.transform.SetParent(transform, false);
                boulder.AddComponent<MeshFilter>().sharedMesh = boulderMesh;
                boulder.AddComponent<MeshRenderer>().sharedMaterial = rock;
                boulder.transform.localPosition = at;
                boulder.transform.localScale = size;
                boulder.transform.localRotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            }
            Boulder(new Vector3(0f, -0.35f, 0f), new Vector3(5.5f, 1.4f, 3.2f), 0.2f);
            Boulder(new Vector3(-3.6f, 0.2f, -3f), new Vector3(3.5f, 3.2f, 3f), 0.6f);
            Boulder(new Vector3(3.8f, 0.5f, -4f), new Vector3(4f, 4f, 3.5f), 1.1f);
            Boulder(new Vector3(1.2f, -0.2f, -6f), new Vector3(6f, 3f, 4f), 0.4f);
            Boulder(new Vector3(-6f, -0.4f, 2f), new Vector3(3f, 2f, 2.6f), 0.9f);

            // Flowers and grass round the ledge, and puffy clouds in the sky.
            Toon.Scenery(Decor.Patch(look, Vec3.Zero, 7f, 70, 394), transform, 0f, true);
            Toon.Clouds(Decor.Clouds(look, Vec3.Zero, 45f, 70f, 0.45f), transform, 0.2f);

            var model = Resources.Load<GameObject>("Models/hyrax");
            if (model == null)
                return;
            var spots = new[] { (new Vector3(-1.1f, 0.33f, 0.2f), -0.5f), (new Vector3(0.6f, 0.34f, -0.3f), 0.4f), (new Vector3(1.7f, 0.3f, 0.5f), 1.1f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var hyrax = Instantiate(model, transform, false);
                hyrax.transform.localPosition = spots[i].Item1;
                hyrax.transform.localRotation = Quaternion.Euler(0f, spots[i].Item2 * Mathf.Rad2Deg, 0f);
                hyrax.transform.localScale = Vector3.one * (i == 1 ? 1.1f : 0.95f);
                Toon.Apply(hyrax, 0.012f);
                foreach (var piece in hyrax.GetComponentsInChildren<Transform>(true))
                    if (piece.name == "Burrow")
                        piece.gameObject.SetActive(false); // sunbathing on the rock, not at a burrow
                var animated = new Animated { Phase = i * 2.1f };
                foreach (var part in hyrax.GetComponentsInChildren<Transform>(true))
                {
                    if (part.name == "Head") animated.Head = part;
                    else if (part.name == "Jaw") animated.Jaw = part;
                    else if (part.name == "EyeL") animated.EyeL = part;
                    else if (part.name == "EyeR") animated.EyeR = part;
                    else if (part.name == "Tongue") animated.Tongue = part;
                }
                _hyraxes.Add(animated);
            }
            Update();
        }

        void Update()
        {
            _time += Time.unscaledDeltaTime;
            float angle = Mathf.Sin(_time * 0.12f) * 0.5f;
            _camera.transform.position = new Vector3(Mathf.Sin(angle) * 5.2f, 1.5f, Mathf.Cos(angle) * 5.2f);
            _camera.transform.LookAt(new Vector3(1.6f, 0.6f, 0f));

            foreach (var hyrax in _hyraxes)
            {
                float t = _time + hyrax.Phase;
                if (hyrax.Head != null)
                {
                    float nibble = Mathf.Max(0f, Mathf.Sin(t * 1.3f));
                    hyrax.Head.localRotation = Quaternion.Euler((Mathf.Pow(nibble, 6f) * 0.4f - 0.08f) * Mathf.Rad2Deg,
                        Mathf.Sin(t * 0.7f) * 0.6f * Mathf.Rad2Deg, 0f);
                }
                float blink = (t * 0.35f) % 1f < 0.035f ? 0.08f : 0.8f; // sleepy, half under the brows
                if (hyrax.EyeL != null) hyrax.EyeL.localScale = new Vector3(1f, blink, 1f);
                if (hyrax.EyeR != null) hyrax.EyeR.localScale = new Vector3(1f, blink, 1f);
                if (hyrax.Jaw != null)
                {
                    float blep = (t * 0.22f) % 1f < 0.16f ? Mathf.Sin((t * 0.22f) % 1f / 0.16f * Mathf.PI) : 0f;
                    hyrax.Jaw.localRotation = Quaternion.Euler(Mathf.Max(Mathf.Max(0f, Mathf.Sin(t * 0.9f)) > 0.97f ? 20f : 0f, blep * 8.6f), 0f, 0f);
                    if (hyrax.Tongue != null)
                        hyrax.Tongue.localScale = new Vector3(1f, 1f, Mathf.Max(blep, 0.05f));
                }
            }

            _nextCall -= Time.unscaledDeltaTime;
            if (_nextCall <= 0f)
            {
                _nextCall = Random.Range(4f, 9f);
                var calls = SoundBank.Awawa;
                AudioDriver.Instance?.Play(calls[Random.Range(0, calls.Length)], 0.35f, Random.Range(0.95f, 1.05f));
            }
        }
    }
}
