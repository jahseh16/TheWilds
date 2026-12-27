using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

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
            BuildReport report;
            using (new KeepFogVariants()) report = BuildPipeline.BuildPlayer(opts);
            Console.WriteLine("BUILD RESULT: " + report.summary.result + " size=" + report.summary.totalSize);
            return report;
        }

        /// <summary>
        /// TimeOfDay and WildsWater switch the fog on from script, but Main.unity is saved with it off, and the default "Automatic" fog
        /// stripping only looks at the saved scenes: the APK would lose the day haze and the underwater fog. During the build the
        /// Exponential Squared variants are kept explicitly; the project setting is put back afterwards.
        /// </summary>
        sealed class KeepFogVariants : IDisposable
        {
            static readonly string[] Names = { "m_FogStripping", "m_FogKeepLinear", "m_FogKeepExp", "m_FogKeepExp2" };
            readonly SerializedObject settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            readonly int[] before = new int[4];

            public KeepFogVariants()
            {
                for (int i = 0; i < 4; i++) before[i] = Get(i);
                Set(new[] { 1, 0, 0, 1 });                                  // 1 = Custom, keep only Exponential Squared
            }

            public void Dispose() => Set(before);

            int Get(int i) { var p = settings.FindProperty(Names[i]); return p.propertyType == SerializedPropertyType.Boolean ? (p.boolValue ? 1 : 0) : p.intValue; }

            void Set(int[] v)
            {
                settings.Update();
                for (int i = 0; i < 4; i++)
                {
                    var p = settings.FindProperty(Names[i]);
                    if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v[i] != 0; else p.intValue = v[i];
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
        }
    }
}
