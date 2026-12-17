using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HyraxDefender.Core
{
    /// <summary>Stage, seed and every input with its simulation step: replaying it rebuilds the same run in any engine.</summary>
    public sealed class RunRecord
    {
        public enum InputKind { Fire, Reload, Whistle }

        public readonly struct Input
        {
            public readonly int Step;
            public readonly InputKind Kind;
            public readonly Vec3 Origin, Direction;
            /// <summary>Which player (0 or 1) fired or reloaded.</summary>
            public readonly int Player;
            public Input(int step, InputKind kind, Vec3 origin, Vec3 direction, int player = 0)
            {
                Step = step; Kind = kind; Origin = origin; Direction = direction; Player = player;
            }
        }

        public string StageId { get; }
        public int Seed { get; }
        public int Steps { get; internal set; }
        public int Players { get; }
        public IReadOnlyList<Input> Inputs => _inputs;
        readonly List<Input> _inputs = new List<Input>();

        public RunRecord(string stageId, int seed, int players = 1)
        {
            StageId = stageId;
            Seed = seed;
            Players = players;
        }

        internal void Add(Input input) => _inputs.Add(input);

        // Floats are written as their exact bits so the replay is bit-for-bit identical.
        public string Serialize()
        {
            var text = new StringBuilder();
            text.Append("HDRUN 2\n");
            text.Append("stage ").Append(StageId).Append('\n');
            text.Append("seed ").Append(Seed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("steps ").Append(Steps.ToString(CultureInfo.InvariantCulture)).Append('\n');
            text.Append("players ").Append(Players.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var input in _inputs)
            {
                if (input.Kind == InputKind.Whistle)
                {
                    text.Append("W ").Append(input.Step.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    continue;
                }
                if (input.Kind == InputKind.Reload)
                {
                    text.Append("R ").Append(input.Step.ToString(CultureInfo.InvariantCulture))
                        .Append(' ').Append(input.Player.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    continue;
                }
                text.Append("F ").Append(input.Step.ToString(CultureInfo.InvariantCulture));
                foreach (float f in new[] { input.Origin.X, input.Origin.Y, input.Origin.Z, input.Direction.X, input.Direction.Y, input.Direction.Z })
                    text.Append(' ').Append(BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture));
                text.Append(' ').Append(input.Player.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            return text.ToString();
        }

        public static RunRecord Parse(string text)
        {
            string stage = null;
            int seed = 0, steps = 0, players = 1;
            var inputs = new List<Input>();
            foreach (string rawLine in text.Split('\n'))
            {
                string[] parts = rawLine.Trim().Split(' ');
                switch (parts[0])
                {
                    case "stage": stage = parts[1]; break;
                    case "seed": seed = int.Parse(parts[1], CultureInfo.InvariantCulture); break;
                    case "steps": steps = int.Parse(parts[1], CultureInfo.InvariantCulture); break;
                    case "players": players = int.Parse(parts[1], CultureInfo.InvariantCulture); break;
                    case "W":
                        inputs.Add(new Input(int.Parse(parts[1], CultureInfo.InvariantCulture), InputKind.Whistle, Vec3.Zero, Vec3.Zero));
                        break;
                    case "R":
                        inputs.Add(new Input(int.Parse(parts[1], CultureInfo.InvariantCulture), InputKind.Reload, Vec3.Zero, Vec3.Zero,
                            parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0));
                        break;
                    case "F":
                        var f = new float[6];
                        for (int i = 0; i < 6; i++)
                            f[i] = BitConverter.Int32BitsToSingle(int.Parse(parts[2 + i], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        inputs.Add(new Input(int.Parse(parts[1], CultureInfo.InvariantCulture), InputKind.Fire,
                            new Vec3(f[0], f[1], f[2]), new Vec3(f[3], f[4], f[5]),
                            parts.Length > 8 ? int.Parse(parts[8], CultureInfo.InvariantCulture) : 0));
                        break;
                }
            }
            if (stage == null)
                return null;
            var record = new RunRecord(stage, seed, players) { Steps = steps };
            record._inputs.AddRange(inputs);
            return record;
        }
    }

    /// <summary>Where the side-by-side Godot/ and Unity/ builds meet: shared data folder for scores, settings and the link.</summary>
    public static class EngineSwitch
    {
        public const string Godot = "Godot";
        public const string Unity = "Unity";

        /// <summary>Set by a host with its own storage (the web build); otherwise the shared per-user folder below.</summary>
        public static string DataFolderOverride;

        /// <summary>Folder shared by both builds: high scores and link files live here.</summary>
        public static string DataFolder
        {
            get
            {
                if (DataFolderOverride != null)
                    return DataFolderOverride;
                bool windows = Path.DirectorySeparatorChar == '\\';
                string root = windows
                    ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                    : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? ".", "Library", "Application Support");
                return Path.Combine(root, "HyraxDefender");
            }
        }

        public static string HighScoresPath => Path.Combine(DataFolder, HighScores.FileName);

        public static string Other(string engine) => engine == Godot ? Unity : Godot;

        /// <summary>Finds the other engine's executable (.exe) or app bundle (.app), or null.</summary>
        public static string FindBuild(string otherEngine, string thisExecutablePath)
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
