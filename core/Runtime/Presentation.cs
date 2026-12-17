using System;
using System.Collections.Generic;

namespace HyraxDefender.Core
{
    /// <summary>A sound for the view to play: a file name (no extension) from the shared audio set.</summary>
    public readonly struct SoundEvent
    {
        public readonly string Name;
        /// <summary>Where it happens (core space); only used when Positional.</summary>
        public readonly Vec3 Point;
        public readonly float Volume;
        public readonly float Pitch;
        /// <summary>True for sounds in the world (animals); false for game and UI sounds.</summary>
        public readonly bool Positional;

        public SoundEvent(string name, Vec3 point, float volume, float pitch, bool positional)
        {
            Name = name; Point = point; Volume = volume; Pitch = pitch; Positional = positional;
        }
    }

    public enum EffectKind
    {
        TagSparks, BonusSparks, Feathers, RockDebris, DustPuff, BurrowDirt,
        SavedSparkles, CaptureDust, SpookPuff, PodSparkle, RushBlast,
    }

    /// <summary>How a particle looks: views map each to their own particle material.</summary>
    public enum ParticleLook { Spark, Puff, Chunk, Feather, Star }

    /// <summary>
    /// One particle burst, described once for both engines: views build an emitter from
    /// these numbers, so the effects match.
    /// </summary>
    public sealed class EffectSpec
    {
        public int Count = 12;
        public ParticleLook Look = ParticleLook.Spark;
        public Rgb ColorA = new Rgb(1f, 1f, 1f);
        public Rgb ColorB = new Rgb(1f, 1f, 1f);
        public float SpeedMin = 2f, SpeedMax = 5f;
        /// <summary>Extra upward speed added to every particle.</summary>
        public float Upward = 1f;
        /// <summary>0 = only straight up, 1 = any direction.</summary>
        public float Spread = 1f;
        public float Gravity = 9f;
        /// <summary>Speed lost per second (air drag), 0..1+.</summary>
        public float Drag = 0.5f;
        public float LifeMin = 0.4f, LifeMax = 0.8f;
        public float SizeMin = 0.08f, SizeMax = 0.16f;
        /// <summary>Size at the end of life relative to the start (puffs grow, sparks shrink).</summary>
        public float EndSize = 0f;
        /// <summary>Glowing (additive, unlit) rather than lit.</summary>
        public bool Glow;
        /// <summary>Particles tumble.</summary>
        public bool Spin;
    }

