using System.Collections.Generic;

namespace HyraxDefender.Core
{
    public enum ActorKind { Hyrax, Predator, Rock, Bonus }

    /// <summary>Every kind of animal or object that can appear in a run. Views map each to a model.</summary>
    public enum Species { Hyrax, FallingRock, Eagle, Snake, Leopard, Lion, Tiger, Elephant, Hippo, GoldenPod }

    /// <summary>Shot hit volume, relative to the actor's position. Boxes turn with the actor's facing.</summary>
    public readonly struct HitShape
    {
        public readonly bool IsBox;
        public readonly Vec3 Center;
        public readonly float Radius;
        /// <summary>Full box size: x = width, y = height, z = length along the facing.</summary>
        public readonly Vec3 Size;

        HitShape(bool isBox, Vec3 center, float radius, Vec3 size)
        {
            IsBox = isBox; Center = center; Radius = radius; Size = size;
        }

        public static HitShape Sphere(Vec3 center, float radius) => new HitShape(false, center, radius, Vec3.Zero);
        public static HitShape Box(Vec3 center, Vec3 size) => new HitShape(true, center, 0f, size);
    }

    public sealed class PredatorStats
    {
        public float Speed = 5.5f;
        public int Points = 100;
        public int RushPoints = 200;
        public bool CanRush = true;
        public float RushTimeLimit = 1.15f;
        public bool Flies;
        /// <summary>Height above the hyrax this predator strikes at.</summary>
        public float StrikeHeight = 0.3f;
        public float SpawnSideDistance = 10f;
        public float SpawnHeight;
        public HitShape Hit;
    }

    public static class SpeciesCatalog
    {
        public static readonly HitShape HyraxHit = HitShape.Sphere(new Vec3(0f, 0.4f, 0f), 0.55f);
        public static readonly HitShape RockHit = HitShape.Sphere(Vec3.Zero, 0.8f);
        public const float RockFallAcceleration = 6f;
        public const int RockPoints = 50;
        /// <summary>Golden acacia pod: a generous target, it's a reward.</summary>
        public static readonly HitShape PodHit = HitShape.Sphere(Vec3.Zero, 0.75f);
        public const int PodPoints = 500;

        static PredatorStats FourLegged() => new PredatorStats
        {
            Speed = 8.5f,
            SpawnSideDistance = 11f,
            Hit = HitShape.Sphere(new Vec3(0f, 0.6f, 0f), 0.9f),
        };

        static readonly Dictionary<Species, PredatorStats> Predators = new Dictionary<Species, PredatorStats>
        {
            [Species.Eagle] = new PredatorStats
            {
                Speed = 10f,
                Points = 150,
                CanRush = false,
                Flies = true,
                SpawnSideDistance = 6f,
                SpawnHeight = 9f,
                Hit = HitShape.Sphere(Vec3.Zero, 1f),
            },
            [Species.Snake] = new PredatorStats
            {
                Speed = 4.5f,
                Points = 120,
                StrikeHeight = 0.2f,
                SpawnSideDistance = 5f,
                Hit = HitShape.Box(new Vec3(0f, 0.3f, 0f), new Vec3(1f, 0.8f, 2.6f)),
            },
            [Species.Leopard] = FourLegged(),
            [Species.Lion] = FourLegged(),
            [Species.Tiger] = FourLegged(),
            [Species.Elephant] = FourLegged(),
            [Species.Hippo] = FourLegged(),
        };

        /// <summary>A "leopard" threat picks one of these at random.</summary>
        public static readonly Species[] FourLeggedSpecies =
            { Species.Leopard, Species.Lion, Species.Tiger, Species.Elephant, Species.Hippo };

        public static PredatorStats Predator(Species species) => Predators[species];
    }
}
