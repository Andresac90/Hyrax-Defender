using Godot;

namespace HyraxDefender
{
    /// <summary>
    /// Testing aid: "--snap file.png seconds" saves what the game draws after that many
    /// seconds, then quits. Works without a visible screen (for art checks from scripts).
    /// </summary>
    public partial class Snapshot : Node
    {
        string _path;
        double _wait;

        public override void _Ready()
        {
            string[] args = OS.GetCmdlineUserArgs();
            for (int i = 0; i + 2 < args.Length + 1; i++)
                if (args[i] == "--snap" && i + 2 < args.Length)
                {
                    _path = args[i + 1];
                    _wait = double.Parse(args[i + 2], System.Globalization.CultureInfo.InvariantCulture);
                }
            ProcessMode = ProcessModeEnum.Always;
            SetProcess(_path != null);
        }

        public override void _Process(double delta)
        {
            _wait -= delta;
            if (_wait > 0)
                return;
            SetProcess(false);
            GetViewport().GetTexture().GetImage().SavePng(_path);
            GetTree().Quit();
        }
    }
}
