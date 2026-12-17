using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>Every string the HUD and menus show, so both engines display exactly the same text.</summary>
    public static class HudText
    {
        public const string GameTitle = "HYRAX DEFENDER";
        public const string Tagline = "Protect the colony. Tag the predators. Never shoot a hyrax.";
        public const string Reloading = "RELOADING...";
        public const string ReloadPrompt = "RELOAD!   Right-click / Space";
        public const string RushWarning = "LOOK OUT!";
        public const string Paused = "PAUSED";
        public const string Resume = "Resume";
        public const string Restart = "Restart";
        public const string Retry = "Retry";
        public const string MainMenu = "Main Menu";
        public const string Quit = "Quit";

        public const string HowToPlayTitle = "HOW TO PLAY";

        /// <summary>The how-to-play card, the same in both engines.</summary>
        public const string HowToPlay =
            "The rock hyraxes pop out of their burrows to forage. Keep them safe!\n\n" +
            "SHOOT (left click) the predators that stalk them: eagles diving from the sky,\n" +
            "snakes in the grass, big cats, elephants and hippos. Shoot falling rocks before they land.\n\n" +
            "NEVER shoot a hyrax: it spooks them, costs points and breaks your combo.\n" +
            "Three hyraxes caught = one life lost. A predator that RUSHES the screen costs a life: stop it fast!\n\n" +
            "RELOAD with right click, Space or R (8 pellets).\n" +
            "Chain tags for a combo multiplier (up to x8). Tag fast (QUICK), dead centre (BULLSEYE),\n" +
            "at the last moment (CLOSE CALL) or two at once (DOUBLE) for bonus points.\n" +
            "Shoot the GOLDEN ACACIA POD for an extra life and a free reload.\n\n" +
            "TAB switches between the Godot and Unity versions of the game, live.";

        public const string Credits = "Studio Awawas  ·  COMP394  ·  Hyrax calls: Lee Koren (Ein Gedi, CC BY), mamushkin (Freesound, CC0), \"awawa\" meme clip (student project, not for sale)";

        public static string Score(int score) => score.ToString();
        public static string Combo(int combo, int multiplier) => $"x{multiplier}   combo {combo}";
        public static string Lives(int lives) => $"LIVES  {lives}";
        public static string Ammo(int ammo, int maxAmmo) => $"AMMO  {ammo} / {maxAmmo}";
        public static string StageButton(StageDef stage, int best) => $"{stage.DisplayName}      Best: {best}";

        /// <summary>Reload prompt for the current state, or null to hide it.</summary>
        public static string ReloadLine(bool reloading, int ammo) =>
            reloading ? Reloading : ammo == 0 ? ReloadPrompt : null;

        public static string ResultsTitle(RunResults results) => results.Cleared ? "STAGE CLEAR!" : "COLONY OVERRUN";

        public static string ResultsBody(RunResults r)
        {
            var lines = new List<string>
            {
                r.StageName,
                $"RANK  {r.Grade}",
                "",
                $"Score:  {r.Score}",
                $"Accuracy:  {(int)MathF.Round(r.Accuracy * 100f, MidpointRounding.AwayFromZero)}%   (+{r.AccuracyBonus})",
                $"Best combo:  {r.MaxCombo}   (+{r.ComboBonus})",
                $"Hyraxes saved:  {r.Saved} / {r.Spawned}   (+{r.SaveBonus})",
                "",
                $"FINAL SCORE:  {r.FinalScore}",
                r.Rank == 0 ? "NEW HIGH SCORE!"
                    : r.Rank > 0 ? $"#{r.Rank + 1} on the board   (best {r.Best})"
                    : $"Best:  {r.Best}",
            };
            return string.Join("\n", lines);
        }
    }
}
