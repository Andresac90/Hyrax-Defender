using System;
using System.Globalization;
using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Testing aid: "--snap file.png seconds" renders the main camera plus the overlay UI
    /// into a picture after that many seconds, then quits. Works without a visible screen.
    /// </summary>
    public class Snapshot : MonoBehaviour
    {
        string _path;
        float _wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 2 < args.Length; i++)
                if (args[i] == "--snap")
                {
                    var snapshot = new GameObject("Snapshot").AddComponent<Snapshot>();
                    DontDestroyOnLoad(snapshot.gameObject);
                    snapshot._path = args[i + 1];
                    snapshot._wait = float.Parse(args[i + 2], CultureInfo.InvariantCulture);
                }
        }

        void Update()
        {
            _wait -= Time.unscaledDeltaTime;
            if (_wait > 0f)
                return;
            enabled = false;
            ScreenCapture.CaptureScreenshot(_path);
            Invoke(nameof(Quit), 1f);
        }

        void Quit() => Application.Quit();
    }
}
