using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.UI;

namespace HyraxDefender
{
    /// <summary>Game Over scene: the final score, then Play Again or back to the Main Menu.</summary>
    public class GameOverScreen : MonoBehaviour
    {
        void Start()
        {
            Cursor.visible = true;
            RunResults results = Session.LastResults;
            var card = ScreenKit.Card(ScreenKit.Scene(), results != null ? HudText.ResultsTitle(results) : "GAME OVER");
            if (results != null)
                ScreenKit.Text(card, HudText.ResultsBody(results), 30).alignment = TextAnchor.MiddleCenter;
            var row = ScreenKit.Row(card);
            var again = ScreenKit.Button(row, "Play Again", () => ScreenKit.Load(Session.LevelScene(Session.PlayStage)));
            if (results != null && results.Unlocked != null)
                ScreenKit.Button(row, "Next Level", () =>
                {
                    Session.SelectedStage = Progression.Next(Session.PlayStage);
                    ScreenKit.Load(Session.LevelScene(Session.SelectedStage));
                });
            ScreenKit.Button(row, "Main Menu", () => ScreenKit.Load(Session.MainMenuScene));
            ScreenKit.Select(again);
        }
    }
}
