using System;
using System.Collections.Generic;
using System.IO;

namespace HyraxDefender.Core.Tests
{
    /// <summary>
    /// Plain .NET checks for the shared core (no engine needed):
    ///   dotnet run --project tests/Core.Tests
    /// Prints the replay digest for each stage; the Godot and Unity builds print the same
    /// lines when started with --replay.
    /// </summary>
    static class Program
    {
        static int _failures;

        static int Main(string[] args)
        {

            Check("PCG32 is deterministic", new Rng(42).NextUInt() == new Rng(42).NextUInt());
            Check("PCG32 floats stay in [0,1)", AllFloatsInRange());
            ScoringRules();
            HitTests();
            HighScoreFile();
            FrameRateIndependence();
            HandoffResume();

            Console.WriteLine();
            foreach (var stage in Stages.All)
            {
                string first = Replay.Run(stage);
                string second = Replay.Run(stage);
                Check($"replay of {stage.Id} is repeatable", first == second);
                Console.WriteLine($"REPLAY {stage.Id}: {first}");
            }

            ArcadeFeatures();
            EngineLinkHandshake();

            Console.WriteLine(_failures == 0 ? "\nAll core checks passed." : $"\n{_failures} check(s) FAILED.");
            return _failures == 0 ? 0 : 1;
        }

        /// <summary>The bot's Canyon run shows off every arcade feature at least once.</summary>
        static void ArcadeFeatures()
        {
            var run = new Core.Run(Stages.Canyon);
            var labels = new HashSet<string>();
            var banners = new HashSet<string>();
            int pods = 0, podRewards = 0;
            run.FeedbackRaised += f =>
            {
                if (f.Label != null)
                    foreach (string l in f.Label.Split("  "))
                        labels.Add(l);
                if (f.Kind == FeedbackKind.Bonus || f.Kind == FeedbackKind.ExtraLife)
                    podRewards++;
            };
            run.Announced += (text, danger) => banners.Add(text.StartsWith("COMBO") ? "COMBO" : text);
            run.ActorSpawned += a => { if (a.Species == Species.GoldenPod) pods++; };
            run.Start();
            while (run.Score.RunActive)
                Replay.StepWithBot(run);
            Console.WriteLine($"ARCADE labels={string.Join(",", labels)} banners={string.Join(",", banners)} pods={pods} rewards={podRewards} grade={run.Score.Results.Grade}");
            Check("arcade: quick draw and bullseye happen", labels.Contains("QUICK") && labels.Contains("BULLSEYE"));
            Check("arcade: two stampedes and the final stretch", banners.Contains("STAMPEDE!") && banners.Contains("FINAL STRETCH!"));
            Check("arcade: golden pods appear and pay out", pods >= 3 && podRewards >= 1);
            Check("arcade: results carry a grade", "SABCD".Contains(run.Score.Results.Grade));

            var keeper = new Core.Run(Stages.Canyon).Score;
            var r = new RunResults { Cleared = true, Spawned = 10, Saved = 10, Accuracy = 1f, LivesLeft = 3 };
            Check("grade: perfect run is S", ScoreKeeper.GradeFor(r) == "S");
            r.Cleared = false;
            Check("grade: failed run is C at best", ScoreKeeper.GradeFor(r) == "C");
        }

        /// <summary>Godot active, Unity standby, in one process with native windows off: switch and back.</summary>
        static void EngineLinkHandshake()
        {
            NativeWindow.Enabled = false;
            var godot = EngineLink.Start(EngineSwitch.Godot, null, new string[0], canLaunch: false);
            var unity = EngineLink.Start(EngineSwitch.Unity, null, new[] { EngineLink.StandbyArgument }, canLaunch: false);
            var run = new Core.Run(Stages.Scrubland);
            run.Start();
            while (run.StepCount < 900)
                Replay.StepWithBot(run);

            Check("link: standby is ready", godot.BeginSwitch(run.Record, false) == null);
            EngineLink.WakeOrder order = null;
            for (int i = 0; i < 5 && order == null; i++)
                order = unity.Tick();
            Check("link: standby gets the run", order?.Run != null && order.Run.Serialize() == run.Record.Serialize());
            var resumed = Core.Run.Resume(order.Run, null);
            Check("link: resumed run matches", ReplayBot.Digest(resumed) == ReplayBot.Digest(run));
            unity.Acknowledge();
            godot.Tick();
            Check("link: roles swap", godot.TakeSwitchResult() == EngineLink.SwitchState.Done &&
                                      godot.CurrentRole == EngineLink.Role.Standby && unity.CurrentRole == EngineLink.Role.Active);

            System.Threading.Thread.Sleep(300);
            godot.Tick();
            unity.Tick();
            Check("link: and back to the menu", unity.BeginSwitch(null, false) == null);
            order = null;
            for (int i = 0; i < 5 && order == null; i++)
                order = godot.Tick();
            Check("link: menu order has no run", order != null && order.Run == null);
            godot.Acknowledge();
            unity.Tick();
            Check("link: roles swap back", unity.TakeSwitchResult() == EngineLink.SwitchState.Done && godot.CurrentRole == EngineLink.Role.Active);

            unity.Shutdown();
            System.Threading.Thread.Sleep(300);
            godot.Shutdown();
        }

