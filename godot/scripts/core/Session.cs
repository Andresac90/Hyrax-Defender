using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>What carries over between scenes: the chosen stage and the high-score board.</summary>
    public static class Session
    {
        public const string MainMenuScene = "res://scenes/menus/main_menu.tscn";
        public const string LevelScene = "res://scenes/game/level.tscn";

        /// <summary>Stage picked in the main menu; null when Level is run directly.</summary>
        public static StageDef SelectedStage;
        /// <summary>A run handed over by the Unity build, to continue when Level loads.</summary>
        public static RunRecord PendingResume;
        /// <summary>From "--stage id" on the command line: skip the menu once (for testing).</summary>
        public static StageDef AutoStartStage;
        /// <summary>From "--autoplay": the replay bot plays (attract mode, testing).</summary>
        public static bool Autoplay;

        static HighScores _board;
        /// <summary>Shared with the Unity build, so both show the same best scores.</summary>
        public static HighScores Board => _board ??= new HighScores(EngineSwitch.HighScoresPath);

        /// <summary>Hands the screen to the Unity build with this run (or the menu).</summary>
        public static void SwitchToUnity(RunRecord run) => LinkNode.Instance?.RequestSwitch(run);
    }

    /// <summary>Core space is x right, y up, z forward; Godot looks down -z, so z flips.</summary>
    public static class CoreSpace
    {
        public static Vector3 ToGodot(this Vec3 v) => new Vector3(v.X, v.Y, -v.Z);
        public static Vec3 ToCore(this Vector3 v) => new Vec3(v.X, v.Y, -v.Z);
        public static Color ToGodot(this Rgb c) => new Color(c.R, c.G, c.B);

        public static Transform3D ToGodot(this Pose pose) =>
            new Transform3D(Basis.LookingAt(pose.Forward.ToGodot(), pose.Up.ToGodot()), pose.Position.ToGodot());
    }

    /// <summary>Small helpers for UI built in code.</summary>
    public static class UiKit
    {
        public static Label Label(Node parent, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Center)
        {
            var label = new Label
            {
                HorizontalAlignment = align,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                LabelSettings = new LabelSettings
                {
                    FontSize = size,
                    FontColor = color,
                    OutlineSize = 8,
                    OutlineColor = new Color(0f, 0f, 0f, 0.85f),
                },
            };
            parent.AddChild(label);
            return label;
        }

        /// <summary>Pins a control to a corner (anchor 0..1 on each axis) with an offset from it.</summary>
        public static void Pin(Control control, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            control.AnchorLeft = control.AnchorRight = anchor.X;
            control.AnchorTop = control.AnchorBottom = anchor.Y;
            control.Size = size;
            control.Position = Vector2.Zero;
            float left = offset.X - anchor.X * size.X;
            float top = offset.Y - anchor.Y * size.Y;
            control.OffsetLeft = left;
            control.OffsetTop = top;
            control.OffsetRight = left + size.X;
            control.OffsetBottom = top + size.Y;
        }

        public static Button CornerButton(Node parent, string caption, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var button = new Button { Text = caption, FocusMode = Control.FocusModeEnum.None };
            button.AddThemeFontSizeOverride("font_size", 24);
            parent.AddChild(button);
            Pin(button, anchor, offset, size);
            return button;
        }
    }
}
