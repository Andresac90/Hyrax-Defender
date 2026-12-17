using UnityEngine;
using UnityEngine.InputSystem;

namespace HyraxDefender
{
    /// <summary>All controls in one place. Mouse: click, right click/Space/R. Pad set (arrows or stick, Enter/A/RT, Right Shift/X)
    /// is Player 2 in co-op and Player 1 too when playing solo. E/Y whistle, Esc/Start pause.</summary>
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
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);

        public static bool WhistlePressed =>
            (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame);

        public static bool PadShootPressed =>
            (Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.rightTrigger.wasPressedThisFrame));

        public static bool PadReloadPressed =>
            (Keyboard.current != null && Keyboard.current.rightShiftKey.wasPressedThisFrame) ||
            (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);

        /// <summary>Pad aim direction, -1..1 on each axis (arrows or left stick).</summary>
        public static Vector2 PadAim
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

        public static bool PointerMoved =>
            Mouse.current != null && Mouse.current.delta.ReadValue() != Vector2.zero;

        public static Vector2 PointerPosition =>
            Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }
}