        static void Check(string name, bool ok)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
            if (!ok)
                _failures++;
        }

        static bool AllFloatsInRange()
        {
            var rng = new Rng(7);
            for (int i = 0; i < 100000; i++)
            {
                float f = rng.NextFloat();
                if (f < 0f || f >= 1f)
                    return false;
            }
            return true;
        }

        static void ScoringRules()
        {
            var run = new Run(Stages.Canyon);
            run.Start();
            var s = run.Score;
            Check("starts with 3 lives and 8 pellets", s.Lives == 3 && s.Ammo == 8);
            for (int i = 0; i < 5; i++)
                s.Tag(100);
            Check("5th tag reaches x2 and already scores double", s.Multiplier == 2 && s.Score == 600);
            s.Tag(100);
            Check("6th tag scores double", s.Score == 800);
            s.HyraxSpooked();
            Check("spooking breaks the combo and costs 100", s.Combo == 0 && s.Score == 700);
            s.HyraxCaptured(); s.HyraxCaptured();
            Check("two captures keep all lives", s.Lives == 3);
            s.HyraxCaptured();
            Check("third capture costs a life", s.Lives == 2);
            s.TakeDamage(); s.TakeDamage();
            Check("losing the last life ends the run", !s.RunActive && s.Results != null && !s.Results.Cleared);
        }

        static void HitTests()
        {
            var run = new Run(Stages.Canyon);
            run.Start();
            for (int i = 0; i < 60 * 30 && run.Actors.Count < 2; i++)
                run.Step();
            Actor target = null;
            foreach (var actor in run.Actors)
                if (actor.Kind != ActorKind.Hyrax && actor.HitEnabled)
                    target = actor;
            Check("an encounter spawned a threat", target != null);
            if (target == null)
                return;
            Vec3 eye = run.Camera.Position;
            var shot = run.Fire(eye, target.HitCenter - eye);
            Check("aiming at a threat's centre hits it", shot.Fired && shot.Hit && !target.HitEnabled);
            var miss = run.Fire(eye, Vec3.Up);
            Check("shooting the sky misses", miss.Fired && !miss.Hit);
        }

        static void HighScoreFile()
        {
            string path = Path.Combine(Path.GetTempPath(), $"hd-scores-{Guid.NewGuid():N}.json");
            var board = new HighScores(path);
            board.Submit("canyon", 100);
            board.Submit("canyon", 300);
            int rank = board.Submit("canyon", 200);
            var reloaded = new HighScores(path);
            Check("high scores survive a reload, best first", rank == 1 && reloaded.GetBest("canyon") == 300 &&
                                                               reloaded.GetScores("canyon").Count == 3);
            File.Delete(path);
        }

        static void HandoffResume()
        {
            // Play half a stage, hand the record over as text, rebuild it, and finish both
            // copies with the same bot: they must end identically.
            foreach (var stage in Stages.All)
            {
                var original = new Run(stage);
                original.Start();
                int half = (int)(stage.DurationSec * 30f);
                while (original.StepCount < half && original.Score.RunActive)
                    Replay.StepWithBot(original);
                string text = original.Record.Serialize();
                var resumed = Run.Resume(RunRecord.Parse(text), null);
                bool sameAtHandoff = ReplayBot.Digest(resumed) == ReplayBot.Digest(original) &&
                                     resumed.Actors.Count == original.Actors.Count;
                while (original.Score.RunActive)
                    Replay.StepWithBot(original);
                while (resumed.Score.RunActive)
                    Replay.StepWithBot(resumed);
                Check($"{stage.Id}: run resumed from its record matches at handoff and at the end",
                    sameAtHandoff && ReplayBot.Digest(resumed) == ReplayBot.Digest(original));
            }
        }

        static void FrameRateIndependence()
        {
            // The same 20 simulated seconds at 30, 60 and 144 fps must give the same state.
            var digests = new List<string>();
            foreach (float fps in new[] { 30f, 60f, 144f })
            {
                var run = new Run(Stages.RockyOutcrop);
                run.Start();
                int frames = (int)(20f * fps);
                for (int i = 0; i < frames; i++)
                    run.Update(1f / fps);
                while (run.StepCount < 1200)
                    run.Step();
                digests.Add($"{run.StepCount}|{run.Actors.Count}|{run.Score.HyraxesSpawned}|{run.Score.HyraxesCaptured}");
            }
            Check($"same game at 30/60/144 fps ({digests[0]})", digests[0] == digests[1] && digests[1] == digests[2]);
        }
    }

    /// <summary>The replay as the .NET tests run it: aim straight from the camera at the bot's target.</summary>
    static class Replay
    {
        public static string Run(StageDef stage)
        {
            var run = new Core.Run(stage);
            run.Start();
            while (run.Score.RunActive)
                StepWithBot(run);
            return ReplayBot.Digest(run);
        }

        public static void StepWithBot(Core.Run run)
        {
            run.Step();
            if (ReplayBot.Decide(run, out Vec3 target))
                run.Fire(run.Camera.Position, target - run.Camera.Position);
        }
    }
}
