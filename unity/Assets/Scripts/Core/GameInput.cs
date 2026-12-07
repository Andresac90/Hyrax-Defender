using UnityEngine;
using UnityEngine.InputSystem;

namespace HyraxDefender
{
    /// <summary>
    /// The game's controls in one place (Godot: Project Settings > Input Map).
    /// shoot = left click, reload = right click / Space / R, pause = Esc.
    /// </summary>
    public static class GameInput
    {
        public static bool ShootPressed =>
            Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        public static bool ReloadPressed =>
            (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) ||
            (Keyboard.current != null &&
             (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.rKey.wasPressedThisFrame));

        /// <summary>Tab: hand the run over to the Godot build.</summary>
        public static bool SwitchEnginePressed =>
            Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;

        public static bool PausePressed =>
            Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        public static Vector2 PointerPosition =>
            Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }
}
