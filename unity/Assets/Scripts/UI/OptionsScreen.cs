using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Options scene: sound, music, players, AI debug view and the difficulty (level) choice.</summary>
    public class OptionsScreen : MonoBehaviour
    {
        Button[] _levels;

        void Start()
        {
            var card = ScreenKit.Card(ScreenKit.Scene(), "OPTIONS");
            Button first = Toggle(card, "Music", () => GameSettings.MusicOn, on => GameSettings.MusicOn = on);
            Toggle(card, "Sound effects", () => GameSettings.SfxOn, on => GameSettings.SfxOn = on);
            Toggle(card, "Two players (co-op)", () => GameSettings.Players == 2, on => GameSettings.Players = on ? 2 : 1);
            Toggle(card, "Screen shake", () => GameSettings.ScreenShake, on => GameSettings.ScreenShake = on);
            Toggle(card, "AI debug view", () => GameSettings.AiDebug, on => GameSettings.AiDebug = on);

            ScreenKit.Text(card, "LEVEL", 30).alignment = TextAnchor.MiddleCenter;
            var row = ScreenKit.Row(card);
            _levels = new Button[Progression.Order.Length];
            for (int i = 0; i < _levels.Length; i++)
            {
                StageDef stage = Progression.Order[i];
                _levels[i] = ScreenKit.Button(row, "", () => { Session.SelectedStage = stage; Refresh(); }, 300f);
            }
            ScreenKit.Text(card, "Beat Easy to unlock Medium, and Medium to unlock Hard.", 22).alignment = TextAnchor.MiddleCenter;
            ScreenKit.Button(card, "Back", () => ScreenKit.Load(Session.MainMenuScene));
            Refresh();
            ScreenKit.Select(first);
        }

        Button Toggle(Transform card, string caption, System.Func<bool> get, System.Action<bool> set)
        {
            Button button = null;
            button = ScreenKit.Button(card, "", () =>
            {
                set(!get());
                GameSettings.Save();
                AudioDriver.Instance?.Play(SoundBank.Awawa[0], 0.7f);
                Label(button, caption, get());
            }, 520f);
            Label(button, caption, get());
            return button;
        }

        static void Label(Button button, string caption, bool on) =>
            button.GetComponentInChildren<Text>().text = $"{caption}:  {(on ? "ON" : "OFF")}";

        void Refresh()
        {
            for (int i = 0; i < _levels.Length; i++)
            {
                StageDef stage = Progression.Order[i];
                bool unlocked = Progression.IsUnlocked(stage);
                _levels[i].interactable = unlocked;
                var text = _levels[i].GetComponentInChildren<Text>();
                text.text = HudText.Difficulty(stage, unlocked);
                text.color = Session.PlayStage == stage ? new Color(1f, 0.8f, 0.3f) : unlocked ? Color.white : new Color(1f, 1f, 1f, 0.4f);
            }
        }
    }
}
