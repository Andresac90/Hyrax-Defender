using System;
using System.Collections;
using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HyraxDefender
{
    /// <summary>Links this build to the Godot build (see EngineLink): hides while standby, wakes with the run, hands over on Tab.</summary>
    public class LinkDriver : MonoBehaviour
    {
        const string MainMenuScene = "MainMenu";

        public static LinkDriver Instance { get; private set; }
        /// <summary>Shown to the player when a switch can't happen (other build missing, still starting...).</summary>
        public static event Action<string> Message;

        /// <summary>True while a switch is in flight: the level freezes so the handed-over moment holds.</summary>
        public static bool Switching => Instance != null && Instance._link.State == EngineLink.SwitchState.Waiting;

        /// <summary>From "--stage id" on the command line: skip the menu once (for testing).</summary>
        public static StageDef AutoStartStage;
        /// <summary>From "--autoplay": the replay bot plays (attract mode, testing).</summary>
        public static bool Autoplay;

        EngineLink _link;
        int _activeFrameRate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Application.platform == RuntimePlatform.WebGLPlayer)
            {
                // A browser can't launch the Godot build, so the web version runs Unity alone.
                EngineSwitch.DataFolderOverride = Application.persistentDataPath;
                return;
            }
            var go = new GameObject("EngineLink");
            DontDestroyOnLoad(go);
            go.AddComponent<LinkDriver>();
        }

        void Awake()
        {
            Instance = this;
            _activeFrameRate = Application.targetFrameRate;
            Application.runInBackground = true;
            bool player = !Application.isEditor;
            NativeWindow.Enabled = player;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--stage" && i + 1 < args.Length)
                    AutoStartStage = Stages.ById(args[i + 1]);
                if (args[i] == "--autoplay")
                    Autoplay = true;
            }
            _link = EngineLink.Start(EngineSwitch.Unity, Application.dataPath, args, canLaunch: player);
            SetStandby(_link.CurrentRole == EngineLink.Role.Standby);
        }

        void Update()
        {
            EngineLink.WakeOrder order = _link.Tick();
            if (_link.ShouldQuit)
            {
                Application.Quit();
                return;
            }
            if (order != null)
                StartCoroutine(Wake(order));

            switch (_link.TakeSwitchResult())
            {
                case EngineLink.SwitchState.Done:
                    // Godot is on screen now; wait in the background on the menu.
                    SetStandby(true);
                    Time.timeScale = 1f;
                    SceneManager.LoadScene(MainMenuScene);
                    break;
                case EngineLink.SwitchState.Failed:
                    Message?.Invoke(_link.FailReason);
                    break;
            }
        }

        void OnApplicationQuit() => _link?.Shutdown();

        /// <summary>Hands the screen to Godot with this run (null for the menu).</summary>
        public void RequestSwitch(RunRecord run)
        {
            bool fullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
            string error = _link.BeginSwitch(run, fullscreen);
            if (error != null)
                Message?.Invoke(error);
        }

        IEnumerator Wake(EngineLink.WakeOrder order)
        {
            SetStandby(false);
            FullScreenMode mode = order.Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (Screen.fullScreenMode != mode)
            {
                Screen.fullScreenMode = mode;
                yield return null;
            }
            EngineLink.ApplyFrame(order);
            Session.PendingResume = order.Run;
            Time.timeScale = 1f;
            SceneManager.LoadScene(order.Run != null ? Session.LevelScene(Stages.ById(order.Run.StageId) ?? Stages.Canyon) : MainMenuScene);
            // Let the new scene draw a couple of frames before it shows.
            yield return null;
            yield return null;
            yield return new WaitForEndOfFrame();
            _link.Acknowledge();
        }

        void SetStandby(bool standby)
        {
            Application.targetFrameRate = standby ? 15 : _activeFrameRate;
            AudioListener.volume = standby ? 0f : 1f;
        }
    }
}
