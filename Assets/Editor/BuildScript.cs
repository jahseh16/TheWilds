using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Wilds.EditorTools
{
    public static class BuildScript
    {
        const string ApkPath = "Builds/TheWilds_v0.6.apk";

        // unity -batchmode -quit -executeMethod Wilds.EditorTools.BuildScript.BuildAndroid
        public static void BuildAndroid()
        {
            var report = Build();
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Same build from an open Editor (does not quit it); returns a one-line summary.</summary>
        public static string BuildAndroidInEditor()
        {
            var r = Build().summary;
            return "BUILD RESULT: " + r.result + " errors=" + r.totalErrors + " warnings=" + r.totalWarnings + " size=" + r.totalSize + " time=" + r.totalTime + " path=" + Path.GetFullPath(ApkPath);
        }

        static BuildReport Build()
        {
            Directory.CreateDirectory("Builds");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Island2_Pines.unity", "Assets/Scenes/Main.unity" },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Console.WriteLine("BUILD RESULT: " + report.summary.result + " size=" + report.summary.totalSize);
            return report;
        }
    }
}
