using System;
using System.Collections;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// A rock hyrax that pops out to forage, then darts back to safety.
    /// Never shoot it: a stray flash-pellet spooks it and breaks the combo.
    /// </summary>
    public class Hyrax : Shootable
    {
        /// <summary>Raised once when the hyrax leaves play (escaped, captured or spooked).</summary>
        public event Action<Hyrax> Resolved;

        public float exposureTime = 4.5f;
        [SerializeField] Transform body;

        bool _gone;

        void Start()
        {
            GameState.Instance.RegisterHyraxSpawned();
            body.localPosition = new Vector3(0f, -1f, 0f);
            Tween(0.25f, t => body.localPosition = new Vector3(0f, Mathf.LerpUnclamped(-1f, 0f, Ease.BackOut(t)), 0f));
            StartCoroutine(ExposureTimer());
        }

        public bool IsVulnerable() => !_gone;

        public void Capture()
        {
            if (!Resolve())
                return;
            GameState.Instance.RegisterHyraxCaptured();
            Vector3 from = body.localScale;
            Tween(0.2f, t => body.localScale = Vector3.Lerp(from, Vector3.one * 0.01f, t),
                () => Destroy(gameObject));
        }

        public override void OnShot(Vector3 hitPosition)
        {
            if (!Resolve())
                return;
            GameState.Instance.RegisterHyraxSpooked();
            DuckAway();
        }

        IEnumerator ExposureTimer()
        {
            yield return new WaitForSeconds(exposureTime);
            if (!Resolve())
                yield break;
            GameState.Instance.RegisterHyraxSaved();
            DuckAway();
        }

        bool Resolve()
        {
            if (_gone)
                return false;
            _gone = true;
            DisableHits();
            Resolved?.Invoke(this);
            return true;
        }

        void DuckAway()
        {
            float fromY = body.localPosition.y;
            Tween(0.2f, t => body.localPosition = new Vector3(0f, Mathf.Lerp(fromY, -1f, t), 0f),
                () => Destroy(gameObject));
        }
    }
}
