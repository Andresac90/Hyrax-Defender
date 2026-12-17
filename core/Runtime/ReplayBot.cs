using System;

namespace HyraxDefender.Core
{
    /// <summary>
    /// A scripted player used to prove that the Godot build, the Unity build and the
    /// plain .NET tests all run the exact same game. Each step it either reloads or names
    /// a point to shoot at; the caller turns that point into a shot (the engines go
    /// through their own camera and screen maths to do it).
    /// </summary>
    public static class ReplayBot
    {
        /// <summary>Shoot at most once every this many steps (about 3 shots a second).</summary>
        public const int StepsBetweenShots = 20;

        /// <summary>
        /// What the bot does this step. Returns true and sets <paramref name="target"/> to
        /// shoot; returns false otherwise (it may have reloaded instead).
        /// </summary>
        public static bool Decide(Run run, out Vec3 target)
        {
            target = Vec3.Zero;
            if (!run.Score.RunActive)
                return false;
            if (run.Score.Ammo == 0)
            {
                run.Reload();
                return false;
            }
            if (run.StepCount % StepsBetweenShots != 0 || run.Score.Reloading)
                return false;

            // Every 7th shot deliberately misses, and every 31st hits a hyrax, so misses,
            // combo breaks and spooks are part of the replay too.
            int shotIndex = run.StepCount / StepsBetweenShots;
            Pose camera = run.Camera;
            if (shotIndex % 31 == 30)
            {
                foreach (var actor in run.Actors)
                {
                    if (actor.Kind == ActorKind.Hyrax && actor.HitEnabled && InFront(camera, actor.HitCenter))
                    {
                        target = actor.HitCenter;
                        return true;
                    }
                }
            }
            if (shotIndex % 7 == 6)
            {
                target = camera.Position + camera.Forward * 30f + camera.Up * 12f;
                return true;
            }

            Actor best = null;
            float bestDistance = float.MaxValue;
            foreach (var actor in run.Actors)
            {
                if (actor.Kind == ActorKind.Hyrax || !actor.HitEnabled || !InFront(camera, actor.HitCenter))
                    continue;
                float distance = Vec3.Distance(camera.Position, actor.HitCenter);
                if (actor is Predator { State: Predator.Mode.Rushing })
                    distance -= 100f; // like a person would: deal with the lunge first
                if (distance < bestDistance)
                {
                    best = actor;
                    bestDistance = distance;
                }
            }
            if (best == null)
                return false;
            target = best.HitCenter;
            return true;
        }

        static bool InFront(Pose camera, Vec3 point)
        {
            Vec3 toPoint = point - camera.Position;
            float along = Vec3.Dot(toPoint, camera.Forward);
            if (along < 2f || toPoint.Length > Run.ShotRange * 0.5f)
                return false;
            // Inside the horizontal view (wider than the 70 degree vertical one), so the point is on screen.
            return along / toPoint.Length > MathF.Cos(42f * MathF.PI / 180f);
        }

        /// <summary>One line that sums up a finished run; equal lines mean an identical game.</summary>
        public static string Digest(Run run)
        {
            var s = run.Score;
            return $"steps={run.StepCount} score={s.Score} combo={s.MaxCombo} lives={s.Lives} " +
                   $"fired={s.ShotsFired} hit={s.ShotsHit} spawned={s.HyraxesSpawned} " +
                   $"saved={s.HyraxesSaved} captured={s.HyraxesCaptured} final={s.Results?.FinalScore ?? -1}";
        }
    }
}
