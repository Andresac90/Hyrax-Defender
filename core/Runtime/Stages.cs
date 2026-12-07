using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>Tuning and look for one stage.</summary>
    public sealed class StageDef
    {
        public string Id = "stage";
        public string DisplayName = "Stage";
        public string Description = "";
        /// <summary>Same seed = same encounter pattern every run, so players can learn it.</summary>
        public int RngSeed = 1;
        /// <summary>Time for the camera to travel the whole rail.</summary>
        public float DurationSec = 180f;

        // Pacing
        public float FirstEncounterDelay = 2f;
        public float EncounterIntervalMin = 2.5f;
        public float EncounterIntervalMax = 4f;
        /// <summary>How long a hyrax stays out before escaping safely.</summary>
        public float HyraxExposureTime = 4.5f;

        // Threat weights
        public float EagleWeight = 1f;
        public float LeopardWeight = 1f;
        public float SnakeWeight = 1f;
        public float RockWeight = 0.5f;
        /// <summary>Chance that a ground predator breaks off and rushes the screen.</summary>
        public float RushChance = 0.15f;

        // Look
        public Rgb GroundColor = new Rgb(0.62f, 0.5f, 0.36f);
        public Rgb PropColor = new Rgb(0.5f, 0.42f, 0.36f);
        public float PropDensity = 0.6f;
    }

    /// <summary>The stages, in menu order. The one place stage tuning lives, for both engines.</summary>
    public static class Stages
    {
        public static readonly StageDef Canyon = new StageDef
        {
            Id = "canyon",
            DisplayName = "Canyon",
            Description = "Tall red walls and plenty of eagles diving from above.",
            RngSeed = 1101,
            DurationSec = 180f,
            EagleWeight = 1.6f,
            LeopardWeight = 0.8f,
            SnakeWeight = 0.6f,
            RockWeight = 1f,
            RushChance = 0.12f,
            GroundColor = new Rgb(0.7f, 0.42f, 0.28f),
            PropColor = new Rgb(0.62f, 0.34f, 0.22f),
            PropDensity = 0.8f,
        };

        public static readonly StageDef Scrubland = new StageDef
        {
            Id = "scrubland",
            DisplayName = "Scrubland",
            Description = "Dry brush hides snakes and stalking leopards.",
            RngSeed = 2202,
            DurationSec = 200f,
            EagleWeight = 0.7f,
            LeopardWeight = 1.2f,
            SnakeWeight = 1.4f,
            RockWeight = 0.2f,
            RushChance = 0.18f,
            GroundColor = new Rgb(0.6f, 0.56f, 0.34f),
            PropColor = new Rgb(0.36f, 0.42f, 0.22f),
            PropDensity = 0.55f,
        };

        public static readonly StageDef RockyOutcrop = new StageDef
        {
            Id = "rocky_outcrop",
            DisplayName = "Rocky Outcrop",
            Description = "Fast and dense: every predator type, falling rocks, and frequent rushes.",
            RngSeed = 3303,
            DurationSec = 220f,
            EncounterIntervalMin = 1.8f,
            EncounterIntervalMax = 3f,
            HyraxExposureTime = 4f,
            EagleWeight = 1f,
            LeopardWeight = 1f,
            SnakeWeight = 1f,
            RockWeight = 0.8f,
            RushChance = 0.25f,
            GroundColor = new Rgb(0.52f, 0.5f, 0.46f),
            PropColor = new Rgb(0.45f, 0.44f, 0.42f),
            PropDensity = 0.7f,
        };

        public static readonly IReadOnlyList<StageDef> All = new[] { Canyon, Scrubland, RockyOutcrop };

        public static StageDef ById(string id)
        {
            foreach (var stage in All)
                if (stage.Id == id)
                    return stage;
            return null;
        }
    }
}
