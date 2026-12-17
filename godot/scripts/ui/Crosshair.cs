using Godot;

namespace HyraxDefender
{
    /// <summary>Aiming reticle drawn around this node's origin. The HUD moves it to the mouse.</summary>
    public partial class Crosshair : Control
    {
        const float Radius = 18f;
        const float Gap = 6f;
        const float TickLength = 12f;
        /// <summary>Colour when loaded: white for player 1, orange for player 2.</summary>
        public Color Ready = new Color(1f, 1f, 1f);
        static readonly Color ColorEmpty = new Color(1f, 0.3f, 0.2f);
        static readonly Color ColorHit = new Color(1f, 0.8f, 0.2f);

        bool _empty;
        float _hit;

        /// <summary>Turns the reticle red when the player is out of flash-pellets.</summary>
        public bool Empty
        {
            get => _empty;
            set { _empty = value; QueueRedraw(); }
        }

        /// <summary>0..1: tints the reticle gold right after a hit.</summary>
        public float HitAmount
        {
            get => _hit;
            set { _hit = value; QueueRedraw(); }
        }

        public override void _Draw()
        {
            Color color = _empty ? ColorEmpty : Ready.Lerp(ColorHit, _hit);
            DrawArc(Vector2.Zero, Radius, 0f, Mathf.Tau, 32, color, 2f, true);
            foreach (var direction in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
                DrawLine(direction * Gap, direction * (Gap + TickLength), color, 2f, true);
            DrawCircle(Vector2.Zero, 2f, color);
        }
    }
}
