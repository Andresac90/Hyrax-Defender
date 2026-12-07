using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// A predator that stalks a hyrax. Tag it with a flash-pellet and it flees.
    /// Some predators break off and rush the screen instead: tag them before
    /// rushTimeLimit runs out or the player loses a life.
    /// </summary>
    public class Predator : Shootable
    {
        public enum State { Stalking, Rushing, Fleeing }

        const float CatchDistance = 0.5f;

        public float speed = 4f;
        public int points = 100;
        public int rushPoints = 200;
        public bool canRush = true;
        public float rushTimeLimit = 1.6f;
        public bool flies;
        [Tooltip("Height above the hyrax this predator strikes at.")]
        public float strikeHeight = 0.3f;

        [Header("Spawn offset from prey")]
        public float spawnSideDistance = 10f;
        public float spawnHeight;

        public State CurrentState { get; private set; } = State.Stalking;

        Hyrax _prey;
        Camera _camera;
        bool _willRush;
        float _rushTriggerDistance;
        Vector3 _rushFrom;
        float _rushElapsed;

        /// <summary>Call right after the predator is spawned and positioned.</summary>
        public void Setup(Hyrax prey, Camera viewCamera, bool willRush)
        {
            _prey = prey;
            _camera = viewCamera;
            _willRush = willRush && canRush;
            // Rushers break off halfway to their prey.
            _rushTriggerDistance = Vector3.Distance(transform.position, StrikePoint()) * 0.5f;
            prey.Resolved += OnPreyResolved;
        }

        void OnDestroy()
        {
            if (_prey != null)
                _prey.Resolved -= OnPreyResolved;
        }

        void Update()
        {
            if (Frozen || _camera == null)
                return;
            switch (CurrentState)
            {
                case State.Stalking:
                    Stalk();
                    break;
                case State.Rushing:
                    Rush();
                    break;
            }
        }

        public override void OnShot(Vector3 hitPosition)
        {
            if (CurrentState == State.Fleeing)
                return;
            GameState.Instance.RegisterTag(CurrentState == State.Rushing ? rushPoints : points);
            Flee();
        }

        void Stalk()
        {
            if (_prey == null)
            {
                Flee();
                return;
            }
            Vector3 goal = StrikePoint();
            Face(goal);
            transform.position = Vector3.MoveTowards(transform.position, goal, speed * Delta);
            float distance = Vector3.Distance(transform.position, goal);
            if (_willRush && distance <= _rushTriggerDistance)
            {
                StartRush();
            }
            else if (distance <= CatchDistance)
            {
                _prey.Capture();
                Flee();
            }
        }

        void StartRush()
        {
            CurrentState = State.Rushing;
            _rushFrom = transform.position;
            _rushElapsed = 0f;
            _prey.Resolved -= OnPreyResolved;
            GameState.Instance.NotifyRush();
        }

        void Rush()
        {
            _rushElapsed += Delta;
            float t = Mathf.Clamp01(_rushElapsed / rushTimeLimit);
            Transform view = _camera.transform;
            Vector3 goal = view.position + view.forward * 1.5f + Vector3.down * 0.4f;
            Face(goal);
            // Ease in so the lunge accelerates toward the screen.
            transform.position = Vector3.Lerp(_rushFrom, goal, t * t);
            if (t >= 1f)
            {
                GameState.Instance.TakeDamage();
                Destroy(gameObject);
            }
        }

        void Flee()
        {
            if (CurrentState == State.Fleeing)
                return;
            CurrentState = State.Fleeing;
            DisableHits();
            Vector3 away = transform.position - _camera.transform.position;
            away.y = 0f;
            away = away.normalized * 6f;
            if (flies)
                away += Vector3.up * 6f;
            Vector3 fromPosition = transform.position;
            Vector3 toPosition = fromPosition + away;
            Vector3 fromScale = transform.localScale;
            Tween(0.6f, t =>
            {
                transform.position = Vector3.Lerp(fromPosition, toPosition, t);
                transform.localScale = Vector3.Lerp(fromScale, Vector3.one * 0.05f, t);
            }, () => Destroy(gameObject));
        }

        void OnPreyResolved(Hyrax hyrax)
        {
            // The hyrax escaped or was taken by something else; nothing left to hunt.
            if (CurrentState == State.Stalking)
                Flee();
        }

        Vector3 StrikePoint() => _prey.transform.position + Vector3.up * strikeHeight;

        void Face(Vector3 target)
        {
            var flat = new Vector3(target.x, transform.position.y, target.z);
            if ((flat - transform.position).sqrMagnitude > 0.0025f)
                transform.LookAt(flat, Vector3.up);
        }
    }
}
