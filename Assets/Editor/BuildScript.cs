using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Wilds.EditorTools
{
    public static class BuildScript
    {
        // unity -batchmode -quit -executeMethod Wilds.EditorTools.BuildScript.BuildAndroid
        public static void BuildAndroid()
        {
            Directory.CreateDirectory("Builds");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = "Builds/TheWilds_v0.3.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Console.WriteLine("BUILD RESULT: " + report.summary.result + " size=" + report.summary.totalSize);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
