using System.IO;
using HyraxDefender.Core;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>What carries over between scenes: the chosen stage and the high-score board.</summary>
    public static class Session
    {
        /// <summary>Stage picked in the main menu; null when Level is played directly.</summary>
        public static StageDef SelectedStage;

        static HighScores _board;

        public static HighScores Board =>
            _board ??= new HighScores(Path.Combine(Application.persistentDataPath, HighScores.FileName));

        // Enter Play Mode Options skip domain reload, so statics are reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            SelectedStage = null;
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
