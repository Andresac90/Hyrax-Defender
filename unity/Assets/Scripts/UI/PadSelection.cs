using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Keeps a menu button selected for the controller: a mouse click on empty space clears the
    /// selection, and with nothing selected the stick and A do nothing.</summary>
    public class PadSelection : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => DontDestroyOnLoad(new GameObject("PadSelection", typeof(PadSelection)));

        GameObject _last;

        void Update()
        {
            EventSystem events = EventSystem.current;
            if (events == null)
                return;
            GameObject selected = events.currentSelectedGameObject;
            if (selected != null && selected.activeInHierarchy)
            {
                _last = selected;
                return;
            }
            if (!NavigationUsed() || (Time.timeScale > 0f && FindAnyObjectByType<Level>() != null))
                return; // in play the pad aims and shoots, it must not press HUD buttons
            GameObject next = _last != null && _last.activeInHierarchy ? _last : TopSelectable();
            if (next != null)
                events.SetSelectedGameObject(next);
        }

        static bool NavigationUsed()
        {
            Gamepad pad = Gamepad.current;
            Keyboard keys = Keyboard.current;
            return (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.dpad.ReadValue() != Vector2.zero || pad.buttonSouth.wasPressedThisFrame)) ||
                   (keys != null && (keys.upArrowKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame));
        }

        static GameObject TopSelectable()
        {
            Selectable best = null;
            foreach (Selectable s in Selectable.allSelectablesArray)
                if (s.IsInteractable() && (best == null || s.transform.position.y > best.transform.position.y))
                    best = s;
            return best != null ? best.gameObject : null;
        }
    }
}
