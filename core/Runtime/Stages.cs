using System;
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
        public float DurationSec = 130f;

        // Pacing
        public float FirstEncounterDelay = 0.6f;
        public float EncounterIntervalMin = 1.1f;
        public float EncounterIntervalMax = 1.75f;
        /// <summary>How long a hyrax stays out before escaping safely.</summary>
        public float HyraxExposureTime = 2.9f;

        // Threat weights
        public float EagleWeight = 1f;
        public float LeopardWeight = 1f;
        public float SnakeWeight = 1f;
        public float RockWeight = 0.5f;
        /// <summary>Chance that a ground predator breaks off and rushes the screen.</summary>
        public float RushChance = 0.15f;
        /// <summary>Chance of a second, simultaneous encounter: (start, end) of the track.</summary>
        public float DoubleChanceStart = 0.15f;
        public float DoubleChanceEnd = 0.5f;
        /// <summary>Encounter interval multiplier at the end of the track (the pace ramps up).</summary>
        public float EndIntervalScale = 0.65f;

        // Difficulty and AI
        /// <summary>Easy, Medium or Hard: the stages are the three difficulty levels, unlocked in order.</summary>
        public string Difficulty = "Easy";
        /// <summary>Chance an eagle threat comes as a flock of smaller eagles (flocking AI).</summary>
        public float FlockChance = 0.2f;
        /// <summary>Chance a predator dodges a flash-pellet that whizzes past it (evade AI).</summary>
        public float EvadeChance = 0.35f;
        /// <summary>Procedurally placed boulders near the track that ground predators path around.</summary>
        public float BoulderDensity = 0.35f;

        // Look
        public Rgb GroundColor = new Rgb(0.62f, 0.5f, 0.36f);
        public Rgb PropColor = new Rgb(0.5f, 0.42f, 0.36f);
        public float PropDensity = 0.6f;

        // Light (both engines build their sun, sky, fog and grading from these)
        /// <summary>Sun height above the horizon and compass direction, degrees.</summary>
        public float SunElevation = 40f, SunAzimuth = 35f;
        public Rgb SunColor = new Rgb(1f, 0.9f, 0.75f);
        public float SunEnergy = 1.35f;
        /// <summary>Soft bounce light from the opposite side (no shadows).</summary>
        public Rgb FillColor = new Rgb(0.55f, 0.65f, 0.9f);
        public float FillEnergy = 0.3f;
        public Rgb SkyTop = new Rgb(0.26f, 0.5f, 0.86f);
        public Rgb SkyHorizon = new Rgb(0.92f, 0.8f, 0.64f);
        public Rgb SkyGround = new Rgb(0.36f, 0.29f, 0.21f);
        public float AmbientEnergy = 0.9f;
        public Rgb FogColor = new Rgb(0.9f, 0.8f, 0.66f);
        public float FogDensity = 0.007f;

        /// <summary>Direction the sunlight travels (from the sun toward the ground), core space.</summary>
        public Vec3 SunDirection
        {
            get
            {
                float e = SunElevation * MathF.PI / 180f, a = SunAzimuth * MathF.PI / 180f;
                return new Vec3(-MathF.Cos(e) * MathF.Sin(a), -MathF.Sin(e), -MathF.Cos(e) * MathF.Cos(a));
            }
        }
    }

    /// <summary>The stages, in menu order. The one place stage tuning lives, for both engines.</summary>
    public static class Stages
    {
        public static readonly StageDef Canyon = new StageDef
        {
            Id = "canyon",
            DisplayName = "Canyon",
            Difficulty = "Easy",
            FlockChance = 0.25f,
            EvadeChance = 0.3f,
            BoulderDensity = 0.3f,
            Description = "Tall red walls and plenty of eagles diving from above.",
            RngSeed = 1101,
            DurationSec = 100f,
            EagleWeight = 1.6f,
            LeopardWeight = 0.8f,
            SnakeWeight = 0.6f,
            RockWeight = 1f,
            RushChance = 0.18f,
            GroundColor = new Rgb(0.84f, 0.58f, 0.42f),
            PropColor = new Rgb(0.86f, 0.5f, 0.38f),
            PropDensity = 0.8f,
            // Late afternoon: low warm sun raking across red rock.
            SunElevation = 26f, SunAzimuth = 50f,
            SunColor = new Rgb(1f, 0.9f, 0.74f), SunEnergy = 1.4f,
            FillColor = new Rgb(0.6f, 0.7f, 1f), FillEnergy = 0.35f,
            SkyTop = new Rgb(0.3f, 0.6f, 0.95f), SkyHorizon = new Rgb(0.98f, 0.88f, 0.74f), SkyGround = new Rgb(0.6f, 0.45f, 0.35f),
            AmbientEnergy = 0.75f,
            FogColor = new Rgb(0.95f, 0.86f, 0.74f), FogDensity = 0.002f,
        };

        public static readonly StageDef Scrubland = new StageDef
        {
            Id = "scrubland",
            DisplayName = "Scrubland",
            Difficulty = "Medium",
            FlockChance = 0.35f,
            EvadeChance = 0.5f,
            BoulderDensity = 0.45f,
            Description = "Dry brush hides snakes and stalking leopards.",
            RngSeed = 2202,
            DurationSec = 105f,
            EncounterIntervalMin = 1.0f,
            EncounterIntervalMax = 1.6f,
            EagleWeight = 0.7f,
            LeopardWeight = 1.2f,
            SnakeWeight = 1.4f,
            RockWeight = 0.2f,
            RushChance = 0.22f,
            GroundColor = new Rgb(0.72f, 0.7f, 0.42f),
            PropColor = new Rgb(0.5f, 0.68f, 0.38f),
            PropDensity = 0.55f,
            // Bright, hazy midday over dry grass.
            SunElevation = 52f, SunAzimuth = 20f,
            SunColor = new Rgb(1f, 0.96f, 0.86f), SunEnergy = 1.4f,
            FillColor = new Rgb(0.6f, 0.75f, 1f), FillEnergy = 0.35f,
            SkyTop = new Rgb(0.28f, 0.62f, 0.98f), SkyHorizon = new Rgb(0.9f, 0.94f, 0.86f), SkyGround = new Rgb(0.5f, 0.5f, 0.3f),
            AmbientEnergy = 0.75f,
            FogColor = new Rgb(0.88f, 0.92f, 0.86f), FogDensity = 0.0018f,
        };

        public static readonly StageDef RockyOutcrop = new StageDef
        {
            Id = "rocky_outcrop",
            DisplayName = "Rocky Outcrop",
            Difficulty = "Hard",
            FlockChance = 0.5f,
            EvadeChance = 0.7f,
            BoulderDensity = 0.6f,
            Description = "Fast and dense: every predator type, falling rocks, and frequent rushes.",
            RngSeed = 3303,
            DurationSec = 110f,
            EncounterIntervalMin = 0.85f,
            EncounterIntervalMax = 1.35f,
            HyraxExposureTime = 2.6f,
            DoubleChanceStart = 0.25f,
            DoubleChanceEnd = 0.6f,
            EagleWeight = 1f,
            LeopardWeight = 1f,
            SnakeWeight = 1f,
            RockWeight = 0.8f,
            RushChance = 0.3f,
            GroundColor = new Rgb(0.64f, 0.58f, 0.5f),
            PropColor = new Rgb(0.6f, 0.57f, 0.52f),
            PropDensity = 0.7f,
            // Golden hour over granite: a low amber sun, deep blue sky, long shadows.
            SunElevation = 16f, SunAzimuth = -35f,
            SunColor = new Rgb(1f, 0.78f, 0.52f), SunEnergy = 1.5f,
            FillColor = new Rgb(0.55f, 0.65f, 0.95f), FillEnergy = 0.4f,
            SkyTop = new Rgb(0.22f, 0.4f, 0.75f), SkyHorizon = new Rgb(1f, 0.8f, 0.56f), SkyGround = new Rgb(0.42f, 0.36f, 0.3f),
            AmbientEnergy = 0.7f,
            FogColor = new Rgb(0.96f, 0.82f, 0.64f), FogDensity = 0.0022f,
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
