using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace HyraxDefender.Core
{
    /// <summary>
    /// Stage, seed and every input of a run, stamped with the simulation step it happened
    /// on. Replaying it rebuilds the exact same run, in any engine.
    /// </summary>
    public sealed class RunRecord
    {
        public enum InputKind { Fire, Reload }

        public readonly struct Input
        {
            public readonly int Step;
            public readonly InputKind Kind;
            public readonly Vec3 Origin, Direction;
            public Input(int step, InputKind kind, Vec3 origin, Vec3 direction)
            {
                Step = step; Kind = kind; Origin = origin; Direction = direction;
            }
        }

        public string StageId { get; }
        public int Seed { get; }
        public int Steps { get; internal set; }
        public IReadOnlyList<Input> Inputs => _inputs;
        readonly List<Input> _inputs = new List<Input>();

        public RunRecord(string stageId, int seed)
        {
            StageId = stageId;
            Seed = seed;
        }

        internal void Add(Input input) => _inputs.Add(input);

        // Floats are written as their exact bits so the replay is bit-for-bit identical.
        public string Serialize()
        {
            var text = new StringBuilder();
            text.Append("HDRUN 1\n");
            text.Append("stage ").Append(StageId).Append('\n');
            text.Append("seed ").Append(Seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("steps ").Append(Steps.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var input in _inputs)
            {
                if (input.Kind == InputKind.Reload)
                {
                    text.Append("R ").Append(input.Step.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    continue;
                }
                text.Append("F ").Append(input.Step.ToString(CultureInfo.InvariantCulture));
                foreach (float f in new[] { input.Origin.X, input.Origin.Y, input.Origin.Z, input.Direction.X, input.Direction.Y, input.Direction.Z })
                    text.Append(' ').Append(BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture));
                text.Append('\n');
            }
            return text.ToString();
        }

        public static RunRecord Parse(string text)
        {
            string stage = null;
            int seed = 0, steps = 0;
            var inputs = new List<Input>();
            foreach (string rawLine in text.Split('\n'))
            {
                string[] parts = rawLine.Trim().Split(' ');
                switch (parts[0])
                {
                    case "stage": stage = parts[1]; break;
                    case "seed": seed = int.Parse(parts[1], CultureInfo.InvariantCulture); break;
                    case "steps": steps = int.Parse(parts[1], CultureInfo.InvariantCulture); break;
                    case "R":
                        inputs.Add(new Input(int.Parse(parts[1], CultureInfo.InvariantCulture), InputKind.Reload, Vec3.Zero, Vec3.Zero));
                        break;
                    case "F":
                        var f = new float[6];
                        for (int i = 0; i < 6; i++)
                            f[i] = BitConverter.Int32BitsToSingle(int.Parse(parts[2 + i], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        inputs.Add(new Input(int.Parse(parts[1], CultureInfo.InvariantCulture), InputKind.Fire,
                            new Vec3(f[0], f[1], f[2]), new Vec3(f[3], f[4], f[5])));
                        break;
                }
            }
            if (stage == null)
                return null;
            var record = new RunRecord(stage, seed) { Steps = steps };
            record._inputs.AddRange(inputs);
            return record;
        }
    }

    /// <summary>
    /// Moves the player between the Godot and Unity builds. Both builds ship side by side:
    ///   HyraxDefender/Godot/...   and   HyraxDefender/Unity/...
    /// The leaving build writes a handoff file (the run record, or "menu") and launches the
    /// other; the arriving build reads it on startup and carries on from the same moment.
    /// </summary>
    public static class EngineSwitch
    {
        public const string Godot = "Godot";
        public const string Unity = "Unity";
        /// <summary>A handoff older than this is stale (e.g. the other build failed to start).</summary>
        const double HandoffLifetimeSeconds = 30;

        /// <summary>Folder shared by both builds: high scores and handoffs live here.</summary>
        public static string DataFolder
        {
            get
            {
                bool windows = Path.DirectorySeparatorChar == '\\';
                string root = windows
                    ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                    : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? ".", "Library", "Application Support");
                return Path.Combine(root, "HyraxDefender");
            }
        }

        public static string HighScoresPath => Path.Combine(DataFolder, HighScores.FileName);
        static string HandoffPath => Path.Combine(DataFolder, "handoff.txt");

        public static string Other(string engine) => engine == Godot ? Unity : Godot;

        /// <summary>
        /// Saves the run (or null for the main menu) and starts the other engine's build.
        /// Returns null on success (the caller should then quit), or a message for the player.
        /// </summary>
        public static string SwitchTo(string otherEngine, string thisExecutablePath, RunRecord run)
        {
            string target = FindBuild(otherEngine, thisExecutablePath);
            if (target == null)
                return $"{otherEngine} build not found next to this one";
            try
            {
                Directory.CreateDirectory(DataFolder);
                File.WriteAllText(HandoffPath, run != null ? run.Serialize() : "menu\n");
                if (target.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo("open", $"-n \"{target}\"") { UseShellExecute = false });
                else
                    Process.Start(new ProcessStartInfo(target)
                    {
                        WorkingDirectory = Path.GetDirectoryName(target),
                        UseShellExecute = false,
                    });
                return null;
            }
            catch (Exception e)
            {
                return $"Couldn't start {otherEngine}: {e.Message}";
            }
        }

        /// <summary>True if the other engine's build sits next to this one (so the switch can be offered).</summary>
        public static bool CanSwitch(string otherEngine, string thisExecutablePath) =>
            FindBuild(otherEngine, thisExecutablePath) != null;

        public enum HandoffKind { None, Menu, Run }

        /// <summary>Reads and deletes a fresh handoff left by the other engine, if any.</summary>
        public static HandoffKind TakeHandoff(out RunRecord run)
        {
            run = null;
            try
            {
                if (!File.Exists(HandoffPath))
                    return HandoffKind.None;
                bool fresh = (DateTime.UtcNow - File.GetLastWriteTimeUtc(HandoffPath)).TotalSeconds < HandoffLifetimeSeconds;
                string text = File.ReadAllText(HandoffPath);
                File.Delete(HandoffPath);
                if (!fresh)
                    return HandoffKind.None;
                if (text.StartsWith("menu", StringComparison.Ordinal))
                    return HandoffKind.Menu;
                run = RunRecord.Parse(text);
                return run != null ? HandoffKind.Run : HandoffKind.None;
            }
            catch (Exception)
            {
                return HandoffKind.None;
            }
        }

        /// <summary>Finds the other engine's executable (.exe) or app bundle (.app).</summary>
        static string FindBuild(string otherEngine, string thisExecutablePath)
        {
            if (string.IsNullOrEmpty(thisExecutablePath))
                return null;
            // Walk up until a folder holds a sibling folder named after the other engine.
            var dir = new DirectoryInfo(Path.GetDirectoryName(thisExecutablePath) ?? ".");
            for (int depth = 0; dir != null && depth < 6; depth++, dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, otherEngine);
                if (!Directory.Exists(candidate))
                    continue;
                foreach (string app in Directory.GetDirectories(candidate, "*.app"))
                    return app;
                foreach (string exe in Directory.GetFiles(candidate, "*.exe"))
                {
                    string name = Path.GetFileName(exe);
                    if (name.IndexOf("CrashHandler", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("console", StringComparison.OrdinalIgnoreCase) < 0)
                        return exe;
                }
            }
            return null;
        }
    }
}
