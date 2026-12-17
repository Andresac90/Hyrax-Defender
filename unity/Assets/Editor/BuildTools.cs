using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HyraxDefender.EditorTools
{
    /// <summary>
    /// One-click builds into the Builds/ folder (ignored by git).
    /// Menu: Tools > Hyrax Defender. Also callable from the command line with
    /// -executeMethod HyraxDefender.EditorTools.BuildTools.BuildAll
    /// </summary>
    public static class BuildTools
    {
        const string ExeName = "HyraxDefender";

        [MenuItem("Tools/Hyrax Defender/Build Windows + macOS")]
        public static void BuildAll()
        {
            SceneSetup.Run();
            bool ok = BuildWindows() & BuildMac();
            if (Application.isBatchMode)
                EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tools/Hyrax Defender/Build Windows")]
        public static bool BuildWindows() =>
            Build(BuildTarget.StandaloneWindows64, $"Builds/Windows/{ExeName}.exe");

        [MenuItem("Tools/Hyrax Defender/Build macOS")]
        public static bool BuildMac() =>
            Build(BuildTarget.StandaloneOSX, $"Builds/macOS/{ExeName}.app");

        static bool Build(BuildTarget target, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = target,
                targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                locationPathName = path,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log($"[BuildTools] {target}: {report.summary.result} -> {path} ({report.summary.totalSize / (1024 * 1024)} MB)");
            return ok;
        }
    }
}
