using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Wilds.EditorTools
{
    public static class BuildScript
    {
        const string ApkPath = "Builds/TheWilds_v0.6.apk";
        static readonly string[] LocalScenes = { "Assets/Scenes/Island2_Pines.unity", "Assets/Scenes/Main.unity" };

        // unity -batchmode -quit -executeMethod Wilds.EditorTools.BuildScript.BuildAndroid
        public static void BuildAndroid()
        {
            var report = Build(ApkPath, LocalScenes);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Same build from an open Editor (does not quit it); returns a one-line summary.</summary>
        public static string BuildAndroidInEditor()
        {
            var r = Build(ApkPath, LocalScenes).summary;
            return "BUILD RESULT: " + r.result + " errors=" + r.totalErrors + " warnings=" + r.totalWarnings + " size=" + r.totalSize + " time=" + r.totalTime + " path=" + Path.GetFullPath(ApkPath);
        }

        /// <summary>GitHub Actions (.github/workflows/build-android.yml). One scene only, so it is the one the APK opens.</summary>
        public static void BuildCloud()
        {
            var path = Arg("-customBuildPath") ?? ApkPath;                  // given by game-ci/unity-builder
            if (!path.EndsWith(".apk")) path = Path.Combine(path, "TheWilds.apk");
            EditorUserBuildSettings.buildAppBundle = false;
            var report = Build(path, "Assets/Scenes/" + (Arg("-wildsScene") ?? "Main") + ".unity");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static BuildReport Build(string path, params string[] scenes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var opts = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Console.WriteLine("BUILD RESULT: " + report.summary.result + " size=" + report.summary.totalSize);
            return report;
        }
    }
}
