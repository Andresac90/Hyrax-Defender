using System;
using System.Globalization;
using System.IO;
using HyraxDefender.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HyraxDefender
{
    /// <summary>
    /// Testing and capture aid, works without a visible screen:
    ///   --snap file.png seconds   picture of the screen after that many seconds, then quit
    ///   --record folder seconds   every frame at 30 fps into folder/ (for the trailer), then quit
    ///   --scene Name              open that scene first (Options, Instructions...)
    ///   --aidebug                 show the AI debug view
    /// </summary>
    public class Snapshot : MonoBehaviour
    {
        string _path, _recordFolder;
        float _wait;
        int _frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--aidebug")
                    GameSettings.AiDebug = true;
                if (args[i] == "--scene" && i + 1 < args.Length)
                    SceneManager.LoadScene(args[i + 1]);
                if ((args[i] == "--snap" || args[i] == "--record") && i + 2 < args.Length)
                {
                    var snapshot = new GameObject("Snapshot").AddComponent<Snapshot>();
                    DontDestroyOnLoad(snapshot.gameObject);
                    snapshot._wait = float.Parse(args[i + 2], CultureInfo.InvariantCulture);
                    if (args[i] == "--snap")
                        snapshot._path = args[i + 1];
                    else
                    {
                        snapshot._recordFolder = args[i + 1];
                        Directory.CreateDirectory(snapshot._recordFolder);
                        Time.captureFramerate = 30; // game time steps 1/30 s per frame, however slow the capture is
                    }
                }
            }
        }

        void Update()
        {
            _wait -= Time.unscaledDeltaTime;
            if (_recordFolder != null)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(_recordFolder, $"frame_{++_frame:00000}.png"));
                if (_frame < _wait * 30f)
                    return;
                enabled = false;
                Invoke(nameof(Quit), 1f);
                return;
            }
            if (_wait > 0f)
                return;
            enabled = false;
            ScreenCapture.CaptureScreenshot(_path);
            Invoke(nameof(Quit), 1f);
        }

        void Quit() => Application.Quit();
    }
}
