using UnityEngine;

namespace HyraxDefender
{
    /// <summary>A loose rock tumbling toward a hyrax. Shoot it apart before it lands.</summary>
    public class FallingRock : Shootable
    {
        const float ImpactRadius = 1.2f;
        const float GroundHeight = 0.5f;

        public float fallAcceleration = 4f;
        public int points = 50;
        [SerializeField] Transform mesh;

        Hyrax _prey;
        float _fallSpeed;
        bool _done;

        public void Setup(Hyrax prey) => _prey = prey;

        void Update()
        {
            if (_done || Frozen)
                return;
            _fallSpeed += fallAcceleration * Delta;
            transform.position += Vector3.down * (_fallSpeed * Delta);
            mesh.Rotate(Vector3.right, Delta * 4f * Mathf.Rad2Deg);
            if (transform.position.y <= GroundHeight)
                Land();
        }

        public override void OnShot(Vector3 hitPosition)
        {
            if (_done)
                return;
            GameState.Instance.RegisterTag(points);
            BreakApart();
        }

        void Land()
        {
            if (_prey != null && _prey.IsVulnerable())
            {
                Vector3 offset = _prey.transform.position - transform.position;
                offset.y = 0f;
                if (offset.magnitude <= ImpactRadius)
                    _prey.Capture();
            }
            BreakApart();
        }

        void BreakApart()
        {
            _done = true;
            DisableHits();
            Vector3 from = transform.localScale;
            Tween(0.15f, t => transform.localScale = Vector3.Lerp(from, Vector3.one * 0.01f, t),
                () => Destroy(gameObject));
        }
    }
}
