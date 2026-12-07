using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>Title screen. Picking a stage drops the player straight into the action.</summary>
    public partial class MainMenu : Control
    {
        Label _toast;

        public override void _Ready()
        {
            if (Session.AutoStartStage != null)
            {
                Session.SelectedStage = Session.AutoStartStage;
                Session.AutoStartStage = null;
                CallDeferred(MethodName.GoToLevel);
                return;
            }

            Input.MouseMode = Input.MouseModeEnum.Visible;
            var stageList = GetNode<VBoxContainer>("Center/VBox/StageList");
            foreach (StageDef stage in Stages.All)
            {
                var button = new Button
                {
                    Text = HudText.StageButton(stage, Session.Board.GetBest(stage.Id)),
                    TooltipText = stage.Description,
                    CustomMinimumSize = new Vector2(560, 72),
                };
                button.AddThemeFontSizeOverride("font_size", 32);
                button.Pressed += () =>
                {
                    Session.SelectedStage = stage;
                    GoToLevel();
                };
                stageList.AddChild(button);
            }
            GetNode<Button>("Center/VBox/QuitButton").Pressed += () => GetTree().Quit();
            if (stageList.GetChildCount() > 0)
                stageList.GetChild<Button>(0).GrabFocus();

            var badge = UiKit.Label(this, 22, new Color(1f, 1f, 1f, 0.7f), HorizontalAlignment.Left);
            badge.Text = "Running on GODOT";
            UiKit.Pin(badge, new Vector2(0f, 1f), new Vector2(24f, -20f), new Vector2(400f, 40f));
            var switchButton = UiKit.CornerButton(this, "Switch to Unity  [Tab]", new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(320f, 56f));
            switchButton.Pressed += SwitchEngine;
            _toast = UiKit.Label(this, 26, new Color(1f, 0.85f, 0.5f), HorizontalAlignment.Right);
            UiKit.Pin(_toast, new Vector2(1f, 1f), new Vector2(-24f, -90f), new Vector2(700f, 40f));
        }

        // _Input, not _UnhandledInput: the focused stage button would take Tab for focus moves.
        public override void _Input(InputEvent e)
        {
            if (e is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Tab)
            {
                GetViewport().SetInputAsHandled();
                SwitchEngine();
            }
        }

        void SwitchEngine() => Session.SwitchToUnity(null);

        void ShowMessage(string message) { if (_toast != null) _toast.Text = message; }

        public override void _EnterTree() => LinkNode.Message += ShowMessage;

        public override void _ExitTree() => LinkNode.Message -= ShowMessage;

        void GoToLevel() => GetTree().ChangeSceneToFile(Session.LevelScene);
    }
}
