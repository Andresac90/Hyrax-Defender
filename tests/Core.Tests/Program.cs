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
            AiToolkit();
            CoopAndPickups();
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
            run.ActorSpawned += a => { if (a.Kind == ActorKind.Bonus) pods++; };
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

        static void AiToolkit()
        {
            // A*: a rock right between start and goal must be walked around, not through.
            var rock = new List<Obstacle> { new Obstacle(new Vec3(0f, 0f, 5f), 1.5f) };
            var path = NavGrid.FindPath(Vec3.Zero, new Vec3(0f, 0f, 10f), rock, 0.4f);
            bool clear = true;
            for (int i = 1; i < path.Count; i++)
                clear &= NavGrid.SegmentClear(path[i - 1], path[i], rock, 0.4f);
            Check("A*: path goes around the rock", path.Count > 2 && clear);

            var follower = new PathFollower();
            follower.SetPath(path);
            Vec3 at = Vec3.Zero;
            for (int i = 0; i < 600 && Vec3.Distance(at, path[path.Count - 1]) > 0.01f; i++)
                at = follower.Follow(at, 4f, 1f / 60f, 0f);
            Check("path following reaches the goal", Vec3.Distance(at, new Vec3(0f, 0f, 10f)) < 0.01f);

            var eye = new VisionSensor(20f, 60f);
            Check("vision: sees ahead, not behind or too far",
                eye.CanSee(Vec3.Zero, Vec3.Forward, new Vec3(2f, 0f, 10f)) &&
                !eye.CanSee(Vec3.Zero, Vec3.Forward, new Vec3(0f, 0f, -10f)) &&
                !eye.CanSee(Vec3.Zero, Vec3.Forward, new Vec3(0f, 0f, 30f)));

            var shot = new ShotTrace(Vec3.Zero, Vec3.Forward, 0, null);
            Check("near-miss sensor", NearMissSensor.Felt(shot, new Vec3(1f, 0f, 10f), 1.5f) &&
                !NearMissSensor.Felt(shot, new Vec3(4f, 0f, 10f), 1.5f));

            var log = new List<string>();
            var fsm = new StateMachine<List<string>>(log);
            var idle = new State<List<string>>("Idle", enter: l => l.Add("in idle"), exit: l => l.Add("out idle"));
            var run = new State<List<string>>("Run", enter: l => l.Add("in run"));
            fsm.ChangeTo(idle);
            fsm.ChangeTo(run);
            Check("FSM runs exit then enter", string.Join(",", log) == "in idle,out idle,in run" && fsm.CurrentName == "Run");

            var tree = new BtSelector<int>("Root",
                new BtSequence<int>("Big", new BtCondition<int>("big?", n => n > 5), new BtAction<int>("A", (n, dt) => BtStatus.Success)),
                new BtAction<int>("B", (n, dt) => BtStatus.Running));
            Check("behaviour tree picks the first branch that works",
                tree.Tick(9, 0f) == BtStatus.Success && tree.Tick(1, 0f) == BtStatus.Running);

            // The full game: AI shows up in the bot's runs.
            var game = new Core.Run(Stages.RockyOutcrop);
            int flockBirds = 0, dodges = 0, alarmed = 0, pathed = 0;
            game.ActorSpawned += a => { if (a is Predator p && p.Flock != null) flockBirds++; };
            game.FeedbackRaised += f => { if (f.Kind == FeedbackKind.Dodged) dodges++; };
            game.Start();
            while (game.Score.RunActive && game.StepCount < 60 * 60)
            {
                Replay.StepWithBot(game);
                foreach (var actor in game.Actors)
                {
                    if (actor is Hyrax h && h.Alert) alarmed++;
                    if (actor is Predator p && p.Path.Path.Count > 2) pathed++;
                }
            }
            Console.WriteLine($"AI flockBirds={flockBirds} dodges={dodges} alarmedSteps={alarmed} detourSteps={pathed}");
            Check("AI: flocks, dodges, alarms and detours all happen", flockBirds >= 3 && dodges > 0 && alarmed > 0 && pathed > 0);
        }

        static void CoopAndPickups()
        {
            var run = new Core.Run(Stages.Canyon, players: 2);
            run.Start();
            run.Fire(Vec3.Zero, Vec3.Up, 1);
            Check("co-op: each player has their own pellets",
                run.Score.AmmoOf(0) == ScoreKeeper.MaxAmmo && run.Score.AmmoOf(1) == ScoreKeeper.MaxAmmo - 1);
            run.Reload(1);
            var copy = RunRecord.Parse(run.Record.Serialize());
            Check("co-op: record keeps players and who fired",
                copy.Players == 2 && copy.Inputs[0].Player == 1 && copy.Inputs[1].Kind == RunRecord.InputKind.Reload && copy.Inputs[1].Player == 1);
            Check("whistle needs one in the inventory", !run.UseWhistle());

            var kinds = new HashSet<Species>();
            foreach (var stage in Stages.All)
            {
                var game = new Core.Run(stage);
                game.ActorSpawned += a => { if (a.Kind == ActorKind.Bonus) kinds.Add(a.Species); };
                game.Start();
                while (game.Score.RunActive)
                    Replay.StepWithBot(game);
            }
            Check($"pickups: all 4 kinds appear ({string.Join(",", kinds)})", kinds.Count == 4);

            int before = GameSettings.Unlocked;
            GameSettings.Unlocked = 0;
            Check("progression: only Easy at first", Progression.IsUnlocked(Stages.Canyon) && !Progression.IsUnlocked(Stages.Scrubland));
            GameSettings.Unlocked = before; // RecordClear saves to disk, so it isn't exercised here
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
