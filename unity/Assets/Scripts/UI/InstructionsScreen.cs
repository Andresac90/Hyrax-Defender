using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Instructions scene: rules, controls, win and lose conditions.</summary>
    public class InstructionsScreen : MonoBehaviour
    {
        void Start()
        {
            var card = ScreenKit.Card(ScreenKit.Scene(), HudText.HowToPlayTitle);
            ScreenKit.Text(card, HudText.HowToPlay, 24, 1180f);
            ScreenKit.Select(ScreenKit.Button(card, "Back", () => ScreenKit.Load(Session.MainMenuScene)));
        }
    }
}