    /// <summary>The particle bursts in the game.</summary>
    public static class Effects
    {
        static readonly Dictionary<EffectKind, EffectSpec> Specs = new Dictionary<EffectKind, EffectSpec>
        {
            [EffectKind.TagSparks] = new EffectSpec
            {
                Count = 22, Look = ParticleLook.Spark, ColorA = new Rgb(1f, 0.95f, 0.6f), ColorB = new Rgb(1f, 0.6f, 0.15f),
                SpeedMin = 4f, SpeedMax = 9f, Upward = 1.5f, Gravity = 6f, Drag = 1.2f, LifeMin = 0.25f, LifeMax = 0.55f,
                SizeMin = 0.06f, SizeMax = 0.12f, Glow = true,
            },
            [EffectKind.BonusSparks] = new EffectSpec
            {
                Count = 30, Look = ParticleLook.Star, ColorA = new Rgb(1f, 0.9f, 0.3f), ColorB = new Rgb(1f, 1f, 1f),
                SpeedMin = 3f, SpeedMax = 8f, Upward = 2.5f, Gravity = 3f, Drag = 1.5f, LifeMin = 0.5f, LifeMax = 0.9f,
                SizeMin = 0.1f, SizeMax = 0.2f, Glow = true, Spin = true,
            },
            [EffectKind.Feathers] = new EffectSpec
            {
                Count = 14, Look = ParticleLook.Feather, ColorA = new Rgb(0.45f, 0.32f, 0.2f), ColorB = new Rgb(0.95f, 0.92f, 0.85f),
                SpeedMin = 1.5f, SpeedMax = 4f, Upward = 1.5f, Gravity = 1.2f, Drag = 2.5f, LifeMin = 0.9f, LifeMax = 1.6f,
                SizeMin = 0.12f, SizeMax = 0.22f, EndSize = 0.8f, Spin = true,
            },
            [EffectKind.RockDebris] = new EffectSpec
            {
                Count = 18, Look = ParticleLook.Chunk, ColorA = new Rgb(0.5f, 0.45f, 0.4f), ColorB = new Rgb(0.7f, 0.62f, 0.52f),
                SpeedMin = 3f, SpeedMax = 7f, Upward = 3f, Gravity = 14f, Drag = 0.2f, LifeMin = 0.5f, LifeMax = 0.9f,
                SizeMin = 0.1f, SizeMax = 0.26f, EndSize = 0.6f, Spin = true,
            },
            [EffectKind.DustPuff] = new EffectSpec
            {
                Count = 10, Look = ParticleLook.Puff, ColorA = new Rgb(0.78f, 0.68f, 0.52f), ColorB = new Rgb(0.9f, 0.82f, 0.68f),
                SpeedMin = 0.8f, SpeedMax = 2f, Upward = 0.5f, Spread = 1f, Gravity = -0.3f, Drag = 2f, LifeMin = 0.5f, LifeMax = 0.9f,
                SizeMin = 0.25f, SizeMax = 0.5f, EndSize = 1.8f,
            },
            [EffectKind.BurrowDirt] = new EffectSpec
            {
                Count = 12, Look = ParticleLook.Chunk, ColorA = new Rgb(0.45f, 0.34f, 0.24f), ColorB = new Rgb(0.65f, 0.52f, 0.38f),
                SpeedMin = 1.5f, SpeedMax = 3f, Upward = 3f, Spread = 0.5f, Gravity = 12f, Drag = 0.3f, LifeMin = 0.35f, LifeMax = 0.6f,
                SizeMin = 0.05f, SizeMax = 0.1f, EndSize = 0.7f, Spin = true,
            },
            [EffectKind.SavedSparkles] = new EffectSpec
            {
                Count = 16, Look = ParticleLook.Star, ColorA = new Rgb(0.55f, 1f, 0.45f), ColorB = new Rgb(1f, 1f, 0.6f),
                SpeedMin = 0.6f, SpeedMax = 1.8f, Upward = 2.2f, Spread = 0.6f, Gravity = -0.5f, Drag = 1.5f, LifeMin = 0.6f, LifeMax = 1f,
                SizeMin = 0.08f, SizeMax = 0.16f, Glow = true, Spin = true,
            },
            [EffectKind.CaptureDust] = new EffectSpec
            {
                Count = 14, Look = ParticleLook.Puff, ColorA = new Rgb(0.55f, 0.45f, 0.35f), ColorB = new Rgb(0.8f, 0.3f, 0.2f),
                SpeedMin = 1f, SpeedMax = 3f, Upward = 1f, Gravity = -0.2f, Drag = 2f, LifeMin = 0.5f, LifeMax = 0.9f,
                SizeMin = 0.3f, SizeMax = 0.6f, EndSize = 2f,
            },
            [EffectKind.SpookPuff] = new EffectSpec
            {
                Count = 8, Look = ParticleLook.Puff, ColorA = new Rgb(0.9f, 0.9f, 0.95f), ColorB = new Rgb(0.7f, 0.75f, 0.85f),
                SpeedMin = 0.5f, SpeedMax = 1.5f, Upward = 0.8f, Gravity = -0.3f, Drag = 2f, LifeMin = 0.4f, LifeMax = 0.7f,
                SizeMin = 0.2f, SizeMax = 0.4f, EndSize = 1.8f,
            },
            [EffectKind.PodSparkle] = new EffectSpec
            {
                Count = 40, Look = ParticleLook.Star, ColorA = new Rgb(1f, 0.82f, 0.2f), ColorB = new Rgb(1f, 1f, 0.8f),
                SpeedMin = 3f, SpeedMax = 9f, Upward = 2f, Gravity = 2f, Drag = 1.2f, LifeMin = 0.6f, LifeMax = 1.2f,
                SizeMin = 0.12f, SizeMax = 0.24f, Glow = true, Spin = true,
            },
            [EffectKind.RushBlast] = new EffectSpec
            {
                Count = 36, Look = ParticleLook.Spark, ColorA = new Rgb(1f, 1f, 0.8f), ColorB = new Rgb(1f, 0.45f, 0.1f),
                SpeedMin = 6f, SpeedMax = 12f, Upward = 1f, Gravity = 4f, Drag = 1.5f, LifeMin = 0.3f, LifeMax = 0.6f,
                SizeMin = 0.08f, SizeMax = 0.16f, Glow = true,
            },
        };

