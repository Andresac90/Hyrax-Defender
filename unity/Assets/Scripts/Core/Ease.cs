namespace HyraxDefender
{
    /// <summary>Easing curves used by the small tweens in the game (Godot: Tween.TRANS_*).</summary>
    public static class Ease
    {
        /// <summary>Overshoots slightly, then settles (Godot TRANS_BACK + EASE_OUT).</summary>
        public static float BackOut(float t)
        {
            const float c = 1.70158f;
            t -= 1f;
            return t * t * ((c + 1f) * t + c) + 1f;
        }
    }
}
