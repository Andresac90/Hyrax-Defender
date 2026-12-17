using UnityEngine;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>
    /// Aiming reticle drawn around this object's pivot. The HUD moves it to the mouse.
    /// (Godot: Crosshair Control with _draw)
    /// </summary>
    public class Crosshair : MaskableGraphic
    {
        const float Radius = 18f;
        const float Gap = 6f;
        const float TickLength = 12f;
        const float Thickness = 2f;
        const int Segments = 32;
        static readonly Color ColorEmpty = new Color(1f, 0.3f, 0.2f);

        /// <summary>Colour when loaded: white for player 1, orange for player 2.</summary>
        public Color Ready = Color.white;

        bool _empty;

        /// <summary>Turns the reticle red when the player is out of flash-pellets.</summary>
        public bool Empty
        {
            get => _empty;
            set
            {
                _empty = value;
                color = value ? ColorEmpty : Ready;
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            // Ring.
            float inner = Radius - Thickness * 0.5f;
            float outer = Radius + Thickness * 0.5f;
            for (int i = 0; i < Segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / Segments;
                float a1 = (i + 1) * Mathf.PI * 2f / Segments;
                var d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                var d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                AddQuad(vh, d0 * inner, d0 * outer, d1 * outer, d1 * inner);
            }
            // Four ticks.
            foreach (var direction in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            {
                Vector2 side = new Vector2(-direction.y, direction.x) * (Thickness * 0.5f);
                Vector2 start = direction * Gap;
                Vector2 end = direction * (Gap + TickLength);
                AddQuad(vh, start - side, end - side, end + side, start + side);
            }
            // Center dot.
            const float dot = 2f;
            AddQuad(vh, new Vector2(-dot, -dot), new Vector2(-dot, dot), new Vector2(dot, dot), new Vector2(dot, -dot));
        }

        void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
