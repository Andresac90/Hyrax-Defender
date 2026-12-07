using System;
using System.Linq;
using Godot;
using HyraxDefender.Core;

namespace HyraxDefender
{
    /// <summary>
    /// Autoload that keeps this build linked to the Unity build (see core EngineLink): it
    /// throttles and hides the game while it is the standby, wakes it with the run when
    /// Unity hands over, and hands over to Unity on Tab.
    /// </summary>
    public partial class LinkNode : Node
    {
        public static LinkNode Instance { get; private set; }
        /// <summary>Shown to the player when a switch can't happen (other build missing, still starting...).</summary>
        public static event Action<string> Message;

        /// <summary>True while a switch is in flight: the level freezes so the handed-over moment holds.</summary>
        public static bool Switching => Instance?._link != null && Instance._link.State == EngineLink.SwitchState.Waiting;

        EngineLink _link;
        int _acknowledgeIn = -1;

        public override void _Ready()
        {
            Instance = this;
            ProcessMode = ProcessModeEnum.Always;
            bool exported = OS.HasFeature("template");
            NativeWindow.Enabled = exported;
            string[] args = OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()).ToArray();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--stage" && i + 1 < args.Length)
                    Session.AutoStartStage = Stages.ById(args[i + 1]);
                if (args[i] == "--autoplay")
                    Session.Autoplay = true;
            }
            _link = EngineLink.Start(EngineSwitch.Godot, OS.GetExecutablePath(), args, canLaunch: exported);
            SetStandby(_link.CurrentRole == EngineLink.Role.Standby);
        }

        public override void _Process(double delta)
        {
            EngineLink.WakeOrder order = _link.Tick();
            if (_link.ShouldQuit)
            {
                GetTree().Quit();
                return;
            }
            if (order != null)
                Wake(order);
            if (_acknowledgeIn > 0 && --_acknowledgeIn == 0)
                _link.Acknowledge();

            switch (_link.TakeSwitchResult())
            {
                case EngineLink.SwitchState.Done:
                    // Unity is on screen now; wait in the background on the menu.
                    SetStandby(true);
                    GetTree().Paused = false;
                    GetTree().ChangeSceneToFile(Session.MainMenuScene);
                    break;
                case EngineLink.SwitchState.Failed:
                    Message?.Invoke(_link.FailReason);
                    break;
            }
        }

        public override void _Notification(int what)
        {
            if (what == NotificationWMCloseRequest || what == NotificationPredelete)
                _link?.Shutdown();
        }

        /// <summary>Hands the screen to Unity with this run (null for the menu).</summary>
        public void RequestSwitch(RunRecord run)
        {
            var mode = DisplayServer.WindowGetMode();
            bool fullscreen = mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen;
            string error = _link.BeginSwitch(run, fullscreen);
            if (error != null)
                Message?.Invoke(error);
        }

        void Wake(EngineLink.WakeOrder order)
        {
            SetStandby(false);
            var mode = DisplayServer.WindowGetMode();
            if (order.Fullscreen)
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            else if (mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen)
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            EngineLink.ApplyFrame(order);
            Session.PendingResume = order.Run;
            GetTree().Paused = false;
            GetTree().ChangeSceneToFile(order.Run != null ? Session.LevelScene : Session.MainMenuScene);
            _acknowledgeIn = 3; // a couple of frames so the new scene has drawn before it shows
        }

        static void SetStandby(bool standby)
        {
            Engine.MaxFps = standby ? 15 : 0;
            OS.LowProcessorUsageMode = standby;
            AudioServer.SetBusMute(0, standby);
        }
    }
}
