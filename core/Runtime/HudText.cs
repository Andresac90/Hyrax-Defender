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
        public const string ReloadPrompt = "RELOAD!   Right-click / Space   (controller: X)";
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
            "GOAL: rock hyraxes pop out of their rock crevices to forage. Keep the colony safe!\n" +
            "WIN: reach the end of the trail with at least one life.   LOSE: run out of lives.\n\n" +
            "SHOOT the predators that hunt them: eagles (sometimes a whole flock), snakes, big cats,\n" +
            "elephants and hippos. Shoot falling rocks before they land. Predators dodge near misses!\n" +
            "NEVER shoot a hyrax: it spooks them, costs points and breaks your combo.\n" +
            "3 hyraxes caught = 1 life lost. A predator that RUSHES the screen costs a life: stop it fast!\n\n" +
            "PLAYER 1: mouse to aim, left click to shoot, right click / Space / R to reload.\n" +
            "PLAYER 2: controller stick or arrows to aim, A / RT / Enter to shoot, X / Right Shift to reload.\n" +
            "Playing solo? The controller works for Player 1 too.   E / Y: whistle.   Esc / Start: pause.\n" +
            "Each player has 8 pellets. Score and lives are shared.\n\n" +
            "REWARDS (shoot them): golden pod = extra life, marula = 750 points,\n" +
            "water gourd = bottomless pellets, whistle = stored power-up that sends every hyrax to safety.\n" +
            "Chain tags for a combo (up to x8). QUICK, BULLSEYE, CLOSE CALL and DOUBLE tags earn bonuses.\n\n" +
            "Beat Easy to unlock Medium; beat Medium to unlock Hard.   TAB swaps to the Godot version live.\n\n" +
            Team + "\n" + Credits;

        public const string Team = "Studio Awawas: Mario Andres Acevedo Pico, Hassan Sharif Abbud Gonzalez, Xiaowei Xue, Minhwi Oh.";

        public const string Credits = "Hyrax calls: Lee Koren (CC BY), mamushkin (CC0), \"awawa\" meme clip.";

        public static string Score(int score) => score.ToString();
        public static string Combo(int combo, int multiplier) => $"x{multiplier}   combo {combo}";
        public static string Lives(int lives) => $"LIVES  {lives}";
        public static string Ammo(int ammo, int maxAmmo) => $"AMMO  {ammo} / {maxAmmo}";
        public static string StageButton(StageDef stage, int best) => $"{stage.DisplayName}      Best: {best}";

        /// <summary>Reload prompt for the current state, or null to hide it.</summary>
        public static string ReloadLine(bool reloading, int ammo) =>
            reloading ? Reloading : ammo == 0 ? ReloadPrompt : null;

        public static string ResultsTitle(RunResults results) => results.Cleared ? "STAGE CLEAR!" : "GAME OVER";

        public static string Whistles(int count) => count > 0 ? $"WHISTLE x{count}  [E]" : "";

        public static string Difficulty(StageDef stage, bool unlocked) =>
            unlocked ? $"{stage.Difficulty}  -  {stage.DisplayName}" : $"{stage.Difficulty}  (locked)";

        public static string ResultsBody(RunResults r)
        {
            var lines = new List<string>
            {
                $"{r.StageName}  ({r.Difficulty})",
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
                    : r.Best > 0 ? $"Best:  {r.Best}" : "",
            };
            if (r.Players == 2)
                lines.Insert(3, $"P1: {r.PlayerPoints[0]} pts, {Percent(r.PlayerAccuracy[0])} hits    P2: {r.PlayerPoints[1]} pts, {Percent(r.PlayerAccuracy[1])} hits");
            if (r.Unlocked != null)
                lines.Add($"{r.Unlocked.ToUpperInvariant()} UNLOCKED!");
            return string.Join("\n", lines);
        }

        static string Percent(float ratio) => $"{(int)MathF.Round(ratio * 100f, MidpointRounding.AwayFromZero)}%";
    }
}
