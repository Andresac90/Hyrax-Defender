using UnityEngine;
using UnityEngine.InputSystem;

namespace HyraxDefender
{
    /// <summary>
    /// The game's controls in one place (Godot: Project Settings > Input Map).
    /// Player 1: mouse aim, left click shoots, right click / Space / R reloads.
    /// Player 2: arrow keys or a gamepad stick aim, Enter / gamepad A or RT shoots,
    ///           Right Shift / gamepad X reloads.
    /// Either: E / gamepad Y blows the whistle, Esc pauses.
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

        /// <summary>F1: show or hide the AI debug view in a level.</summary>
        public static bool DebugTogglePressed =>
            Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame;

        public static bool PausePressed =>
            Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        public static bool WhistlePressed =>
            (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame);

        public static bool Player2ShootPressed =>
            (Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.rightTrigger.wasPressedThisFrame));

        public static bool Player2ReloadPressed =>
            (Keyboard.current != null && Keyboard.current.rightShiftKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);

        /// <summary>Player 2's aim direction, -1..1 on each axis (arrows or left stick).</summary>
        public static Vector2 Player2Aim
        {
            get
            {
                Vector2 aim = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;
                if (Keyboard.current != null)
                {
                    if (Keyboard.current.leftArrowKey.isPressed) aim.x -= 1f;
                    if (Keyboard.current.rightArrowKey.isPressed) aim.x += 1f;
                    if (Keyboard.current.downArrowKey.isPressed) aim.y -= 1f;
                    if (Keyboard.current.upArrowKey.isPressed) aim.y += 1f;
                }
                return Vector2.ClampMagnitude(aim, 1f);
            }
        }

        public static Vector2 PointerPosition =>
            Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }
}
