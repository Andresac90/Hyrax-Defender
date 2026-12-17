using HyraxDefender.Core;
using UnityEngine;
using Pose = HyraxDefender.Core.Pose;

namespace HyraxDefender
{
    /// <summary>What carries over between scenes: the chosen stage and the high-score board.</summary>
    public static class Session
    {
        /// <summary>Stage picked in the main menu; null when Level is played directly.</summary>
        public static StageDef SelectedStage;

        /// <summary>A run handed over by the Godot build, to continue when Level loads.</summary>
        public static RunRecord PendingResume;

        /// <summary>How the last run ended, for the Game Over scene.</summary>
        public static RunResults LastResults;

        public const string MainMenuScene = "MainMenu";
        public const string InstructionsScene = "Instructions";
        public const string OptionsScene = "Options";
        public const string GameOverScene = "GameOver";

        /// <summary>Each difficulty has its own level scene: Level_Easy, Level_Medium, Level_Hard.</summary>
        public static string LevelScene(StageDef stage) => "Level_" + stage.Difficulty;

        /// <summary>The level Play starts: the one picked in Options, if it's unlocked.</summary>
        public static StageDef PlayStage =>
            SelectedStage != null && Progression.IsUnlocked(SelectedStage) ? SelectedStage : Stages.Canyon;

        static HighScores _board;

        /// <summary>Shared with the Godot build, so both show the same best scores.</summary>
        public static HighScores Board => _board ??= new HighScores(EngineSwitch.HighScoresPath);

        // Enter Play Mode Options skip domain reload, so statics are reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            SelectedStage = null;
            PendingResume = null;
            LastResults = null;
            _board = null;
        }
    }

    /// <summary>Core space is Unity space (x right, y up, z forward), so this is a straight copy.</summary>
    public static class CoreSpace
    {
        public static Vector3 ToUnity(this Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Vec3 ToCore(this Vector3 v) => new Vec3(v.x, v.y, v.z);
        public static Color ToUnity(this Rgb c) => new Color(c.R, c.G, c.B);
        public static Quaternion Rotation(this Pose pose) => Quaternion.LookRotation(pose.Forward.ToUnity(), pose.Up.ToUnity());
    }
}