        public static EffectSpec Get(EffectKind kind) => Specs[kind];
    }

    /// <summary>An effect for the view to spawn.</summary>
    public readonly struct EffectEvent
    {
        public readonly EffectKind Kind;
        public readonly Vec3 Point;
        public EffectEvent(EffectKind kind, Vec3 point) { Kind = kind; Point = point; }
    }

    /// <summary>
    /// Which sound files make up each kind of sound. Variants are picked by the run's
    /// cosmetic random generator, never the gameplay one, so audio can't change a run.
    /// </summary>
    public static class SoundBank
    {
        public static readonly string[] HyraxCalls =
            { "hyrax_awawa_1", "hyrax_awawa_2", "hyrax_awawa_3", "hyrax_awawa_4", "hyrax_awawa_5",
              "hyrax_awawa_1", "hyrax_awawa_2", "hyrax_awawa_3", "hyrax_awawa_4", "hyrax_awawa_5",
              "hyrax_wawa_1", "hyrax_wawa_2", "hyrax_wawa_3", "hyrax_wawa_4", "hyrax_wawa_5",
              "hyrax_twitter_1", "hyrax_twitter_2", "hyrax_twitter_3", "hyrax_chuck_1", "hyrax_chuck_2" };
        public static readonly string[] HyraxAlarm = { "hyrax_alarm_1", "hyrax_alarm_2", "hyrax_alarm_3" };
        /// <summary>The meme "awawa" bouts: the menu's calls and the volume preview.</summary>
        public static readonly string[] Awawa = { "hyrax_awawa_1", "hyrax_awawa_2", "hyrax_awawa_3", "hyrax_awawa_4", "hyrax_awawa_5" };
        public static readonly string[] HyraxHappy = { "hyrax_squeak_1", "hyrax_squeak_2", "hyrax_squeak_3", "hyrax_twitter_1" };
        public static readonly string[] HyraxScream = { "hyrax_scream_1", "hyrax_scream_2" };
        public static readonly string[] HyraxSnort = { "hyrax_snort_1", "hyrax_snort_2", "hyrax_snort_3" };
        public static readonly string[] BigCat = { "growl_1", "growl_2" };

        /// <summary>Music and loops, played by the views.</summary>
        public const string MenuMusic = "music_menu", LevelMusic = "music_level", Ambience = "ambience";
        /// <summary>Played by the views on input.</summary>
        public const string Reload = "reload", DryFire = "dry_fire", UiClick = "ui_click", UiHover = "ui_hover";

        /// <summary>Every file the game uses, so views can preload them.</summary>
        public static IEnumerable<string> All()
        {
            foreach (var group in new[] { HyraxCalls, HyraxAlarm, HyraxHappy, HyraxScream, HyraxSnort, BigCat })
                foreach (var name in group)
                    yield return name;
            foreach (var name in new[]
            {
                "roar", "eagle_screech", "snake_hiss", "elephant_trumpet", "hippo_grunt",
                "tag", "tag_bonus", "rush_stopped", "rock_crash", "rock_fall", "pod_appear", "pod_collect",
                "extra_life", "life_lost", "combo_up", "stampede", "final_stretch", "stage_clear", "game_over", "miss",
                Reload, DryFire, UiClick, UiHover,
            })
                yield return name;
        }

        public static string SpeciesCall(Species species, Rng rng) => species switch
        {
            Species.Eagle => "eagle_screech",
            Species.Snake => "snake_hiss",
            Species.Elephant => "elephant_trumpet",
            Species.Hippo => "hippo_grunt",
            _ => BigCat[rng.Index(BigCat.Length)],
        };
    }
}
